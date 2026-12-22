using System.Globalization;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Teleport to an exact X / Y / Z: instantly, or by flying straight there
    /// through walls. On arrival you are pushed out of anything solid, so you
    /// never end up stuck inside the map. Three saved spots.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TeleportToPositionMod : Mod
    {
        private string _x = "0", _y = "0", _z = "0";
        private int _travel;                // 0 instant, 1 fly through walls
        private float _speed = 25f;
        private bool _snapFloor = true;
        private readonly string[] _slots = { string.Empty, string.Empty, string.Empty };

        private bool _flying;
        private Vector3 _flyTarget;

        public TeleportToPositionMod()
        {
            Name = "Teleport To Position";
            isToggle = false;
            AddSetting(ModSetting.Info("here", "You are at", "Your position right now", () => Format(SafeTeleport.Here)));
            AddSetting(ModSetting.Text("x", "X", "Target X", () => _x, v => _x = v ?? "0"));
            AddSetting(ModSetting.Text("y", "Y", "Target Y", () => _y, v => _y = v ?? "0"));
            AddSetting(ModSetting.Text("z", "Z", "Target Z", () => _z, v => _z = v ?? "0"));
            AddSetting(ModSetting.Button("fill", "Use my position", "Copy where you are into X / Y / Z", "Fill", Fill));
            AddSetting(ModSetting.Button("go", "Teleport", "Go to X / Y / Z", "Go", Execute));
            AddSetting(ModSetting.Dropdown("travel", "Travel", "Instant, or fly straight there through walls",
                new[] { "Instant", "Fly through walls" }, () => _travel, v => _travel = v));
            AddSetting(ModSetting.Slider("speed", "Fly speed", "How fast you fly there", 5f, 120f,
                () => _speed, v => _speed = v, v => Mathf.RoundToInt(v) + " m/s"));
            AddSetting(ModSetting.Toggle("floor", "Land on the floor", "Drop onto the floor under the spot (off = stay at that exact height)",
                () => _snapFloor, v => _snapFloor = v));
            for (int i = 0; i < _slots.Length; i++)
            {
                int slot = i;
                AddSetting(ModSetting.Text("slot" + slot, "Spot " + (slot + 1), "Saved spot (x, y, z)",
                    () => _slots[slot], v => _slots[slot] = v ?? string.Empty));
                AddSetting(ModSetting.Button("save" + slot, "Save spot " + (slot + 1), "Save where you are now", "Save",
                    () => { _slots[slot] = Format(SafeTeleport.Here); ModKit.Notify("Teleport", "Saved spot " + (slot + 1)); }));
                AddSetting(ModSetting.Button("load" + slot, "Go to spot " + (slot + 1), "Teleport to this saved spot", "Go",
                    () => GoToSlot(slot)));
            }
            AddSetting(ModSetting.Button("back", "Go back", "Back to where you were before the last teleport", "Back", SafeTeleport.Back));
        }

        public override void Execute()
        {
            Vector3 target;
            if (!TryParse(_x, out target.x) || !TryParse(_y, out target.y) || !TryParse(_z, out target.z))
            {
                ModKit.Notify("Teleport", "X / Y / Z must be numbers");
                return;
            }
            Go(target);
        }

        private void GoToSlot(int slot)
        {
            Vector3 target;
            if (!TryParseVector(_slots[slot], out target))
            {
                ModKit.Notify("Teleport", "Spot " + (slot + 1) + " is empty");
                return;
            }
            Go(target);
        }

        private void Fill()
        {
            Vector3 p = SafeTeleport.Here;
            _x = p.x.ToString("0.00", CultureInfo.InvariantCulture);
            _y = p.y.ToString("0.00", CultureInfo.InvariantCulture);
            _z = p.z.ToString("0.00", CultureInfo.InvariantCulture);
            ModKit.Notify("Teleport", "Filled in " + Format(p));
        }

        private void Go(Vector3 target)
        {
            if (_travel == 1)
            {
                _flyTarget = target;
                _flying = true;
                SafeTeleport.Go(SafeTeleport.Here); // remembers the start for "Go back"
                ModKit.Notify("Teleport", "Flying to " + Format(target));
                return;
            }
            SafeTeleport.Go(Arrive(target));
            ModKit.Notify("Teleport", "Teleported to " + Format(target));
        }

        /// <summary>Flies in a straight line, moving the body directly (walls do not stop it).</summary>
        public override void Update()
        {
            SafeTeleport.Settle();
            if (!_flying) return;
            Vector3 here = SafeTeleport.Here;
            Vector3 to = _flyTarget - here;
            float step = _speed * Time.unscaledDeltaTime;
            if (to.magnitude <= step + 0.05f)
            {
                _flying = false;
                SafeTeleport.Go(Arrive(_flyTarget), false);
                ModKit.Notify("Teleport", "Arrived");
                return;
            }
            TeleportGunEnhanced.TeleportPlayer(here + to.normalized * step);
        }

        public override void OnDisable()
        {
            _flying = false;
        }

        /// <summary>The landing spot: on the floor if asked, and never inside anything solid.</summary>
        private Vector3 Arrive(Vector3 target)
        {
            Vector3 p = target;
            RaycastHit hit;
            if (_snapFloor && Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out hit, 30f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                p.y = hit.point.y + 0.3f;
            }
            return Unstuck(p);
        }

        /// <summary>Searches outward and upward for the nearest free spot for your body.</summary>
        internal static Vector3 Unstuck(Vector3 p)
        {
            const float radius = 0.3f;
            if (Free(p, radius)) return p;
            for (float r = 0.4f; r <= 4f; r += 0.4f)
            {
                for (int a = 0; a < 12; a++)
                {
                    float angle = a * Mathf.PI * 2f / 12f;
                    for (float up = 0f; up <= 2f; up += 0.5f)
                    {
                        Vector3 c = p + new Vector3(Mathf.Cos(angle) * r, up, Mathf.Sin(angle) * r);
                        if (Free(c, radius)) return c;
                    }
                }
            }
            for (float up = 0.5f; up <= 10f; up += 0.5f)
            {
                if (Free(p + Vector3.up * up, radius)) return p + Vector3.up * up;
            }
            return p;
        }

        private static bool Free(Vector3 p, float radius)
        {
            Vector3 low = p + Vector3.up * (radius + 0.05f);
            Vector3 high = p + Vector3.up * 1.1f;
            return !Physics.CheckCapsule(low, high, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        // -----------------------------------------------------------------
        private static bool TryParse(string text, out float value)
        {
            return float.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseVector(string text, out Vector3 v)
        {
            v = Vector3.zero;
            if (string.IsNullOrEmpty(text)) return false;
            string[] bits = text.Replace("(", string.Empty).Replace(")", string.Empty).Split(',');
            return bits.Length == 3 && TryParse(bits[0], out v.x) && TryParse(bits[1], out v.y) && TryParse(bits[2], out v.z);
        }

        private static string Format(Vector3 p)
        {
            return p.x.ToString("0.0", CultureInfo.InvariantCulture) + ", " +
                   p.y.ToString("0.0", CultureInfo.InvariantCulture) + ", " +
                   p.z.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
