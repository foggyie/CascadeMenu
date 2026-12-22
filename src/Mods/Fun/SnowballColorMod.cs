using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Fun
{
    /// <summary>
    /// Snowball Color: pick the color of your snowballs (and other throwables
    /// that use the game's throwable color). The game sends this color with
    /// every throw, so other players see your color too.
    ///
    /// Optional: recolor everyone's snowballs and projectiles on your screen only.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class SnowballColorMod : Mod
    {
        private static readonly string[] Presets =
        {
            "Ice blue", "Red", "Orange", "Yellow", "Lime", "Green", "Cyan", "Pink", "Purple", "White", "Black",
            "Rainbow (new color each throw)", "Custom hex"
        };

        private static readonly Color[] PresetColors =
        {
            new Color(0.31f, 0.76f, 1f), new Color(1f, 0.18f, 0.2f), new Color(1f, 0.55f, 0.1f), new Color(1f, 0.9f, 0.15f),
            new Color(0.6f, 1f, 0.2f), new Color(0.15f, 0.85f, 0.3f), new Color(0.1f, 1f, 1f), new Color(1f, 0.4f, 0.75f),
            new Color(0.6f, 0.3f, 1f), Color.white, new Color(0.06f, 0.06f, 0.07f)
        };

        private const int RainbowIndex = 11;
        private const int CustomIndex = 12;

        internal static SnowballColorMod Instance;

        private int _preset;
        private string _hex = "#4FC3FF";
        private bool _everyone;

        public SnowballColorMod()
        {
            Name = "Snowball Color";
            isToggle = true;
            Instance = this;
            AddSetting(ModSetting.Dropdown("color", "Color", "Your snowball color", Presets, () => _preset, v => _preset = v));
            AddSetting(ModSetting.Text("hex", "Custom hex", "Used when Color is Custom hex, e.g. #FF66CC",
                () => _hex,
                v =>
                {
                    string hex = string.IsNullOrEmpty(v) ? "#FFFFFF" : (v.StartsWith("#") ? v : "#" + v);
                    Color parsed;
                    if (ColorUtility.TryParseHtmlString(hex, out parsed))
                    {
                        _hex = hex.ToUpperInvariant();
                        _preset = CustomIndex;
                    }
                }));
            AddSetting(ModSetting.Toggle("everyone", "Recolor everyone's (only you see)",
                "Also paint other players' snowballs and projectiles this color on your screen (paintball team colors too)",
                () => _everyone, v => _everyone = v));
        }

        internal static bool Active
        {
            get { return Instance != null && Instance.Enabled; }
        }

        internal static bool Everyone
        {
            get { return Active && Instance._everyone; }
        }

        internal static Color Current
        {
            get
            {
                SnowballColorMod mod = Instance;
                if (mod == null) return Color.white;
                if (mod._preset == RainbowIndex) return ModKit.Hsv(Mathf.Repeat(Time.time * 0.35f, 1f), 0.9f, 1f);
                if (mod._preset == CustomIndex)
                {
                    Color parsed;
                    return ColorUtility.TryParseHtmlString(mod._hex, out parsed) ? parsed : Color.white;
                }
                return PresetColors[Mathf.Clamp(mod._preset, 0, PresetColors.Length - 1)];
            }
        }

        internal static bool IsLocal(VRRig rig)
        {
            if (rig == null) return false;
            if (rig == VRRig.LocalRig) return true;
            try { return rig.isOfflineVRRig; }
            catch { return false; }
        }
    }
}

namespace NonsenseMenu.Patches
{
    using NonsenseMenu.Mods.Fun;

    /// <summary>Your snowball color: the game reads it here for the held ball, the throw and the network message.</summary>
    [HarmonyPatch(typeof(VRRig), "GetThrowableProjectileColor")]
    internal static class SnowballColorPatch
    {
        [HarmonyPostfix]
        private static void Postfix(VRRig __instance, ref Color32 __result)
        {
            if (!SnowballColorMod.Active || !SnowballColorMod.IsLocal(__instance)) return;
            Color c = SnowballColorMod.Current;
            __result = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 255);
        }
    }

    /// <summary>
    /// Backup for the held ball: if the tiny color getter above gets inlined by
    /// the runtime, the patch would never run, so repaint your own ball here too.
    /// </summary>
    [HarmonyPatch(typeof(SnowballThrowable), "OnEnable")]
    internal static class SnowballHeldColorPatch
    {
        private static readonly System.Reflection.MethodInfo ApplyColor = AccessTools.Method(typeof(SnowballThrowable), "ApplyColor");

        [HarmonyPostfix]
        private static void Postfix(SnowballThrowable __instance)
        {
            if (!SnowballColorMod.Active || ApplyColor == null || __instance == null) return;
            try
            {
                if (!__instance.IsMine()) return;
                ApplyColor.Invoke(__instance, new object[] { SnowballColorMod.Current });
            }
            catch { }
        }
    }

    /// <summary>Backup for the thrown ball (same reason): your launch uses your color.</summary>
    [HarmonyPatch(typeof(SnowballThrowable), "LaunchSnowballLocal")]
    internal static class SnowballLaunchColorPatch
    {
        [HarmonyPrefix]
        private static void Prefix(SnowballThrowable __instance, ref bool randomColour, ref Color colour)
        {
            if (!SnowballColorMod.Active || __instance == null) return;
            try
            {
                if (!__instance.IsMine()) return;
            }
            catch { return; }
            randomColour = false;
            colour = SnowballColorMod.Current;
        }
    }

    /// <summary>"Recolor everyone's": paints every projectile as it launches, on your screen only.</summary>
    [HarmonyPatch(typeof(SlingshotProjectile), "ApplyTeamModelAndColor")]
    internal static class ProjectileColorPatch
    {
        [HarmonyPrefix]
        private static void Prefix(ref bool shouldOverrideColor, ref Color overrideColor)
        {
            if (!SnowballColorMod.Everyone) return;
            shouldOverrideColor = true;
            overrideColor = SnowballColorMod.Current;
        }
    }
}
