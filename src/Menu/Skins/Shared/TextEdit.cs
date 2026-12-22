using System;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// One text box being typed into with a menu's on-screen keyboard (and the
    /// PC keyboard alongside it). Every menu style that draws its own keys uses
    /// this, so the keys, Shift and the limits behave the same everywhere.
    /// </summary>
    internal sealed class TextEdit
    {
        /// <summary>Key rows for free text: lower case letters (Shift for capitals) and a row of symbols.</summary>
        internal static readonly string[] Rows = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm", "-_.,!?@#'" };

        public readonly string Title;
        public readonly string Placeholder;
        public readonly int Max;
        public string Text;
        /// <summary>Next letter is a capital (one-shot, like a phone keyboard).</summary>
        public bool Shift;
        /// <summary>Every key applies at once (search boxes); else only Done applies.</summary>
        public readonly bool Live;

        private readonly Action<string> _set;

        public TextEdit(string title, string text, int max, string placeholder, Action<string> set, bool live = false)
        {
            Title = PageLines.Clean(title);
            Text = text ?? string.Empty;
            Max = max > 0 ? max : 64;
            Placeholder = string.IsNullOrEmpty(placeholder) ? "Type here..." : placeholder;
            _set = set;
            Live = live;
            Shift = Text.Length == 0;
            MenuSearch.Discard();
        }

        /// <summary>An editor for a text line (PageLines built with InlineText), or null.</summary>
        internal static TextEdit From(PageLine line)
        {
            if (line == null || line.TextSet == null) return null;
            string text;
            try { text = line.TextGet != null ? line.TextGet() ?? string.Empty : string.Empty; }
            catch { text = string.Empty; }
            return new TextEdit(line.Label, text, line.TextMax, line.Placeholder, line.TextSet);
        }

        /// <summary>What a letter key shows right now (follows Shift).</summary>
        internal string Label(char c)
        {
            return (Shift ? char.ToUpperInvariant(c) : c).ToString();
        }

        /// <summary>One key: a character from <see cref="Rows"/>, or SHIFT, SPACE, DEL, CLEAR.</summary>
        internal void Press(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            string text = Text ?? string.Empty;
            switch (key)
            {
                case "SHIFT": Shift = !Shift; return;
                case "SPACE": if (text.Length < Max) text += " "; break;
                case "DEL": if (text.Length > 0) text = text.Substring(0, text.Length - 1); break;
                case "CLEAR": text = string.Empty; Shift = true; break;
                default:
                    if (text.Length < Max)
                    {
                        char c = key[0];
                        if (char.IsLetter(c)) { c = Shift ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c); Shift = false; }
                        text += c;
                    }
                    break;
            }
            Text = text;
            if (Live) Apply();
        }

        /// <summary>Typing on a PC keyboard since the last call. True when the text changed.</summary>
        internal bool ReadPc()
        {
            string text = Text ?? string.Empty;
            if (!MenuSearch.ReadText(ref text, Max)) return false;
            Text = text;
            if (Live) Apply();
            return true;
        }

        /// <summary>Saves the text into the setting (Done).</summary>
        internal void Apply()
        {
            try { _set?.Invoke(Text ?? string.Empty); }
            catch (Exception e) { Plugin.Log?.LogWarning("Text box \"" + Title + "\": " + e.Message); }
        }

        /// <summary>The box's text with a caret, or the placeholder when empty.</summary>
        internal string Shown(string caretHex)
        {
            if (string.IsNullOrEmpty(Text)) return Placeholder;
            return Escape(Text) + "<color=#" + caretHex + ">|</color>";
        }

        internal bool Empty { get { return string.IsNullOrEmpty(Text); } }

        /// <summary>Stops typed "&lt;" from turning into rich-text tags.</summary>
        private static string Escape(string text)
        {
            return text.Replace("<", "<noparse><</noparse>");
        }
    }
}
