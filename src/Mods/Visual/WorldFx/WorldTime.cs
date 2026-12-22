using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Client-side time of day and season override built on Gorilla Tag's
    /// <see cref="BetterDayNightManager"/>.
    ///
    /// The game keeps a continuous clock (<c>currentTime</c>, in seconds of its
    /// own day) and blends between ten baked lightmap / skybox slots. In its
    /// "Static" setting the clock stops advancing, so writing the clock and
    /// forcing one update gives a smooth time slider instead of ten fixed
    /// steps. Nothing here uses the networked setters, so other players keep
    /// their own sky.
    /// </summary>
    internal sealed class WorldTime
    {
        internal static readonly string[] SeasonNames = { "Winter", "Spring", "Summer", "Fall", "From real date" };
        internal static readonly string[] ModeNames = { "Fixed", "Real clock", "Fast cycle" };

        private static readonly FieldInfo CurrentTimeField =
            typeof(BetterDayNightManager).GetField("currentTime", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo TotalSecondsField =
            typeof(BetterDayNightManager).GetField("totalSeconds", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo TotalHoursField =
            typeof(BetterDayNightManager).GetField("totalHours", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo BaseSecondsField =
            typeof(BetterDayNightManager).GetField("baseSeconds", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo LastSentIndexField =
            typeof(BetterDayNightManager).GetField("lastSentTimeIndex", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private BetterDayNightManager _captured;
        private double _savedBase;
        private double _writtenBase = double.NaN;
        private BetterDayNightManager.Season _savedSeason;
        private bool _timeTaken;
        private bool _seasonTaken;

        private float _cycleT = -1f;
        private float _lastApplied = -1f;
        private float _nextApplyAt;
        private float _minWriteAt;

        /// <summary>Normalized time actually shown right now (for the live label).</summary>
        internal float LiveTime { get; private set; } = -1f;

        internal void Update(WorldFxSettings s)
        {
            BetterDayNightManager mgr = BetterDayNightManager.instance;
            if (mgr == null) return;

            if (_captured != mgr)
            {
                // New scene / manager: forget the old capture without restoring it.
                _captured = mgr;
                _timeTaken = false;
                _seasonTaken = false;
                _lastApplied = -1f;
            }

            ApplySeason(mgr, s);

            if (!s.TimeOverride)
            {
                RestoreTime(mgr);
                LiveTime = -1f;
                return;
            }

            if (!_timeTaken)
            {
                _savedBase = ReadBase(mgr);
                _writtenBase = double.NaN;
                _timeTaken = true;
            }
            else if (!double.IsNaN(_writtenBase))
            {
                // The game re-synced its clock (first server sync, room join):
                // that new value is what we must restore later.
                double now = ReadBase(mgr);
                if (Math.Abs(now - _writtenBase) > 0.001) _savedBase = now;
            }

            float t;
            switch (s.TimeMode)
            {
                case 1:
                    t = CycleFromHour(mgr, (float)DateTime.Now.TimeOfDay.TotalHours);
                    break;
                case 2:
                    if (_cycleT < 0f) _cycleT = s.TimeOfDay;
                    _cycleT = Mathf.Repeat(_cycleT + Time.deltaTime / Mathf.Max(6f, s.CycleMinutes * 60f), 1f);
                    t = _cycleT;
                    break;
                default:
                    _cycleT = -1f;
                    t = Mathf.Clamp01(s.TimeOfDay);
                    break;
            }

            LiveTime = t;

            // Pin the clock every frame (cheap): the game's clock keeps running,
            // so without this a fixed time would slowly drift forward.
            WriteClock(mgr, t);

            // Re-evaluating the lighting is the costly part (crossing a slot
            // reloads lightmaps), so do it on change, at most 10x a second.
            bool changed = Mathf.Abs(t - _lastApplied) > 0.0005f;
            if (!changed && Time.unscaledTime < _nextApplyAt) return;
            if (changed && Time.unscaledTime < _minWriteAt) return;

            mgr.UpdateTimeOfDay(true);
            _lastApplied = t;
            _nextApplyAt = Time.unscaledTime + 0.5f;
            _minWriteAt = Time.unscaledTime + 0.1f;
        }

        internal void Restore()
        {
            BetterDayNightManager mgr = BetterDayNightManager.instance;
            if (mgr != null && mgr == _captured)
            {
                RestoreTime(mgr);
                RestoreSeason(mgr);
            }
            _captured = null;
            _cycleT = -1f;
            _lastApplied = -1f;
            LiveTime = -1f;
        }

        /// <summary>
        /// Moves the clock to normalized time t without touching
        /// <c>currentSetting</c>. Normal mode computes
        /// currentTime = (baseSeconds + realtime * timeMultiplier) % totalSeconds,
        /// so shifting baseSeconds lands the normal clock on our time. Staying
        /// in Normal matters: in Static mode the game forwards the time to
        /// players who join while you are master client.
        /// </summary>
        private void WriteClock(BetterDayNightManager mgr, float t)
        {
            double total = TotalSeconds(mgr);
            if (total <= 0.0) return;
            // Stay just inside the cycle so FindTimeOfDayIndex always finds a slot.
            double target = Math.Min(total - 1.0, Math.Max(0.0, t * total));

            if (mgr.currentSetting == TimeSettings.Static)
            {
                // The room host fixed the time; the static clock is read directly.
                CurrentTimeField?.SetValue(mgr, target);
                return;
            }

            if (BaseSecondsField == null) return;
            double clock = (double)Time.realtimeSinceStartup * mgr.timeMultiplier;
            double offset = (target - clock) % total;
            if (offset < 0.0) offset += total;
            BaseSecondsField.SetValue(mgr, offset);
            _writtenBase = offset;
        }

        private void RestoreTime(BetterDayNightManager mgr)
        {
            if (!_timeTaken) return;
            _timeTaken = false;
            _lastApplied = -1f;
            try
            {
                BaseSecondsField?.SetValue(mgr, _savedBase);
                _writtenBase = double.NaN;

                // A host-fixed time: put its slot back exactly.
                if (mgr.currentSetting == TimeSettings.Static && LastSentIndexField != null)
                {
                    object index = LastSentIndexField.GetValue(mgr);
                    if (index is int slot && slot >= 0)
                    {
                        mgr.SetTimeOfDay(slot, true);
                        return;
                    }
                }
                mgr.UpdateTimeOfDay(true);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Nonsense World FX] time restore failed: " + exception.Message);
            }
        }

        private static double ReadBase(BetterDayNightManager mgr)
        {
            try
            {
                object value = BaseSecondsField != null ? BaseSecondsField.GetValue(mgr) : null;
                if (value is double seconds) return seconds;
            }
            catch { }
            return 0.0;
        }

        private void ApplySeason(BetterDayNightManager mgr, WorldFxSettings s)
        {
            if (!s.SeasonOverride)
            {
                RestoreSeason(mgr);
                return;
            }

            if (!_seasonTaken)
            {
                _savedSeason = mgr.currentSeason;
                _seasonTaken = true;
            }

            BetterDayNightManager.Season wanted = s.Season >= 4
                ? SeasonFromDate(DateTime.Now)
                : (BetterDayNightManager.Season)Mathf.Clamp(s.Season, 0, 3);
            if (mgr.currentSeason == wanted) return;

            mgr.currentSeason = wanted;
            RecomputeLength(mgr);
            _lastApplied = -1f;
        }

        private void RestoreSeason(BetterDayNightManager mgr)
        {
            if (!_seasonTaken) return;
            _seasonTaken = false;
            if (mgr.currentSeason == _savedSeason) return;
            mgr.currentSeason = _savedSeason;
            RecomputeLength(mgr);
        }

        /// <summary>Summer and winter use different slot lengths, so the day length changes too.</summary>
        private static void RecomputeLength(BetterDayNightManager mgr)
        {
            try
            {
                double[] ranges = mgr.timeOfDayRange;
                if (ranges == null || ranges.Length == 0) return;
                double hours = 0.0;
                for (int i = 0; i < ranges.Length; i++) hours += ranges[i];
                TotalHoursField?.SetValue(mgr, hours);
                TotalSecondsField?.SetValue(mgr, hours * 3600.0);
            }
            catch { }
        }

        internal static BetterDayNightManager.Season SeasonFromDate(DateTime date)
        {
            switch (date.Month)
            {
                case 12:
                case 1:
                case 2:
                    return BetterDayNightManager.Season.Winter;
                case 3:
                case 4:
                case 5:
                    return BetterDayNightManager.Season.Spring;
                case 6:
                case 7:
                case 8:
                    return BetterDayNightManager.Season.Summer;
                default:
                    return BetterDayNightManager.Season.Fall;
            }
        }

        private static double TotalSeconds(BetterDayNightManager mgr)
        {
            try
            {
                object value = TotalSecondsField != null ? TotalSecondsField.GetValue(mgr) : null;
                if (value is double seconds && seconds > 0.0) return seconds;
            }
            catch { }

            double[] ranges = mgr.timeOfDayRange;
            double hours = 0.0;
            if (ranges != null) for (int i = 0; i < ranges.Length; i++) hours += ranges[i];
            return hours * 3600.0;
        }

        // -----------------------------------------------------------------
        // Slot names ("10am", "6pm", ...) <-> normalized cycle position
        // -----------------------------------------------------------------

        /// <summary>The game's name for the slot at normalized time t, e.g. "10am".</summary>
        internal static string SlotName(float t)
        {
            BetterDayNightManager mgr = BetterDayNightManager.instance;
            if (mgr == null) return Mathf.RoundToInt(t * 100f) + "%";
            try
            {
                double[] ranges = mgr.timeOfDayRange;
                string[] names = mgr.dayNightLightmapNames;
                if (ranges == null || names == null || ranges.Length == 0) return Mathf.RoundToInt(t * 100f) + "%";

                double total = 0.0;
                for (int i = 0; i < ranges.Length; i++) total += ranges[i];
                double at = Mathf.Clamp01(t) * total;
                double sum = 0.0;
                for (int i = 0; i < ranges.Length; i++)
                {
                    double start = sum;
                    sum += ranges[i];
                    if (at < sum || i == ranges.Length - 1)
                    {
                        string name = i < names.Length ? names[i] : ("Slot " + (i + 1));
                        int progress = ranges[i] > 0.0 ? (int)Math.Round((at - start) / ranges[i] * 100.0) : 0;
                        return name + (progress >= 10 ? " +" + progress + "%" : string.Empty);
                    }
                }
            }
            catch { }
            return Mathf.RoundToInt(t * 100f) + "%";
        }

        /// <summary>
        /// Maps a wall-clock hour (0-24) onto the game's cycle by parsing the
        /// slot names. Falls back to a straight hour / 24 when names are unknown.
        /// </summary>
        internal static float CycleFromHour(BetterDayNightManager mgr, float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            if (mgr == null) return hour / 24f;

            try
            {
                double[] ranges = mgr.timeOfDayRange;
                string[] names = mgr.dayNightLightmapNames;
                if (ranges == null || names == null || ranges.Length == 0) return hour / 24f;

                int count = Math.Min(ranges.Length, names.Length);
                var slotHours = new float[count];
                for (int i = 0; i < count; i++)
                {
                    float parsed;
                    if (!TryParseHour(names[i], out parsed)) return hour / 24f;
                    slotHours[i] = parsed;
                }

                // Find the slot whose start hour is the latest one <= hour (cyclic).
                int best = -1;
                float bestGap = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    float gap = Mathf.Repeat(hour - slotHours[i], 24f);
                    if (gap < bestGap)
                    {
                        bestGap = gap;
                        best = i;
                    }
                }
                if (best < 0) return hour / 24f;

                float span = Mathf.Repeat(slotHours[(best + 1) % count] - slotHours[best], 24f);
                if (span <= 0.01f) span = 24f / count;
                float fraction = Mathf.Clamp01(bestGap / span);

                double total = 0.0;
                double start = 0.0;
                for (int i = 0; i < ranges.Length; i++)
                {
                    if (i == best) start = total;
                    total += ranges[i];
                }
                if (total <= 0.0) return hour / 24f;
                return (float)((start + fraction * ranges[best]) / total);
            }
            catch
            {
                return hour / 24f;
            }
        }

        private static bool TryParseHour(string name, out float hour)
        {
            hour = 0f;
            if (string.IsNullOrEmpty(name)) return false;
            string text = name.Trim().ToLowerInvariant().Replace(" ", string.Empty);

            bool pm = text.EndsWith("pm", StringComparison.Ordinal);
            bool am = text.EndsWith("am", StringComparison.Ordinal);
            if (pm || am) text = text.Substring(0, text.Length - 2);

            int minutes = 0;
            int colon = text.IndexOf(':');
            if (colon >= 0)
            {
                int.TryParse(text.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes);
                text = text.Substring(0, colon);
            }

            int value;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return false;
            if (pm && value < 12) value += 12;
            if (am && value == 12) value = 0;
            if (value < 0 || value > 24) return false;
            hour = value + minutes / 60f;
            return true;
        }
    }
}
