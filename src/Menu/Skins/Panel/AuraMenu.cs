using System;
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
    /// Aura (menu style 8): a dark menu with a soft gradient glow. An icon
    /// rail on the left picks the tab; the main card has a gradient header,
    /// a close (power) and a settings (gear) button, sub-tab chips and big
    /// pill rows that fill with the gradient when they're on. The sliders
    /// button on a mod opens its settings in a second card beside it.
    /// Pages turn with the dots, the arrows, the wheel or the stick.
    /// </summary>
    internal sealed class AuraMenu : PanelSkin
    {
        // Layout (panel units).
        private const float RailW = 84f, MX = 96f, MW = 480f, SX = 592f, SW = 400f, PagerY = 548f;
        private const float RowH = 52f, RowStep = 62f, SetRowH = 48f, SetStep = 54f;
        private const int RowsPerPage = 6, SetRowsPerPage = 7;
        private const int OwnFirstRows = 4; // rows that fit under the gradient and size pickers

        private static readonly string[] PresetNames = { "Sunset", "Ocean", "Neon", "Ember", "Mono" };
        private static readonly string[][] PresetHex =
        {
            new[] { "#3FD0C9", "#7B5CFF", "#FF4FA3", "#FF9A3C" },
            new[] { "#34E1FF", "#2F7BFF", "#6A5CFF", "#B06CFF" },
            new[] { "#39FF9E", "#22D3EE", "#A855F7", "#FF3FD1" },
            new[] { "#FFD23F", "#FF8A3C", "#FF4D4D", "#C2185B" },
            new[] { "#E5E7EB", "#9CA3AF", "#6B7280", "#D1D5DB" },
        };
        private static readonly string[] SizeNames = { "S", "M", "L" };
        private static readonly float[] SizeFill = { 0.6f, 0.75f, 0.9f };

        private static readonly Color Card = new Color(0.106f, 0.094f, 0.094f, 0.97f);
        private static readonly Color RailBg = new Color(0.078f, 0.071f, 0.071f, 0.97f);
        private static readonly Color PillOff = new Color(0.145f, 0.129f, 0.129f, 1f);
        private static readonly Color TextMain = new Color(0.96f, 0.94f, 0.94f);
        private static readonly Color TextDim = new Color(0.62f, 0.58f, 0.58f);

        private ConfigEntry<int> _presetEntry;
        private ConfigEntry<int> _screenEntry;
        private int _groupStart;
        private Mod _settingsMod;
        private int _setPage;

        internal override int StyleId { get { return 8; } }
        protected override string SkinName { get { return "Aura"; } }
        protected override Vector2 PanelSize { get { return new Vector2(SX + SW, 600f); } }
        protected override float VrWidth { get { return 1.05f; } }
        protected override float ScreenFill
        {
            get { return SizeFill[_screenEntry != null ? Mathf.Clamp(_screenEntry.Value, 0, 2) : 1]; }
        }
        protected override Color LaserColor { get { return Stops[2]; } }

        protected override bool IsDragArea(float x, float y)
        {
            // The header of the main card and of the settings card.
            return y < 100f && (x >= MX && x <= MX + MW || _settingsMod != null && x >= SX);
        }

        private int Preset { get { return _presetEntry != null ? Mathf.Clamp(_presetEntry.Value, 0, PresetHex.Length - 1) : 0; } }

        private Color[] _stops;
        private int _stopsFor = -1;
        private Color[] Stops
        {
            get
            {
                int p = Preset;
                if (_stops == null || _stopsFor != p)
                {
                    _stops = new Color[4];
                    for (int i = 0; i < 4; i++) _stops[i] = PanelArt.Hex(PresetHex[p][i]);
                    _stopsFor = p;
                }
                return _stops;
            }
        }

        protected override void OnInitialized()
        {
            if (Config == null || Config.File == null) return;
            _presetEntry = Config.File.Bind(SkinName, "Gradient", 0,
                new ConfigDescription("Gradient: 0 Sunset, 1 Ocean, 2 Neon, 3 Ember, 4 Mono", new AcceptableValueRange<int>(0, PresetHex.Length - 1)));
            _screenEntry = Config.File.Bind(SkinName, "Screen Size", 1,
                new ConfigDescription("Size on the PC screen: 0 small, 1 medium, 2 large", new AcceptableValueRange<int>(0, 2)));
        }

        protected override void AppendSignature(StringBuilder sb)
        {
            sb.Append('|').Append(Preset).Append('|').Append(_groupStart).Append('|').Append(_setPage)
              .Append('|').Append(_settingsMod != null ? _settingsMod.Name : "-")
              .Append('|').Append(_screenEntry != null ? _screenEntry.Value : 1);
            if (_settingsMod != null)
                foreach (PageLine l in SettingsLines()) sb.Append('|').Append(l.ValueText).Append(l.On ? '1' : '0');
        }

        // ---------------------------------------------------------------
        // Navigation
        // ---------------------------------------------------------------
        private bool OwnView { get { return Tab >= 0 && Tab == SettingsTab && Group == SkinName; } }

        private void SelectTab(int tab)
        {
            OpenTab(tab);
            _groupStart = 0;
            List<string> groups = GroupsWithOwn(tab);
            if (groups.Count > 0) Group = groups[0];
        }

        private void GoHome()
        {
            Tab = -1; Group = null; Page = 0; _groupStart = 0;
            MarkDirty();
        }

        protected override void Back()
        {
            if (_settingsMod != null) { _settingsMod = null; MarkDirty(); return; }
            if (Tab >= 0) { GoHome(); return; }
            SetOpen(false);
        }

        private List<PageLine> MainLines()
        {
            if (Tab < 0) return HomeLines();
            return LinesWithOwn(Tab, Group);
        }

        private List<PageLine> HomeLines()
        {
            var list = new List<PageLine>();
            int[] counts = EnabledPerTab();
            for (int i = 0; i < TabCount; i++)
            {
                int t = i;
                int n = counts.Length > i ? counts[i] : 0;
                list.Add(new PageLine
                {
                    Label = TabName(i), Kind = LineKind.Action,
                    Value = () => n > 0 ? n + " on" : "",
                    Click = () => SelectTab(t)
                });
            }
            return list;
        }

        protected override int PageCount
        {
            get { return OwnView ? OwnPages(OwnSettings().Count) : Mathf.Max(1, (MainLines().Count + RowsPerPage - 1) / RowsPerPage); }
        }

        /// <summary>Settings → Aura: a first page with the pickers, then full pages of rows.</summary>
        private static int OwnPages(int count) { return 1 + (Mathf.Max(0, count - OwnFirstRows) + SetRowsPerPage - 1) / SetRowsPerPage; }

        private List<PageLine> SettingsLines() { return ModSettingsLines(_settingsMod); }

        private int SetPageCount(int count) { return Mathf.Max(1, (count + SetRowsPerPage - 1) / SetRowsPerPage); }

        protected override void OnScroll(float x, float y, int dir)
        {
            if (_settingsMod != null && x >= SX)
            {
                int pages = SetPageCount(SettingsLines().Count);
                int next = Mathf.Clamp(_setPage + dir, 0, pages - 1);
                if (next != _setPage) { _setPage = next; MarkDirty(); }
                return;
            }
            TurnPage(dir);
        }

        protected override void OpenModSettingsHere(Mod mod)
        {
            _settingsMod = mod;
            _setPage = 0;
            MarkDirty();
        }

        private void OpenSettings(Mod mod)
        {
            _settingsMod = ReferenceEquals(_settingsMod, mod) ? null : mod;
            _setPage = 0;
            MarkDirty();
        }

        // ---------------------------------------------------------------
        // Baked art (per gradient preset)
        // ---------------------------------------------------------------
        private Sprite Header(int w, int h)
        {
            Color[] s = Stops;
            return PanelArt.Bake("aura_head_" + Preset + "_" + w + "x" + h, w, h, 22, true, (u, v) =>
            {
                Color c = PanelArt.Stops(s, u);
                c.a = Mathf.Pow(1f - v, 1.7f) * 0.95f;
                return c;
            });
        }

        private Sprite PillOn(int w, int h)
        {
            Color a = Stops[3], b = Stops[2];
            return PanelArt.Bake("aura_pill_" + Preset + "_" + w + "x" + h, w, h, h / 2, false, (u, v) => Color.Lerp(a, b, u));
        }

        private Sprite Square(int size, int radius)
        {
            Color[] s = Stops;
            return PanelArt.Bake("aura_sq_" + Preset + "_" + size, size, size, radius, false, (u, v) => PanelArt.Stops(s, (u + v) * 0.5f));
        }

        private Sprite Logo(int preset)
        {
            Color[] s = Stops;
            return PanelArt.Logo("aura_logo_" + preset, 96, 16f, new[] { s[0], s[1], s[2], s[3], s[0] });
        }

        // ---------------------------------------------------------------
        // Drawing
        // ---------------------------------------------------------------
        protected override void Draw()
        {
            DrawRail();
            DrawMain();
            if (_settingsMod != null) DrawSettings();
        }

        private void DrawRail()
        {
            Image bg = Box(0f, 0f, RailW, H, RailBg, 22);
            GlassTarget.Mark(bg, false);
            Image logoHit = Box(14f, 16f, 56f, 56f, new Color(1f, 1f, 1f, 0f), 14);
            Sprite(20f, 22f, 44f, 44f, Logo(Preset), Color.white);
            Hit(14f, 16f, 56f, 56f, GoHome, logoHit, new Color(1f, 1f, 1f, 0.07f));

            int[] counts = EnabledPerTab();
            // Squeeze the tab buttons when there are many, so none run off the rail.
            float step = Mathf.Min(54f, (H - 92f - 12f) / Mathf.Max(1, TabCount));
            float d = Mathf.Min(46f, step - 6f);
            float off = (46f - d) * 0.5f;
            for (int i = 0; i < TabCount; i++)
            {
                float y = 92f + i * step;
                bool active = i == Tab;
                int t = i;
                Image sq;
                if (active) sq = Sprite(19f + off, y, d, d, Square(46, 14), Color.white);
                else sq = Box(19f + off, y, d, d, new Color(1f, 1f, 1f, 0f), 14);
                float icon = Mathf.Min(24f, d - 14f);
                Icon(19f + off + (d - icon) * 0.5f, y + (d - icon) * 0.5f, icon, TabIcon(i), active ? Color.white : new Color(0.56f, 0.52f, 0.52f));
                if (!active && counts.Length > i && counts[i] > 0) Sprite(19f + off + d - 8f, y + 4f, 7f, 7f, NonsenseSprites.Circle(), Stops[2]);
                Hit(19f + off, y, d, d, () => SelectTab(t), sq, active ? Color.white : new Color(1f, 1f, 1f, 0.08f));
            }
        }

        private void SquareButton(float x, float y, NonsenseIcon icon, Action click, bool power = false)
        {
            Image b = Box(x, y, 44f, 44f, new Color(1f, 1f, 1f, 0.13f), 12);
            if (power)
            {
                // A plain power symbol: a ring with a bar.
                Sprite(x + 12f, y + 13f, 20f, 20f, NonsenseSprites.CircleRing(2.4f), Color.white);
                Box(x + 20.9f, y + 9f, 2.2f, 12f, Color.white, 0);
            }
            else Icon(x + 11f, y + 11f, 22f, icon, Color.white);
            Hit(x, y, 44f, 44f, click, b, new Color(1f, 1f, 1f, 0.24f));
        }

        private void DrawMain()
        {
            Image card = Box(MX, 0f, MW, H, Card, 22);
            GlassTarget.Mark(card, false);
            Sprite(MX, 0f, MW, 150f, Header((int)MW, 150), Color.white);

            string title, subtitle;
            float tx = MX + 26f;
            if (Tab < 0)
            {
                Sprite(MX + 24f, 26f, 36f, 36f, Logo(Preset), Color.white);
                tx = MX + 70f;
                title = "Nonsense";
                subtitle = ModRegistry.EnabledCount + " mods on";
            }
            else
            {
                title = TabName(Tab);
                subtitle = Tab < SimpleTabs.Tabs.Length ? SimpleTabs.Tabs[Tab].Subtitle : "";
            }
            Text(tx, 20f, MW - (tx - MX) - 250f, 40f, "<b>" + title + "</b>", 30f, Color.white);
            Text(MX + 26f, 60f, MW - 170f, 22f, subtitle, 14f, new Color(1f, 1f, 1f, 0.72f));

            SquareButton(MX + MW - 26f - 44f - 162f, 24f, NonsenseIcon.Search, OpenSearch);
            SquareButton(MX + MW - 26f - 44f - 108f, 24f, NonsenseIcon.Palette, OpenStyles);

            SquareButton(MX + MW - 26f - 44f - 54f, 24f, NonsenseIcon.Close, () => SetOpen(false), true);
            int st = SettingsTab;
            SquareButton(MX + MW - 26f - 44f, 24f, NonsenseIcon.Gear, () => { if (Tab == st) GoHome(); else SelectTab(st); });

            float y0 = 120f;
            if (Tab >= 0)
            {
                List<string> groups = GroupsWithOwn(Tab);
                if (groups.Count > 0) { DrawChips(groups); y0 = 152f; }
            }

            if (OwnView) { DrawOwn(y0); return; }

            List<PageLine> lines = MainLines();
            int pages = Mathf.Max(1, (lines.Count + RowsPerPage - 1) / RowsPerPage);
            Page = Mathf.Clamp(Page, 0, pages - 1);
            int first = Page * RowsPerPage;
            for (int i = 0; i < RowsPerPage && first + i < lines.Count; i++)
                DrawRow(lines[first + i], MX + 20f, y0 + i * RowStep, MW - 40f, Tab < 0 ? first + i : -1);
            if (lines.Count == 0) Text(MX + 26f, y0 + 10f, MW - 52f, 30f, "Nothing here yet.", 16f, TextDim);

            DrawPager(MX, MW, Page, pages, () => TurnPage(-1), () => TurnPage(1), p => { Page = p; MarkDirty(); });
        }

        private void DrawChips(List<string> groups)
        {
            float x = MX + 20f, right = MX + MW - 20f, y = 104f, h = 34f;
            _groupStart = Mathf.Clamp(_groupStart, 0, Mathf.Max(0, groups.Count - 1));
            if (_groupStart > 0)
            {
                Image prev = Box(x, y, 30f, h, new Color(1f, 1f, 1f, 0.08f), 17);
                Icon(x + 7f, y + 9f, 16f, NonsenseIcon.ChevronLeft, TextMain);
                Hit(x, y, 30f, h, () => _groupStart = Mathf.Max(0, _groupStart - 1), prev, new Color(1f, 1f, 1f, 0.16f));
                x += 36f;
            }
            for (int i = _groupStart; i < groups.Count; i++)
            {
                string g = groups[i];
                float w = Mathf.Clamp(g.Length * 8.6f + 30f, 58f, 190f);
                bool last = i == groups.Count - 1;
                if (x + w > right - (last ? 0f : 36f))
                {
                    Image next = Box(right - 30f, y, 30f, h, new Color(1f, 1f, 1f, 0.08f), 17);
                    Icon(right - 23f, y + 9f, 16f, NonsenseIcon.ChevronRight, TextMain);
                    Hit(right - 30f, y, 30f, h, () => _groupStart++, next, new Color(1f, 1f, 1f, 0.16f));
                    break;
                }
                bool on = g == Group;
                Image chip = on ? Sprite(x, y, w, h, PillOn((int)w, (int)h), Color.white)
                                : Box(x, y, w, h, new Color(1f, 1f, 1f, 0.07f), 17);
                Text(x, y, w, h, g, 14f, on ? Color.white : new Color(0.82f, 0.78f, 0.78f), TextAlignmentOptions.Center, on);
                Hit(x, y, w, h, () => OpenGroup(g), chip, on ? Color.white : new Color(1f, 1f, 1f, 0.14f));
                x += w + 8f;
            }
        }

        private void DrawRow(PageLine l, float x, float y, float w, int homeTab)
        {
            switch (l.Kind)
            {
                case LineKind.Header:
                    Text(x + 6f, y + 18f, w - 12f, 30f, (l.Label ?? "").ToUpperInvariant(), 13f, Stops[1], TextAlignmentOptions.MidlineLeft, true);
                    return;

                case LineKind.Info:
                    Text(x + 22f, y, w * 0.55f, RowH, l.Label, 16f, TextDim);
                    Text(x + w * 0.4f, y, w * 0.6f - 22f, RowH, l.ValueText, 16f, TextMain, TextAlignmentOptions.MidlineRight);
                    Hit(x, y, w, RowH, null).Line = l;
                    return;

                case LineKind.On:
                case LineKind.Off:
                {
                    bool on = l.On;
                    Mod mod = ModRegistry.Find(l.Label);
                    bool gear = mod != null && mod.HasSettings;
                    Image bg = on ? Sprite(x, y, w, RowH, PillOn((int)w, (int)RowH), Color.white) : Box(x, y, w, RowH, PillOff, 26);
                    TextMeshProUGUI t = Text(x + 24f, y, w - (gear ? 84f : 40f), RowH, l.Label, 18f, on ? Color.white : new Color(0.86f, 0.82f, 0.82f), TextAlignmentOptions.MidlineLeft, on);
                    Hit(x, y, w, RowH, l.Click, bg, on ? new Color(1f, 0.93f, 0.93f) : new Color(0.2f, 0.18f, 0.18f, 1f), t, Color.white).Line = l;
                    if (gear)
                    {
                        bool open = ReferenceEquals(_settingsMod, mod);
                        Image b = Box(x + w - 48f, y + 7f, 38f, 38f, on || open ? new Color(0f, 0f, 0f, 0.22f) : new Color(1f, 1f, 1f, 0.06f), 12);
                        Icon(x + w - 39f, y + 16f, 20f, NonsenseIcon.Sliders, Color.white);
                        Hit(x + w - 50f, y + 4f, 44f, 44f, () => OpenSettings(mod), b, new Color(0f, 0f, 0f, 0.36f));
                    }
                    return;
                }

                case LineKind.Action:
                {
                    Image bg = Box(x, y, w, RowH, PillOff, 26);
                    if (homeTab >= 0)
                    {
                        Icon(x + 20f, y + 14f, 24f, TabIcon(homeTab), Stops[2]);
                        Text(x + 56f, y, w * 0.6f, RowH, l.Label, 18f, TextMain);
                    }
                    else Text(x + 24f, y, w * 0.62f, RowH, l.Label, 18f, TextMain);
                    Text(x + w * 0.45f, y, w * 0.55f - 44f, RowH, l.ValueText, 15f, Stops[3], TextAlignmentOptions.MidlineRight, true);
                    Icon(x + w - 36f, y + 17f, 18f, NonsenseIcon.ChevronRight, TextDim);
                    Hit(x, y, w, RowH, l.Click, bg, new Color(0.2f, 0.18f, 0.18f, 1f)).Line = l;
                    return;
                }

                default:
                    DrawValue(l, x, y, w, RowH, 18f, 160f, PillOff, 26);
                    return;
            }
        }

        /// <summary>A value: label on the left, ‹ value › on the right.</summary>
        private void DrawValue(PageLine l, float x, float y, float w, float h, float font, float ctlW, Color bgColor, int radius)
        {
            Image bg = Box(x, y, w, h, bgColor, radius);
            Text(x + 22f, y, w - ctlW - 34f, h, l.Label, font, TextMain);
            Hit(x, y, w, h, l.Click, bg, Lighter(bgColor, 0.05f)).Line = l;
            float cx = x + w - ctlW - 8f, ch = h - 12f, cy = y + 6f;
            Box(cx, cy, ctlW, ch, new Color(0f, 0f, 0f, 0.28f), (int)(ch / 2f));
            Text(cx + 30f, cy, ctlW - 60f, ch, l.ValueText, font - 3f, Color.white, TextAlignmentOptions.Center, true);
            if (!IsStepper(l)) return;
            Image dec = Box(cx + 2f, cy + 2f, ch - 4f, ch - 4f, new Color(1f, 1f, 1f, 0.06f), (int)(ch / 2f - 2f));
            Icon(cx + ch / 2f - 7f, cy + ch / 2f - 7f, 14f, NonsenseIcon.ChevronLeft, TextMain);
            Hit(cx, cy, ch + 4f, ch, l.Dec, dec, new Color(1f, 1f, 1f, 0.18f)).Line = l;
            Image inc = Box(cx + ctlW - ch + 2f, cy + 2f, ch - 4f, ch - 4f, new Color(1f, 1f, 1f, 0.06f), (int)(ch / 2f - 2f));
            Icon(cx + ctlW - ch / 2f - 7f, cy + ch / 2f - 7f, 14f, NonsenseIcon.ChevronRight, TextMain);
            Hit(cx + ctlW - ch - 4f, cy, ch + 4f, ch, l.Inc, inc, new Color(1f, 1f, 1f, 0.18f)).Line = l;
        }

        private void DrawPager(float px, float pw, int page, int pages, Action prev, Action next, Action<int> jump)
        {
            if (pages <= 1) return;
            float y = PagerY;
            Image a = Box(px + 20f, y, 38f, 38f, new Color(1f, 1f, 1f, page > 0 ? 0.1f : 0.04f), 19);
            Icon(px + 31f, y + 11f, 16f, NonsenseIcon.ChevronLeft, page > 0 ? TextMain : TextDim);
            Hit(px + 20f, y, 38f, 38f, prev, a, new Color(1f, 1f, 1f, 0.2f));
            Image b = Box(px + pw - 58f, y, 38f, 38f, new Color(1f, 1f, 1f, page < pages - 1 ? 0.1f : 0.04f), 19);
            Icon(px + pw - 47f, y + 11f, 16f, NonsenseIcon.ChevronRight, page < pages - 1 ? TextMain : TextDim);
            Hit(px + pw - 58f, y, 38f, 38f, next, b, new Color(1f, 1f, 1f, 0.2f));

            int shown = Mathf.Min(pages, 12);
            float total = (shown - 1) * 16f + 26f;
            float dx = px + pw * 0.5f - total * 0.5f;
            int firstDot = Mathf.Clamp(page - shown / 2, 0, pages - shown);
            for (int i = 0; i < shown; i++)
            {
                int p = firstDot + i;
                bool on = p == page;
                float w = on ? 26f : 8f;
                if (on) Sprite(dx, y + 15f, w, 8f, PillOn(26, 8), Color.white);
                else Sprite(dx, y + 15f, w, 8f, NonsenseSprites.Circle(), new Color(1f, 1f, 1f, 0.25f));
                Hit(dx - 4f, y + 5f, w + 8f, 28f, () => jump(p));
                dx += w + 8f;
            }
        }

        private void DrawSettings()
        {
            Mod mod = _settingsMod;
            Image card = Box(SX, 0f, SW, H, Card, 22);
            GlassTarget.Mark(card, false);
            Sprite(SX, 0f, SW, 120f, Header((int)SW, 120), Color.white);
            Text(SX + 24f, 20f, SW - 100f, 36f, "<b>" + mod.Name + "</b>", 26f, Color.white);
            Text(SX + 24f, 56f, SW - 100f, 22f, "Settings", 14f, new Color(1f, 1f, 1f, 0.72f));
            Image x = Box(SX + SW - 24f - 40f, 22f, 40f, 40f, new Color(1f, 1f, 1f, 0.13f), 12);
            Icon(SX + SW - 24f - 30f, 32f, 20f, NonsenseIcon.Close, Color.white);
            Hit(SX + SW - 24f - 40f, 22f, 40f, 40f, () => { _settingsMod = null; }, x, new Color(1f, 1f, 1f, 0.24f));

            List<PageLine> lines = SettingsLines();
            int pages = SetPageCount(lines.Count);
            _setPage = Mathf.Clamp(_setPage, 0, pages - 1);
            int first = _setPage * SetRowsPerPage;
            float y0 = 112f;
            for (int i = 0; i < SetRowsPerPage && first + i < lines.Count; i++)
                DrawSetting(lines[first + i], SX + 16f, y0 + i * SetStep, SW - 32f);
            if (lines.Count == 0) Text(SX + 24f, y0 + 10f, SW - 48f, 30f, "No settings.", 16f, TextDim);
            DrawPager(SX, SW, _setPage, pages,
                () => _setPage = Mathf.Max(0, _setPage - 1),
                () => _setPage = Mathf.Min(pages - 1, _setPage + 1),
                p => _setPage = p);
        }

        private void DrawSetting(PageLine l, float x, float y, float w)
        {
            Color rowBg = new Color(1f, 1f, 1f, 0.04f);
            switch (l.Kind)
            {
                case LineKind.Header:
                    Text(x + 8f, y + 18f, w - 16f, 28f, (l.Label ?? "").ToUpperInvariant(), 12f, Stops[1], TextAlignmentOptions.MidlineLeft, true);
                    return;

                case LineKind.Info:
                    Text(x + 14f, y, w * 0.5f, SetRowH, l.Label, 15f, TextDim);
                    Text(x + w * 0.4f, y, w * 0.6f - 14f, SetRowH, l.ValueText, 15f, TextMain, TextAlignmentOptions.MidlineRight);
                    return;

                case LineKind.On:
                case LineKind.Off:
                {
                    bool on = l.On;
                    Image bg = Box(x, y, w, SetRowH, rowBg, 14);
                    Text(x + 14f, y, w - 90f, SetRowH, l.Label, 16f, TextMain);
                    // Switch.
                    float sx = x + w - 62f, sy = y + 11f;
                    if (on) Sprite(sx, sy, 48f, 26f, PillOn(48, 26), Color.white);
                    else Box(sx, sy, 48f, 26f, new Color(0.18f, 0.16f, 0.16f, 1f), 13);
                    Sprite(on ? sx + 25f : sx + 3f, sy + 3f, 20f, 20f, NonsenseSprites.Circle(), Color.white);
                    Hit(x, y, w, SetRowH, l.Click, bg, new Color(1f, 1f, 1f, 0.08f)).Line = l;
                    return;
                }

                case LineKind.Action:
                {
                    Image bg = Box(x, y, w, SetRowH, rowBg, 14);
                    Text(x + 14f, y, w - 176f, SetRowH, l.Label, 16f, TextMain);
                    string v = l.ValueText;
                    if (string.IsNullOrEmpty(v)) v = "Go";
                    Sprite(x + w - 152f, y + 8f, 142f, 32f, PillOn(142, 32), Color.white);
                    Text(x + w - 152f, y + 8f, 142f, 32f, Fit(v, 16), 14f, Color.white, TextAlignmentOptions.Center, true);
                    Hit(x, y, w, SetRowH, l.Click, bg, new Color(1f, 1f, 1f, 0.08f)).Line = l;
                    return;
                }

                default:
                    DrawValue(l, x, y, w, SetRowH, 16f, 168f, rowBg, 14);
                    return;
            }
        }

        // Settings → Aura: gradient swatches, menu size S / M / L, then the shared options.
        protected override List<PageLine> OwnLines()
        {
            List<PageLine> list = OwnSettings();
            list.Insert(0, new PageLine
            {
                Label = "Gradient", Kind = LineKind.Value, Value = () => PresetNames[Preset],
                Dec = () => SetPreset(Preset - 1), Inc = () => SetPreset(Preset + 1), Click = () => SetPreset(Preset + 1)
            });
            list.Insert(1, new PageLine
            {
                Label = "Menu size (PC)", Kind = LineKind.Value,
                Value = () => SizeNames[_screenEntry != null ? Mathf.Clamp(_screenEntry.Value, 0, 2) : 1],
                Dec = () => SetScreen(-1), Inc = () => SetScreen(1), Click = () => SetScreen(1)
            });
            return list;
        }

        private void SetPreset(int p)
        {
            if (_presetEntry != null) _presetEntry.Value = (p % PresetHex.Length + PresetHex.Length) % PresetHex.Length;
        }

        private void SetScreen(int d)
        {
            if (_screenEntry != null) _screenEntry.Value = Mathf.Clamp(_screenEntry.Value + d, 0, 2);
        }

        private void DrawOwn(float y)
        {
            float x = MX + 20f, w = MW - 40f;
            List<PageLine> rest = OwnSettings();
            int pages = OwnPages(rest.Count);
            Page = Mathf.Clamp(Page, 0, pages - 1);
            DrawPager(MX, MW, Page, pages, () => TurnPage(-1), () => TurnPage(1), p => { Page = p; MarkDirty(); });
            if (Page > 0)
            {
                int first = OwnFirstRows + (Page - 1) * SetRowsPerPage;
                for (int i = 0; i < SetRowsPerPage && first + i < rest.Count; i++) DrawSetting(rest[first + i], x, y + i * SetStep, w);
                return;
            }
            Text(x + 4f, y, w, 22f, "Gradient", 15f, TextDim);
            float sw = (w - 4f * 10f) / 5f;
            for (int i = 0; i < PresetHex.Length; i++)
            {
                int p = i;
                Color[] s = new Color[4];
                for (int k = 0; k < 4; k++) s[k] = PanelArt.Hex(PresetHex[i][k]);
                float sx = x + i * (sw + 10f), sy = y + 26f;
                Image sprite = Sprite(sx, sy, sw, 40f, PanelArt.Bake("aura_sw_" + i, (int)sw, 40, 12, false, (u, v) => PanelArt.Stops(s, u)), Color.white);
                if (i == Preset) Outline(sx - 3f, sy - 3f, sw + 6f, 46f, Color.white, 14, 2);
                Hit(sx, sy, sw, 40f, () => SetPreset(p), sprite, new Color(1f, 1f, 1f, 0.85f));
            }

            float y2 = y + 80f;
            Text(x + 4f, y2, w, 22f, "Menu size (PC)", 15f, TextDim);
            int cur = _screenEntry != null ? Mathf.Clamp(_screenEntry.Value, 0, 2) : 1;
            Box(x, y2 + 26f, w, 40f, PillOff, 20);
            float segW = (w - 8f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                int v = i;
                float sx = x + 4f + i * segW;
                Image seg = i == cur ? Sprite(sx, y2 + 30f, segW, 32f, PillOn((int)segW, 32), Color.white)
                                     : Box(sx, y2 + 30f, segW, 32f, new Color(1f, 1f, 1f, 0f), 16);
                Text(sx, y2 + 30f, segW, 32f, SizeNames[i], 15f, i == cur ? Color.white : TextDim, TextAlignmentOptions.Center, true);
                Hit(sx, y2 + 30f, segW, 32f, () => { if (_screenEntry != null) _screenEntry.Value = v; }, seg, i == cur ? Color.white : new Color(1f, 1f, 1f, 0.07f));
            }

            float ry = y2 + 82f;
            for (int i = 0; i < OwnFirstRows && i < rest.Count; i++)
            {
                DrawSetting(rest[i], x, ry, w);
                ry += SetStep;
            }
        }
    }
}
