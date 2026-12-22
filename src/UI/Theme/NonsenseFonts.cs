using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using TMPro;
using UnityEngine;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// Fonts you can pick: one for the menu (macOS window / Glass Handheld) and
    /// one for nametags and ESP text. Each is a sharp font built from a font
    /// installed on your PC (falls back to the default when it is missing).
    /// </summary>
    internal static class NonsenseFonts
    {
        internal static readonly string[] Names =
        {
            "Default (Segoe UI)", "Arial", "Verdana", "Tahoma", "Trebuchet MS", "Bahnschrift",
            "Consolas", "Courier New", "Georgia", "Comic Sans MS", "Impact", "Game pixel font"
        };

        private static readonly Dictionary<int, TMP_FontAsset> Cache = new Dictionary<int, TMP_FontAsset>();
        private static int _menu;
        private static int _visual;

        /// <summary>Goes up when the nametag / ESP font changes (texts re-apply it).</summary>
        internal static int Version { get; private set; }

        /// <summary>Goes up when the menu font changes (UiSync re-applies it to every menu text).</summary>
        internal static int MenuVersion { get; private set; }

        /// <summary>One of the fonts the menu can use (the default, the game's, or one you picked).</summary>
        internal static bool IsMenuFont(TMP_FontAsset font)
        {
            if (font == null) return false;
            if (font == NonsenseUI.DefaultFont || font == NonsenseUI.GameFont) return true;
            foreach (TMP_FontAsset f in Cache.Values) if (f == font) return true;
            return false;
        }

        internal static int MenuIndex
        {
            get { return _menu; }
            set
            {
                value = Mathf.Clamp(value, 0, Names.Length - 1);
                if (value == _menu) return;
                _menu = value;
                MenuVersion++;
                NonsenseUI.ResetFont();
            }
        }

        internal static int VisualIndex
        {
            get { return _visual; }
            set
            {
                value = Mathf.Clamp(value, 0, Names.Length - 1);
                if (value == _visual) return;
                _visual = value;
                Version++;
            }
        }

        /// <summary>The nametag / ESP font.</summary>
        internal static TMP_FontAsset Visual
        {
            get { return Get(_visual) ?? NonsenseUI.DefaultFont; }
        }

        internal static TMP_FontAsset Get(int index)
        {
            if (index <= 0) return NonsenseUI.DefaultFont;
            TMP_FontAsset font;
            if (Cache.TryGetValue(index, out font) && font != null) return font;
            if (index == Names.Length - 1)
            {
                font = NonsenseUI.GameFont;
            }
            else
            {
                try
                {
                    font = TMP_FontAsset.CreateFontAsset(Names[index], "Regular", 64);
                    if (font != null)
                    {
                        font.name = "Nonsense " + Names[index];
                        font.hideFlags = HideFlags.DontSave;
                        TMP_FontAsset game = NonsenseUI.GameFont;
                        if (game != null) font.fallbackFontAssetTable = new List<TMP_FontAsset> { game };
                        if (font.material == null || font.material.shader == null) font = null;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Nonsense] Font '" + Names[index] + "' is not available: " + exception.Message);
                    font = null;
                }
            }
            if (font == null) font = NonsenseUI.DefaultFont;
            Cache[index] = font;
            return font;
        }

        /// <summary>Applies a new nametag / ESP font to everything that shows one.</summary>
        internal static void ApplyVisual(int index)
        {
            VisualIndex = index;
            // Name tag mods rebuild their tags (and through-wall materials) on restart.
            string[] mods = { "Name Tags" };
            for (int i = 0; i < mods.Length; i++)
            {
                Mod mod = ModRegistry.Find(mods[i]);
                if (mod == null || !mod.IsActive) continue;
                try
                {
                    mod.SetActive(false);
                    mod.SetActive(true);
                }
                catch { }
            }
        }
    }
}
