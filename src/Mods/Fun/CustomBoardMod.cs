using System;
using CascadeMenu.Mods.Core;
using GorillaNetworking;
using HarmonyLib;
using UnityEngine;

namespace CascadeMenu.Mods.Fun
{
    /// <summary>
    /// Custom Board: replaces the text on the city computer screen with your own
    /// message, in a color you pick. Only the board changes, and only in your
    /// game: other players still see the normal computer.
    ///
    /// Use \n in the text for a new line. The game redraws the screen often, so
    /// a Harmony postfix on UpdateScreen rewrites it each time.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class CustomBoardMod : Mod
    {
        internal static CustomBoardMod Instance;
        private static Harmony _harmony;
        private static bool _active;

        private static readonly string[] ColorNames =
        {
            "Green", "Cyan", "Blue", "Purple", "Pink", "Red", "Orange", "Yellow", "White", "Custom hex"
        };
        private static readonly string[] ColorHex =
        {
            "#39FF14", "#22D3EE", "#3B82F6", "#A855F7", "#EC4899", "#FF3B3B", "#F59E0B", "#FDE047", "#FFFFFF", ""
        };

        private string _text = "CASCADE";
        private int _color;
        private string _hex = "#39FF14";

        public CustomBoardMod()
        {
            Name = "Custom Board";
            isToggle = true;
            Instance = this;

            AddSetting(ModSetting.Text("text", "Board text",
                "What the city computer screen shows. Use \\n for a new line.",
                () => _text, v => _text = v ?? string.Empty));
            AddSetting(ModSetting.Dropdown("color", "Text color", "Color of the board text",
                ColorNames, () => _color, v => _color = v));
            AddSetting(ModSetting.Text("hex", "Custom hex", "#RRGGBB, used when Text color is Custom hex",
                () => _hex, v => _hex = Normalize(v)));
            AddSetting(ModSetting.Info("note", "Who sees it", "Only you. Other players see the normal computer.",
                () => _active ? "On" : "Off"));
        }

        public override void OnEnable()
        {
            if (!Patch())
            {
                ModKit.Notify("Custom Board", "This game build has no city computer to change.");
                SetActive(false);
                return;
            }
            _active = true;
            Redraw();
        }

        public override void OnDisable()
        {
            _active = false;
            Redraw();
        }

        /// <summary>Ask the game to repaint the screen, so the change shows at once.</summary>
        private static void Redraw()
        {
            try
            {
                GorillaComputer computer = GorillaComputer.instance;
                if (computer != null) AccessTools.Method(typeof(GorillaComputer), "UpdateScreen")?.Invoke(computer, null);
            }
            catch { }
        }

        internal string BuildText()
        {
            string body = (_text ?? string.Empty).Replace("\\n", "\n");
            string hex = _color >= 0 && _color < ColorHex.Length && ColorHex[_color].Length > 0 ? ColorHex[_color] : Normalize(_hex);
            return "<color=" + hex + ">" + body + "</color>";
        }

        private static string Normalize(string value)
        {
            value = (value ?? string.Empty).Trim();
            if (value.Length == 0) return "#FFFFFF";
            if (!value.StartsWith("#")) value = "#" + value;
            return ColorUtility.TryParseHtmlString(value, out _) ? value.ToUpperInvariant() : "#FFFFFF";
        }

        private static bool Patch()
        {
            if (_harmony != null) return true;
            try
            {
                var target = AccessTools.Method(typeof(GorillaComputer), "UpdateScreen");
                if (target == null) return false;
                _harmony = new Harmony("cascade.customboard");
                _harmony.Patch(target, postfix: new HarmonyMethod(typeof(CustomBoardMod), nameof(ScreenPostfix)));
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Custom Board patch failed: " + exception.Message);
                return false;
            }
        }

        private static readonly AccessTools.FieldRef<GorillaComputer, GorillaText> ScreenTextRef =
            AccessTools.FieldRefAccess<GorillaComputer, GorillaText>("screenText");

        private static void ScreenPostfix(GorillaComputer __instance)
        {
            if (!_active || Instance == null || __instance == null) return;
            try
            {
                GorillaText screen = ScreenTextRef(__instance);
                if (screen != null) screen.Set(Instance.BuildText());
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Custom Board draw: " + exception.Message);
            }
        }
    }
}
