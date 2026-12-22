using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Visual.Shaders;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Click GUI (menu style 7): the classic block-game client layout — every
    /// main tab is its own column side by side, with an accent title bar.
    /// Sub-tabs fold open and shut inside a column; click a mod to switch it,
    /// click a value to step it (or use the small arrows). The wheel or stick
    /// scrolls the column under the pointer. Click a column's title to fold it.
    /// </summary>
    internal sealed class ClickGuiMenu : PanelSkin
    {
        private const float Top = 46f, Pad = 10f, Col = 200f, Gap = 10f, HeadH = 34f, RowH = 26f;

        private static readonly string[] AccentNames = { "Purple", "Blue", "Red", "Green", "Orange", "Pink" };
        private static readonly Color[] Accents =
        {
            new Color(0.56f, 0.36f, 0.98f), new Color(0.24f, 0.56f, 1f), new Color(0.93f, 0.26f, 0.30f),
            new Color(0.25f, 0.80f, 0.45f), new Color(1f, 0.55f, 0.18f), new Color(0.97f, 0.36f, 0.66f)
        };

        private ConfigEntry<int> _accentEntry;
        private readonly Dictionary<string, bool> _expanded = new Dictionary<string, bool>();
        private readonly HashSet<int> _folded = new HashSet<int>();
        private int[] _scroll = new int[0];

        internal override int StyleId { get { return 7; } }
        protected override string SkinName { get { return "Click GUI"; } }
        protected override Vector2 PanelSize
        {
            get
            {
                int n = Mathf.Max(1, TabCount);
                return new Vector2(Pad * 2f + n * Col + (n - 1) * Gap, 940f);
            }
        }
        protected override float VrWidth { get { return 1.7f; } }
        protected override float ScreenFill { get { return 0.97f; } }
        protected override Color LaserColor { get { return Accent; } }
        protected override bool IsDragArea(float x, float y) { return y < Top; }

        private Color Accent
        {
            get
            {
                int i = _accentEntry != null ? Mathf.Clamp(_accentEntry.Value, 0, Accents.Length - 1) : 0;
                return Accents[i];
            }
        }

        protected override void OnInitialized()
        {
            if (Config != null && Config.File != null)
                _accentEntry = Config.File.Bind(SkinName, "Accent", 0,
                    new ConfigDescription("Title bar colour: 0 purple, 1 blue, 2 red, 3 green, 4 orange, 5 pink", new AcceptableValueRange<int>(0, Accents.Length - 1)));
        }

        protected override void AppendSignature(StringBuilder sb)
        {
            sb.Append('|').Append(_accentEntry != null ? _accentEntry.Value : 0);
        }

        protected override List<PageLine> OwnLines()
        {
            List<PageLine> list = OwnSettings();
            list.Insert(0, new PageLine
            {
                Label = "Accent", Kind = LineKind.Value,
                Value = () => AccentNames[_accentEntry != null ? Mathf.Clamp(_accentEntry.Value, 0, AccentNames.Length - 1) : 0],
                Dec = () => StepAccent(-1),
                Inc = () => StepAccent(1),
                Click = () => StepAccent(1)
            });
            return list;
        }

        private void StepAccent(int d)
        {
            if (_accentEntry == null) return;
            _accentEntry.Value = ((_accentEntry.Value + d) % Accents.Length + Accents.Length) % Accents.Length;
        }

        // ---------------------------------------------------------------
        private struct Item
        {
            public bool IsGroup;
            public string Group;
            public bool Open;
            public PageLine Line;
            /// <summary>One of a mod's settings, shown under it.</summary>
            public bool Sub;
        }

        // Mods whose settings are folded open under their row.
        private readonly HashSet<string> _modOpen = new HashSet<string>();

        protected override void OpenModSettingsHere(Mod mod)
        {
            if (mod == null) return;
            if (!_modOpen.Remove(mod.Name)) _modOpen.Add(mod.Name);
            MarkDirty();
        }

        private void AddLine(List<Item> items, PageLine l)
        {
            items.Add(new Item { Line = l });
            if (_modOpen.Count == 0 || !IsToggle(l) && l.Kind != LineKind.Action) return;
            Mod mod = ModRegistry.Find(l.Label);
            if (mod == null || !_modOpen.Contains(mod.Name)) return;
            foreach (PageLine s in ModSettingsLines(mod)) items.Add(new Item { Line = s, Sub = true });
        }

        private bool IsExpanded(int tab, string group, int index)
        {
            bool open;
            return _expanded.TryGetValue(tab + "|" + group, out open) ? open : index == 0;
        }

        private List<Item> ItemsOf(int tab)
        {
            var items = new List<Item>();
            List<string> groups = GroupsWithOwn(tab);
            if (groups.Count == 0)
            {
                foreach (PageLine l in LinesOf(tab, null)) AddLine(items, l);
                return items;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                string g = groups[i];
                bool open = IsExpanded(tab, g, i);
                items.Add(new Item { IsGroup = true, Group = g, Open = open });
                if (!open) continue;
                foreach (PageLine l in LinesWithOwn(tab, g))
                {
                    if (l.Kind == LineKind.Header && string.Equals(l.Label, g, System.StringComparison.OrdinalIgnoreCase)) continue;
                    AddLine(items, l);
                }
            }
            return items;
        }

        private int VisibleRows { get { return Mathf.Max(3, (int)((H - Top - Pad - HeadH - 8f) / RowH)); } }

        protected override void OnScroll(float x, float y, int dir)
        {
            int col = (int)((x - Pad) / (Col + Gap));
            if (col < 0 || col >= TabCount || _folded.Contains(col)) return;
            EnsureScroll();
            int max = Mathf.Max(0, ItemsOf(col).Count - VisibleRows);
            int next = Mathf.Clamp(_scroll[col] + dir * 3, 0, max);
            if (next == _scroll[col]) return;
            _scroll[col] = next;
            MarkDirty();
        }

        private void EnsureScroll()
        {
            if (_scroll.Length != TabCount) _scroll = new int[TabCount];
        }

        // ---------------------------------------------------------------
        protected override void Draw()
        {
            EnsureScroll();
            Color accent = Accent;
            Color text = new Color(0.92f, 0.92f, 0.95f);
            Color dim = new Color(0.62f, 0.62f, 0.68f);

            // Top strip: logo, name, count, close.
            Image strip = Box(0f, 0f, W, Top - 6f, new Color(0.07f, 0.07f, 0.09f, 0.92f), 10);
            GlassTarget.Mark(strip, false);
            Sprite(12f, 7f, 26f, 26f, PanelArt.Ring("cg_logo_" + AccentIndex(), 64, 11f, new[] { Lighter(accent, 0.35f), accent, Lighter(accent, 0.35f) }), Color.white);
            Text(46f, 0f, 300f, Top - 6f, "<b>Nonsense</b>  <color=#9a9aa6>Click GUI</color>", 18f, text);
            Text(W - 800f, 0f, 160f, Top - 6f, ModRegistry.EnabledCount + " enabled", 14f, dim, TextAlignmentOptions.MidlineRight);
            if (InRoom)
            {
                Image dcBg = Box(W - 620f, 6f, 140f, 28f, new Color(0.9f, 0.25f, 0.3f, 0.25f), 6);
                Text(W - 620f, 6f, 140f, 28f, "Disconnect", 13f, text, TextAlignmentOptions.Center);
                Hit(W - 620f, 6f, 140f, 28f, Disconnect, dcBg, new Color(0.9f, 0.25f, 0.3f, 0.55f));
            }
            Image searchBg = Box(W - 470f, 6f, 300f, 28f, new Color(1f, 1f, 1f, 0.06f), 6);
            Icon(W - 462f, 12f, 16f, NonsenseIcon.Search, dim);
            Text(W - 440f, 6f, 260f, 28f, "Search mods and settings...", 13f, dim);
            Hit(W - 470f, 6f, 300f, 28f, OpenSearch, searchBg, new Color(1f, 1f, 1f, 0.12f));
            Image styleBg = Box(W - 160f, 6f, 112f, 28f, new Color(accent.r, accent.g, accent.b, 0.25f), 6);
            Text(W - 160f, 6f, 112f, 28f, "Menu style", 13f, text, TextAlignmentOptions.Center);
            Hit(W - 160f, 6f, 112f, 28f, OpenStyles, styleBg, new Color(accent.r, accent.g, accent.b, 0.45f));
            Image closeBg = Box(W - 40f, 6f, 28f, 28f, new Color(1f, 1f, 1f, 0.06f), 6);
            Icon(W - 34f, 12f, 16f, NonsenseIcon.Close, text);
            Hit(W - 40f, 6f, 28f, 28f, () => SetOpen(false), closeBg, new Color(0.9f, 0.25f, 0.3f, 0.8f));

            int[] counts = EnabledPerTab();
            int visible = VisibleRows;
            for (int c = 0; c < TabCount; c++)
            {
                float x = Pad + c * (Col + Gap);
                float y = Top;
                bool folded = _folded.Contains(c);
                List<Item> items = folded ? new List<Item>() : ItemsOf(c);
                int shown = Mathf.Min(visible, items.Count);
                _scroll[c] = Mathf.Clamp(_scroll[c], 0, Mathf.Max(0, items.Count - visible));
                float bodyH = folded ? 0f : shown * RowH + 8f;

                // Column body, then the title bar on top.
                if (!folded)
                {
                    Image body = Box(x, y + HeadH - 8f, Col, bodyH + 8f, new Color(0.09f, 0.09f, 0.11f, 0.9f), 8);
                    GlassTarget.Mark(body, false);
                }
                Image head = Box(x, y, Col, HeadH, accent, 8);
                int tab = c;
                Hit(x, y, Col, HeadH, () => { if (!_folded.Remove(tab)) _folded.Add(tab); }, head, Lighter(accent, 0.15f));
                Icon(x + 9f, y + 9f, 16f, TabIcon(c), Color.white);
                Text(x + 32f, y, Col - 70f, HeadH, "<b>" + TabName(c) + "</b>", 16f, Color.white);
                if (counts.Length > c && counts[c] > 0)
                    Text(x + Col - 44f, y, 36f, HeadH, counts[c].ToString(), 13f, new Color(1f, 1f, 1f, 0.85f), TextAlignmentOptions.MidlineRight);
                if (folded) continue;

                float ry = y + HeadH + 2f;
                for (int i = 0; i < shown; i++)
                {
                    Item it = items[_scroll[c] + i];
                    DrawItem(c, it, x + 4f, ry, Col - 8f, accent, text, dim);
                    ry += RowH;
                }

                // Scroll bar.
                if (items.Count > visible)
                {
                    float trackY = y + HeadH + 2f, trackH = shown * RowH;
                    float thumbH = Mathf.Max(20f, trackH * visible / items.Count);
                    float thumbY = trackY + (trackH - thumbH) * _scroll[c] / Mathf.Max(1, items.Count - visible);
                    Box(x + Col - 4f, thumbY, 2f, thumbH, new Color(accent.r, accent.g, accent.b, 0.7f), 0);
                }
            }
        }

        private int AccentIndex() { return _accentEntry != null ? _accentEntry.Value : 0; }

        private void DrawItem(int tab, Item it, float x, float y, float w, Color accent, Color text, Color dim)
        {
            float h = RowH - 2f;
            if (it.IsGroup)
            {
                Image bg = Box(x, y, w, h, new Color(1f, 1f, 1f, 0.05f), 5);
                Icon(x + 5f, y + 5f, 14f, it.Open ? NonsenseIcon.ChevronDown : NonsenseIcon.ChevronRight, dim);
                Text(x + 23f, y, w - 28f, h, "<b>" + it.Group + "</b>", 14f, text);
                string g = it.Group;
                bool open = it.Open;
                Hit(x, y, w, h, () => _expanded[tab + "|" + g] = !open, bg, new Color(1f, 1f, 1f, 0.11f));
                return;
            }

            PageLine l = it.Line;
            if (it.Sub)
            {
                // A mod's setting: indented under it, with a guide line.
                Box(x + 4f, y, 2f, RowH, new Color(accent.r, accent.g, accent.b, 0.5f), 0);
                x += 10f; w -= 10f;
            }
            switch (l.Kind)
            {
                case LineKind.Header:
                    Text(x + 6f, y + 4f, w - 8f, h - 4f, (l.Label ?? "").ToUpperInvariant(), 11f, new Color(accent.r, accent.g, accent.b, 0.9f));
                    return;

                case LineKind.Info:
                    Text(x + 6f, y, w * 0.55f, h, l.Label, 13f, dim);
                    Text(x + w * 0.45f, y, w * 0.55f - 6f, h, l.ValueText, 13f, dim, TextAlignmentOptions.MidlineRight);
                    Hit(x, y, w, h, null).Line = l;
                    return;

                case LineKind.On:
                case LineKind.Off:
                {
                    bool on = l.On;
                    Image bg = Box(x, y, w, h, on ? new Color(accent.r, accent.g, accent.b, 0.24f) : new Color(1f, 1f, 1f, 0f), 4);
                    if (on) Box(x, y + 3f, 3f, h - 6f, accent, 0);
                    TextMeshProUGUI t = Text(x + 10f, y, w - 14f, h, l.Label, 14f, on ? Color.white : new Color(0.78f, 0.78f, 0.82f));
                    Hit(x, y, w, h, l.Click, bg, on ? new Color(accent.r, accent.g, accent.b, 0.36f) : new Color(1f, 1f, 1f, 0.07f), t, Color.white).Line = l;
                    return;
                }

                case LineKind.Action:
                {
                    Image bg = Box(x, y, w, h, new Color(1f, 1f, 1f, 0f), 4);
                    Text(x + 10f, y, w * 0.6f, h, l.Label, 14f, new Color(0.78f, 0.78f, 0.82f));
                    string v = l.ValueText;
                    Text(x + w * 0.5f, y, w * 0.5f - 6f, h, string.IsNullOrEmpty(v) ? "›" : v, 12f, accent, TextAlignmentOptions.MidlineRight, true);
                    Hit(x, y, w, h, l.Click, bg, new Color(1f, 1f, 1f, 0.07f)).Line = l;
                    return;
                }

                default:
                {
                    // Value: label, then  ‹ value ›  with its own arrows.
                    Image bg = Box(x, y, w, h, new Color(1f, 1f, 1f, 0f), 4);
                    Text(x + 10f, y, w * 0.52f, h, l.Label, 14f, new Color(0.78f, 0.78f, 0.82f));
                    Text(x + w * 0.48f, y, w * 0.52f - 20f, h, l.ValueText, 13f, Color.white, TextAlignmentOptions.MidlineRight);
                    Hit(x, y, w, h, l.Click, bg, new Color(1f, 1f, 1f, 0.07f)).Line = l;
                    if (IsStepper(l))
                    {
                        Image dec = Box(x + w * 0.48f - 16f, y + 4f, 14f, h - 8f, new Color(1f, 1f, 1f, 0f), 3);
                        Text(x + w * 0.48f - 16f, y, 14f, h, "‹", 16f, accent, TextAlignmentOptions.Center, true);
                        Hit(x + w * 0.48f - 18f, y, 18f, h, l.Dec, dec, new Color(1f, 1f, 1f, 0.12f)).Line = l;
                        Image inc = Box(x + w - 17f, y + 4f, 14f, h - 8f, new Color(1f, 1f, 1f, 0f), 3);
                        Text(x + w - 17f, y, 14f, h, "›", 16f, accent, TextAlignmentOptions.Center, true);
                        Hit(x + w - 19f, y, 19f, h, l.Inc, inc, new Color(1f, 1f, 1f, 0.12f)).Line = l;
                    }
                    return;
                }
            }
        }
    }
}
