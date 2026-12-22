using System;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using GorillaLocomotion;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Game
{
    /// <summary>
    /// The game's new size zones and size buttons (NativeSizeChanger) shrink or
    /// grow you for a while, then wear off: after some seconds, when you walk
    /// away, get in water or join a room. This keeps the size: either the one a
    /// zone or button just gave you, or one you pick. It goes through
    /// GTPlayer.SetNativeScale, the same call a zone makes, so other players
    /// see your size the normal way.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class NativeSizeLockMod : Mod
    {
        private static readonly AccessTools.FieldRef<GTPlayer, NativeSizeChangerSettings> ActiveSettings =
            AccessTools.FieldRefAccess<GTPlayer, NativeSizeChangerSettings>("activeSizeChangerSettings");

        private const float Never = 1e9f;

        private int _mode;          // 0 = keep the size a zone gives me, 1 = lock to the slider
        private float _size = 0.25f;
        private float _kept = -1f;  // size taken from a zone (mode 0)
        private NativeSizeChangerSettings _mine;
        private float _nextCheck;
        private int _reapplied;
        private SizeManager _sizeManager;
        private float _nextManagerLookup;
        private bool _inOldZone;

        public NativeSizeLockMod()
        {
            Name = "Size Lock (Unlimited)";
            isToggle = true;

            AddSetting(ModSetting.Dropdown("mode", "Size to keep",
                "Keep the size a size zone or button gives you, or lock to the slider below",
                new[] { "Keep the size a zone gives me", "Lock to my size below" },
                () => _mode, v => { _mode = v; _mine = null; }));
            AddSetting(ModSetting.Slider("size", "My size",
                "Your size when \"Lock to my size below\" is picked (1 = normal)",
                0.1f, 2f, () => _size, v => { _size = v; _mine = null; }, v => v.ToString("0.00") + "x"));
            AddSetting(ModSetting.Button("tiny", "Tiny (0.1x)", "Lock to tiny", "Tiny", () => Preset(0.1f)));
            AddSetting(ModSetting.Button("small", "Small (0.3x)", "Lock to small", "Small", () => Preset(0.3f)));
            AddSetting(ModSetting.Button("normal", "Normal (1x)", "Lock to normal size", "Normal", () => Preset(1f)));
            AddSetting(ModSetting.Button("big", "Big (1.6x)", "Lock to big", "Big", () => Preset(1.6f)));
            AddSetting(ModSetting.Button("grab", "Keep my current size",
                "Lock to whatever size you are right now", "Keep", KeepCurrent));
            AddSetting(ModSetting.Button("go", "Go to nearest size zone",
                "Teleport to the closest size zone or size button (like the ones in the holiday forest)", "Go", GoToNearestZone));
            AddSetting(ModSetting.Info("now", "Status", "Your size and what is holding it", StatusText));
        }

        public override void OnEnable()
        {
            _mine = null;
            _kept = -1f;
            _reapplied = 0;
            _nextCheck = 0f;
            GTPlayer player = GTPlayer.Instance;
            // Already small or big from a zone when turned on: keep that.
            if (player != null && _mode == 0)
            {
                float now = SafeNativeScale(player);
                if (Mathf.Abs(now - 1f) > 0.02f) _kept = now;
            }
        }

        public override void OnDisable()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player != null && _mine != null && ActiveSettings(player) == _mine)
            {
                // Back to normal size, with the game's normal rules.
                NativeSizeChangerSettings normal = MakeSettings(player, 1f, false);
                try { player.SetNativeScale(normal); }
                catch (Exception e) { Plugin.Log?.LogWarning("Size Lock: restore failed: " + e.Message); }
            }
            _mine = null;
        }

        public override void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            GTPlayer player = GTPlayer.Instance;
            if (player == null) return;

            NativeSizeChangerSettings active;
            try { active = ActiveSettings(player); }
            catch { return; }

            // Old-style size zones (SizeChanger, e.g. the holiday forest ones) only
            // hold you while you stand in them. While inside, let the zone work and
            // remember its size; once you step out, the native size keeps it.
            _inOldZone = false;
            if (_mode == 0)
            {
                SizeManager manager = LocalSizeManager(player);
                if (manager != null && manager.touchingChangers != null && manager.touchingChangers.Count > 0)
                {
                    _inOldZone = true;
                    float zoneSize = manager.currentScale;
                    if (zoneSize > 0f && !float.IsNaN(zoneSize) && Mathf.Abs(zoneSize - 1f) > 0.02f) _kept = zoneSize;
                    if (_mine != null && active == _mine)
                    {
                        // Don't stack our size on top of the zone's.
                        try { player.SetNativeScale(MakeSettings(player, 1f, false)); } catch { }
                    }
                    _mine = null;
                    return;
                }
            }

            float wanted = Wanted();

            // The game may keep a copy of what it was given: a never-ending one
            // with our size is still ours.
            if (active != null && _mine != null && active != _mine &&
                active.ExpireAfterSeconds >= Never * 0.5f &&
                Mathf.Abs(active.playerSizeScale - _mine.playerSizeScale) < 0.001f)
            {
                _mine = active;
            }

            // A zone or button just set a new size: in "keep" mode that becomes the size.
            if (active != null && active != _mine && _mode == 0)
            {
                float zone = active.playerSizeScale;
                if (zone > 0f && !float.IsNaN(zone))
                {
                    _kept = zone;
                    wanted = zone;
                    _mine = null;
                }
            }

            if (wanted <= 0f) return; // keep mode, nothing to keep yet

            if (_mine != null && active == _mine && Mathf.Abs(_mine.playerSizeScale - wanted) < 0.001f) return;

            _mine = MakeSettings(player, wanted, true);
            try
            {
                player.SetNativeScale(_mine);
                _reapplied++;
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Size Lock: " + e.Message);
                _nextCheck = Time.unscaledTime + 3f;
            }
        }

        private SizeManager LocalSizeManager(GTPlayer player)
        {
            if (_sizeManager != null && _sizeManager.targetPlayer == player) return _sizeManager;
            if (Time.unscaledTime < _nextManagerLookup) return null;
            _nextManagerLookup = Time.unscaledTime + 3f;
            _sizeManager = null;
            foreach (SizeManager m in UnityEngine.Object.FindObjectsByType<SizeManager>(FindObjectsSortMode.None))
            {
                if (m == null) continue;
                if (m.targetPlayer == player || (VRRig.LocalRig != null && m.targetRig == VRRig.LocalRig))
                {
                    _sizeManager = m;
                    break;
                }
            }
            return _sizeManager;
        }

        /// <summary>Closest new size zone, size button or old size changer.</summary>
        private static void GoToNearestZone()
        {
            Vector3 here = SafeTeleport.Here;
            Component best = null;
            float bestDistance = float.MaxValue;
            void Consider(Component c)
            {
                if (c == null || !c.gameObject.activeInHierarchy) return;
                float d = (Center(c) - here).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }
            foreach (NativeSizeVolume v in UnityEngine.Object.FindObjectsByType<NativeSizeVolume>(FindObjectsSortMode.None)) Consider(v);
            foreach (NativeSizeChangerButton b in UnityEngine.Object.FindObjectsByType<NativeSizeChangerButton>(FindObjectsSortMode.None)) Consider(b);
            foreach (SizeChanger c in UnityEngine.Object.FindObjectsByType<SizeChanger>(FindObjectsSortMode.None)) Consider(c);
            if (best == null)
            {
                ModKit.Notify("Size Lock", "No size zone in this map");
                return;
            }

            Vector3 target = Center(best);
            if (best is NativeSizeChangerButton)
            {
                // Stand in front of the button, not on it.
                Vector3 away = here - target;
                away.y = 0f;
                target += (away.sqrMagnitude > 0.01f ? away.normalized : best.transform.forward) * 0.6f;
            }
            RaycastHit hit;
            Vector3 feet = Physics.Raycast(target + Vector3.up * 0.5f, Vector3.down, out hit, 8f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? SafeTeleport.FeetAt(hit.point, hit.normal, 0.05f)
                : target;
            SafeTeleport.GoFeet(feet);
            ModKit.Notify("Size Lock", "Went to " + best.name + " (" + Mathf.Sqrt(bestDistance).ToString("0") + " m)");
        }

        private static Vector3 Center(Component c)
        {
            Collider col = c.GetComponent<Collider>();
            return col != null && col.enabled ? col.bounds.center : c.transform.position;
        }

        private float Wanted()
        {
            return _mode == 1 ? _size : _kept;
        }

        private void Preset(float size)
        {
            _size = size;
            _mode = 1;
            _mine = null;
            if (!Enabled) SetEnabled(true);
            ModKit.Notify("Size Lock", "Locked at " + size.ToString("0.0#") + "x");
        }

        private void KeepCurrent()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player == null) return;
            float now = SafeNativeScale(player);
            _size = Mathf.Clamp(now, 0.1f, 2f);
            _mode = 1;
            _mine = null;
            if (!Enabled) SetEnabled(true);
            ModKit.Notify("Size Lock", "Locked at " + _size.ToString("0.00") + "x");
        }

        /// <summary>Settings that never wear off (unlimited) or the game's usual ones.</summary>
        private static NativeSizeChangerSettings MakeSettings(GTPlayer player, float size, bool unlimited)
        {
            var settings = new NativeSizeChangerSettings
            {
                playerSizeScale = size,
                ExpireOnRoomJoin = !unlimited,
                ExpireInWater = !unlimited,
                ExpireAfterSeconds = unlimited ? Never : 1f,
                ExpireOnDistance = unlimited ? Never : 0f,
            };
            settings.WorldPosition = player.transform.position;
            settings.ActivationTime = Time.time;
            return settings;
        }

        private static float SafeNativeScale(GTPlayer player)
        {
            try
            {
                float s = player.NativeScale;
                return s > 0f && !float.IsNaN(s) ? s : 1f;
            }
            catch { return 1f; }
        }

        private string StatusText()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player == null) return "not in game";
            string size = "size " + SafeNativeScale(player).ToString("0.00") + "x";
            if (!Enabled) return size;
            if (_inOldZone) return size + ", in a size zone (kept when you step out)";
            if (_mode == 0 && _kept <= 0f) return size + ", step in a size zone or press a size button";
            NativeSizeChangerSettings active = null;
            try { active = ActiveSettings(player); } catch { }
            string held = active != null && active == _mine ? "locked" : "re-locking";
            string limit = string.Empty;
            float min = NativeSizeChangerSettings.MinAllowedSize, max = NativeSizeChangerSettings.MaxAllowedSize;
            if (max > min && max > 0f) limit = ", game allows " + min.ToString("0.##") + "x to " + max.ToString("0.##") + "x";
            return size + ", " + held + " at " + Wanted().ToString("0.00") + "x (" + _reapplied + " re-applied" + limit + ")";
        }
    }
}
