using System;
using System.Collections.Generic;
using System.Text;
using NonsenseMenu.UI;
using UnityEngine.InputSystem;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Search for the simple menus (Wave, handheld): finds every mod and
    /// setting on every page whose name contains the query, as ready-to-use
    /// lines grouped under their tab. Also reads typing from a PC keyboard.
    /// </summary>
    internal static class MenuSearch
    {
        internal const int MaxLength = 24;
        private const int MaxResults = 80;

        /// <summary>The rows of the on-menu keyboard.</summary>
        internal static readonly string[] KeyRows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };

        internal static void Find(List<NonsensePage> pages, string query, List<PageLine> into)
        {
            if (pages == null || string.IsNullOrEmpty(query)) return;
            string q = query.Trim();
            if (q.Length == 0) return;
            var scratch = new List<PageLine>(64);
            var seen = new HashSet<string>();
            int found = 0;
            foreach (NonsensePage page in pages)
            {
                if (page == null || page.HiddenFromSidebar) continue;
                scratch.Clear();
                try { PageLines.Build(page, null, scratch); }
                catch { continue; }

                bool headerAdded = false;
                foreach (PageLine line in scratch)
                {
                    if (line.Kind == LineKind.Header || line.Kind == LineKind.Image) continue;
                    if (string.IsNullOrEmpty(line.Label) || line.Label == "Open full view") continue;
                    if (line.Label.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string key = page.Title + "|" + line.Label;
                    if (!seen.Add(key)) continue;
                    if (!headerAdded)
                    {
                        into.Add(new PageLine { Label = PageLines.Clean(page.Title), Kind = LineKind.Header });
                        headerAdded = true;
                    }
                    into.Add(line);
                    if (++found >= MaxResults) return;
                }
            }
        }

        /// <summary>Adds one key press (a character, "DEL", "SPACE" or "CLEAR") to a query.</summary>
        internal static string Press(string query, string key)
        {
            query = query ?? string.Empty;
            switch (key)
            {
                case "DEL": return query.Length > 0 ? query.Substring(0, query.Length - 1) : query;
                case "CLEAR": return string.Empty;
                case "SPACE": return query.Length < MaxLength ? query + " " : query;
                default: return query.Length < MaxLength ? query + key : query;
            }
        }

        // ---- PC keyboard typing ---------------------------------------------
        private static readonly StringBuilder Typed = new StringBuilder();
        private static bool _hooked;
        private static Keyboard _hookedKeyboard;

        /// <summary>Applies what was typed on a PC keyboard since the last call. True when the query changed.</summary>
        internal static bool ReadKeyboard(ref string query)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !Hook(keyboard)) return false;

            string before = query ?? string.Empty;
            string text = Typed.ToString();
            Typed.Length = 0;
            foreach (char c in text)
            {
                if (char.IsLetterOrDigit(c)) query = Press(query, char.ToUpperInvariant(c).ToString());
                else if (c == ' ') query = Press(query, "SPACE");
            }
            if (keyboard.backspaceKey.wasPressedThisFrame) query = Press(query, "DEL");
            if (keyboard.escapeKey.wasPressedThisFrame) query = string.Empty;
            return query != before;
        }

        /// <summary>
        /// Free text typing (case and symbols kept) for a text field, up to
        /// <paramref name="max"/> characters. True when the text changed.
        /// </summary>
        internal static bool ReadText(ref string text, int max)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !Hook(keyboard)) return false;

            string before = text ?? string.Empty;
            var result = new StringBuilder(before);
            for (int i = 0; i < Typed.Length; i++)
            {
                char c = Typed[i];
                if (!char.IsControl(c) && result.Length < max) result.Append(c);
            }
            Typed.Length = 0;
            if (keyboard.backspaceKey.wasPressedThisFrame && result.Length > 0) result.Length--;
            text = result.ToString();
            return text != before;
        }

        private static bool Hook(Keyboard keyboard)
        {
            if (_hooked && _hookedKeyboard == keyboard) return true;
            if (_hookedKeyboard != null) _hookedKeyboard.onTextInput -= OnText;
            keyboard.onTextInput += OnText;
            _hookedKeyboard = keyboard;
            _hooked = true;
            Typed.Length = 0;
            return false;
        }

        /// <summary>Throws away typing that happened while no search was showing.</summary>
        internal static void Discard()
        {
            Typed.Length = 0;
        }

        private static void OnText(char c)
        {
            if (Typed.Length < 64) Typed.Append(c);
        }
    }
}
