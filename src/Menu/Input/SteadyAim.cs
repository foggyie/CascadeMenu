using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Help for shaky hands, shared by every menu style's laser and pointer
    /// (Settings → Steady Aim).
    ///
    /// - Steady pointer: an adaptive filter on the laser. Small, fast wobble
    ///   (hand tremor) is smoothed away; a real, deliberate move still follows
    ///   quickly. It is a "1 Euro" style filter: the faster the hand moves,
    ///   the less it smooths.
    /// - Hold aim while clicking: pulling the trigger tips the controller.
    ///   The laser stays where it was when the pull started, so the click lands
    ///   on the button you were pointing at.
    /// - Button help: the lit button stays lit until the pointer is clearly
    ///   off it, and a click just outside a button still counts.
    /// - Double press guard: a second press right after the first is ignored.
    /// </summary>
    internal static class SteadyAim
    {
        internal static readonly string[] SmoothNames = { "Off", "Light", "Strong", "Extra strong" };
        internal static readonly string[] HelpNames = { "Off", "Some", "Lots" };
        internal static readonly string[] GuardNames = { "Off", "Short (0.25 s)", "Long (0.5 s)" };

        private static ConfigEntry<int> _smooth, _help, _guard;
        private static ConfigEntry<bool> _lock;

        internal static void Bind(ConfigFile file)
        {
            if (file == null) return;
            _smooth = file.Bind("Steady Aim", "Steady Pointer", 1,
                new ConfigDescription("Smooths hand shake out of the laser: 0 = Off, 1 = Light, 2 = Strong, 3 = Extra strong",
                    new AcceptableValueRange<int>(0, 3)));
            _lock = file.Bind("Steady Aim", "Hold Aim While Clicking", true,
                "Pulling the trigger tips the controller: the laser stays where it was while you pull, so the click lands where you aimed");
            _help = file.Bind("Steady Aim", "Button Help", 1,
                new ConfigDescription("0 = Off, 1 = Some, 2 = Lots: the lit button stays lit until you clearly move off it, and clicks just outside a button still count",
                    new AcceptableValueRange<int>(0, 2)));
            _guard = file.Bind("Steady Aim", "Double Press Guard", 1,
                new ConfigDescription("Ignores a second press right after the first: 0 = Off, 1 = 0.25 s, 2 = 0.5 s",
                    new AcceptableValueRange<int>(0, 2)));
        }

        internal static int Smooth
        {
            get { return _smooth != null ? Mathf.Clamp(_smooth.Value, 0, 3) : 1; }
            set { if (_smooth != null) _smooth.Value = Mathf.Clamp(value, 0, 3); }
        }

        internal static bool HoldAim
        {
            get { return _lock == null || _lock.Value; }
            set { if (_lock != null) _lock.Value = value; }
        }

        internal static int Help
        {
            get { return _help != null ? Mathf.Clamp(_help.Value, 0, 2) : 1; }
            set { if (_help != null) _help.Value = Mathf.Clamp(value, 0, 2); }
        }

        internal static int Guard
        {
            get { return _guard != null ? Mathf.Clamp(_guard.Value, 0, 2) : 1; }
            set { if (_guard != null) _guard.Value = Mathf.Clamp(value, 0, 2); }
        }

        /// <summary>The "everything off" preset vs. the recommended one for shaky hands.</summary>
        internal static void ShakyHandsPreset(bool on)
        {
            Smooth = on ? 2 : 1;
            HoldAim = true;
            Help = on ? 2 : 1;
            Guard = on ? 2 : 1;
        }

        internal static float GuardSeconds
        {
            get { int g = Guard; return g == 0 ? 0f : g == 1 ? 0.25f : 0.5f; }
        }

        /// <summary>How far (as a share of a button's short side) the help reaches.</summary>
        internal static float HelpShare
        {
            get { int h = Help; return h == 0 ? 0f : h == 1 ? 0.3f : 0.6f; }
        }

        /// <summary>
        /// Call on a fresh press. False when it comes too soon after the last
        /// one (Double press guard); otherwise records it and returns true.
        /// </summary>
        internal static bool AllowPress(ref float lastPress)
        {
            float now = Time.unscaledTime;
            float guard = GuardSeconds;
            if (guard > 0f && now - lastPress < guard) return false;
            lastPress = now;
            return true;
        }

        // -----------------------------------------------------------------
        // The laser filter
        // -----------------------------------------------------------------

        /// <summary>One hand's filtered laser. Keep one per menu (or per hand).</summary>
        internal sealed class Aim
        {
            private bool _has, _locked;
            private Vector3 _origin, _dir, _rawPrev, _lockOrigin, _lockDir;
            private float _speed, _lastTrigger, _lockStart;

            internal Vector3 Origin { get { return _locked ? _lockOrigin : _origin; } }
            internal Vector3 Direction { get { return _locked ? _lockDir : _dir; } }
            internal bool Locked { get { return _locked; } }

            internal void Reset()
            {
                _has = false;
                _locked = false;
                _lastTrigger = 0f;
            }

            /// <summary>
            /// Feeds one frame. <paramref name="trigger"/> is the click trigger
            /// (0..1; pass 1 while a bound click button is held).
            /// <paramref name="offRate"/> is the menu's old smoothing rate, used
            /// as-is when Steady pointer is Off. <paramref name="dragging"/>
            /// turns the hold-aim off (sliders and grabs must follow the hand).
            /// </summary>
            internal void Update(Vector3 rawOrigin, Vector3 rawDir, float trigger, float offRate, bool dragging = false)
            {
                float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
                float now = Time.unscaledTime;
                if (rawDir.sqrMagnitude < 1e-8f) rawDir = Vector3.forward;
                rawDir.Normalize();
                if (!_has)
                {
                    _origin = rawOrigin; _dir = rawDir; _rawPrev = rawDir; _speed = 0f;
                    _has = true; _locked = false; _lastTrigger = trigger;
                    return;
                }

                // Raw angular speed (degrees per second), itself smoothed a little.
                float spd = Vector3.Angle(_rawPrev, rawDir) / dt;
                _rawPrev = rawDir;
                _speed = Mathf.Lerp(_speed, spd, Alpha(dt, 1.2f));

                float k;
                int level = Smooth;
                if (level == 0)
                {
                    k = 1f - Mathf.Exp(-offRate * dt);
                }
                else
                {
                    float minCut, beta;
                    switch (level)
                    {
                        case 1: minCut = 1.6f; beta = 0.03f; break;
                        case 2: minCut = 0.8f; beta = 0.02f; break;
                        default: minCut = 0.4f; beta = 0.012f; break;
                    }
                    k = Alpha(dt, minCut + beta * _speed);
                    // Never twitchier than the menu's old smoothing.
                    k = Mathf.Min(k, 1f - Mathf.Exp(-offRate * dt));
                }
                _origin = Vector3.Lerp(_origin, rawOrigin, k);
                _dir = Vector3.Slerp(_dir, rawDir, k).normalized;

                // Hold aim while the trigger is being pulled.
                const float Start = 0.12f, Stop = 0.08f;
                if (HoldAim && !dragging && !_locked && trigger > Start && _lastTrigger <= Start)
                {
                    _locked = true;
                    _lockOrigin = _origin;
                    _lockDir = _dir;
                    _lockStart = now;
                }
                if (_locked)
                {
                    bool released = trigger < Stop;
                    bool moved = Vector3.Angle(_lockDir, rawDir) > 12f;   // a deliberate move (a drag)
                    bool long_ = now - _lockStart > 0.45f;                // held long enough for the click
                    if (released || moved || long_ || dragging)
                    {
                        _locked = false;
                        // Carry on from the held aim so the beam glides back instead of jumping.
                        _origin = _lockOrigin;
                        _dir = _lockDir;
                    }
                }
                _lastTrigger = trigger;
            }

            private static float Alpha(float dt, float cutoffHz)
            {
                float tau = 1f / (2f * Mathf.PI * Mathf.Max(0.01f, cutoffHz));
                return 1f / (1f + tau / dt);
            }
        }

        // -----------------------------------------------------------------
        // Button picking
        // -----------------------------------------------------------------

        /// <summary>Remembers the lit button between frames (and redraws).</summary>
        internal struct Sticky
        {
            public bool Has;
            public Rect Rect;
        }

        /// <summary>
        /// Picks the button under <paramref name="p"/> from a list in draw
        /// order. <paramref name="topLast"/>: later items sit on top (else the
        /// first match wins). Returns the index or -1. With Button help on, the
        /// lit button stays picked until the pointer is clearly off it, and a
        /// point just outside every button picks the nearest one.
        /// <paramref name="maxPad"/> caps the reach, in the list's own units.
        /// </summary>
        internal static int Pick<T>(List<T> hits, Func<T, Rect> rectOf, Vector2 p, bool topLast, float maxPad, ref Sticky sticky)
        {
            int n = hits.Count;
            int exact = -1;
            if (topLast)
            {
                for (int i = n - 1; i >= 0; i--)
                    if (Inside(rectOf(hits[i]), p, 0f)) { exact = i; break; }
            }
            else
            {
                for (int i = 0; i < n; i++)
                    if (Inside(rectOf(hits[i]), p, 0f)) { exact = i; break; }
            }

            int result = exact;
            float share = HelpShare;
            if (share > 0f)
            {
                // Keep the lit button while the pointer is still near it.
                int prev = sticky.Has ? Same(hits, rectOf, sticky.Rect, topLast) : -1;
                if (prev >= 0 && prev != exact)
                {
                    Rect pr = rectOf(hits[prev]);
                    if (Inside(pr, p, Pad(pr, share, maxPad)))
                    {
                        // Unless the pointer is on something drawn on top of it that
                        // overlaps it: a pop-up, or a small button inside a row (a gear).
                        bool covered = exact >= 0 && Above(exact, prev, topLast) && rectOf(hits[exact]).Overlaps(pr);
                        if (!covered) result = prev;
                    }
                }
                // Just outside every button: the nearest one within reach.
                if (result < 0)
                {
                    float best = float.MaxValue;
                    for (int i = 0; i < n; i++)
                    {
                        Rect r = rectOf(hits[i]);
                        float d = Distance(r, p);
                        if (d <= Pad(r, share * 0.5f, maxPad * 0.5f) && d < best) { best = d; result = i; }
                    }
                }
            }
            sticky.Has = result >= 0;
            if (result >= 0) sticky.Rect = rectOf(hits[result]);
            return result;
        }

        private static int Same<T>(List<T> hits, Func<T, Rect> rectOf, Rect target, bool topLast)
        {
            int n = hits.Count;
            for (int j = 0; j < n; j++)
            {
                int i = topLast ? n - 1 - j : j;
                Rect r = rectOf(hits[i]);
                if (Mathf.Abs(r.x - target.x) < 0.5f && Mathf.Abs(r.y - target.y) < 0.5f &&
                    Mathf.Abs(r.width - target.width) < 0.5f && Mathf.Abs(r.height - target.height) < 0.5f) return i;
            }
            return -1;
        }

        private static bool Above(int a, int b, bool topLast)
        {
            return topLast ? a > b : a < b;
        }

        internal static float Pad(Rect r, float share, float maxPad)
        {
            return Mathf.Min(Mathf.Min(r.width, r.height) * share, maxPad);
        }

        private static bool Inside(Rect r, Vector2 p, float pad)
        {
            return p.x >= r.xMin - pad && p.x <= r.xMax + pad && p.y >= r.yMin - pad && p.y <= r.yMax + pad;
        }

        private static float Distance(Rect r, Vector2 p)
        {
            float dx = Mathf.Max(0f, Mathf.Max(r.xMin - p.x, p.x - r.xMax));
            float dy = Mathf.Max(0f, Mathf.Max(r.yMin - p.y, p.y - r.yMax));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
    }
}
