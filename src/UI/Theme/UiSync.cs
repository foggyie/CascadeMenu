using System;
using NonsenseMenu.Menu;
using TMPro;
using UnityEngine;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// Keeps every text of ours in step with Settings:
    /// - Menu font: menus, HUDs, notifications and pop-ups that were built
    ///   before the font changed (or that make their own text) switch to it.
    /// - Menu name: texts already on screen swap the old name for the new one.
    /// Only UI text (TextMeshProUGUI) under Nonsense's own objects is touched, so
    /// name tags / ESP keep their own font and the game's text is left alone.
    /// </summary>
    internal sealed class UiSync : MonoBehaviour
    {
        // Brand version starts at 0: a saved custom name (loaded = version 1)
        // renames the texts built before it loaded on the first frame.
        private int _fontVersion = -1, _brandVersion;
        private float _nextSweep;

        private void LateUpdate()
        {
            try
            {
                bool fontChanged = _fontVersion != NonsenseFonts.MenuVersion;
                bool brandChanged = _brandVersion != MenuBrand.Version;
                if (!fontChanged && !brandChanged && Time.unscaledTime < _nextSweep) return;
                _nextSweep = Time.unscaledTime + 2f;

                if (brandChanged) RenameAll(MenuBrand.Previous);
                _brandVersion = MenuBrand.Version;

                SyncFonts(fontChanged);
                _fontVersion = NonsenseFonts.MenuVersion;
            }
            catch (Exception e)
            {
                _nextSweep = Time.unscaledTime + 10f;
                Plugin.Log?.LogWarning("UI sync: " + e.Message);
            }
        }

        private static void SyncFonts(bool includeHidden)
        {
            TMP_FontAsset want = NonsenseUI.Font;
            if (want == null) return;
            TextMeshProUGUI[] texts = FindObjectsByType<TextMeshProUGUI>(
                includeHidden ? FindObjectsInactive.Include : FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < texts.Length; i++)
            {
                TextMeshProUGUI t = texts[i];
                if (t == null || t.font == want || !NonsenseFonts.IsMenuFont(t.font)) continue;
                if (!MenuBrand.IsOurs(t.transform)) continue;
                t.font = want;
            }
        }

        private static void RenameAll(string previous)
        {
            TMP_Text[] texts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text t = texts[i];
                if (t == null || !MenuBrand.IsOurs(t.transform)) continue;
                string s = t.text;
                if (string.IsNullOrEmpty(s)) continue;
                string next = MenuBrand.Swap(s, previous);
                if (MenuBrand.Custom) next = MenuBrand.Rename(next);
                if (!string.Equals(next, s, StringComparison.Ordinal)) t.text = next;
            }
        }
    }
}
