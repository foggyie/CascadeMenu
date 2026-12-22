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
    /// Orbit (menu style 9): three soft cards that wrap around you in VR —
    /// sub-tabs on the left, the current sub-tab's mods as big tiles in the
    /// middle, and what's switched on right now on the right — with a dock of
    /// tab icons and a clock floating underneath. On the PC screen the cards
    /// sit flat. A tile's gear opens that mod's settings in the middle card.
    /// </summary>
    internal sealed class OrbitMenu : PanelSkin
    {
        private const float LW = 300f, CX = 320f, CW = 860f, RX = 1200f, RW = 300f, CardH = 700f;
        private const float DockY = 724f, DockH = 96f, TabStep = 78f, ClockW = 190f;
        private const float TileW = 256f, TileH = 120f, TileGapX = 18f, TileGapY = 18f, GridX = 28f, GridY = 84f;
        private const int Cols = 3, TileRows = 4, TilesPerPage = Cols * TileRows;
        private const float SetRowH = 52f, SetStep = 58f;
        private const int SetRowsPerPage = 9, GroupRows = 11, ActiveRows = 9;

        private static readonly Color CardColor = new Color(0.115f, 0.125f, 0.155f, 0.9f);
        private static readonly Color DockColor = new Color(0.085f, 0.09f, 0.11f, 0.94f);
        private static readonly Color Ink = new Color(0.07f, 0.08f, 0.1f);
        private static readonly Color Soft = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color TextMain = new Color(0.95f, 0.96f, 0.98f);
        private static readonly Color TextDim = new Color(0.62f, 0.65f, 0.72f);
        private static readonly Color Accent = new Color(0.42f, 0.66f, 1f);

        private static readonly int[] CurveSteps = { 0, 12, 22, 32 };
        private ConfigEntry<int> _curveEntry;

        private Mod _settingsMod;
        private int _setPage, _groupScroll, _activeScroll;

        // The card being drawn: its part and where it sits on the flat panel.
        private RectTransform _part, _left, _right, _dock;
        private float _ox, _oy;

        internal override int StyleId { get { return 9; } }
        protected override string SkinName { get { return "Orbit"; } }
        protected override Vector2 PanelSize { get { return new Vector2(RX + RW, DockY + DockH); } }
        protected override float VrWidth { get { return 1.9f; } }
        protected override float ScreenFill { get { return 0.92f; } }
        protected override Color LaserColor { get { return Accent; } }
        protected override bool IsDragArea(float x, float y) { return y < 70f || y > DockY; }

        private float Curve
        {
            get { return ScreenMode ? 0f : CurveSteps[_curveEntry != null ? Mathf.Clamp(_curveEntry.Value, 0, CurveSteps.Length - 1) : 2]; }
        }

        protected override void OnInitialized()
        {
            if (Config != null && Config.File != null)
                _curveEntry = Config.File.Bind(SkinName, "Curve", 2,
                    new ConfigDescription("How far the side cards wrap around you in VR: 0 flat, 1 a little, 2 normal, 3 a lot", new AcceptableValueRange<int>(0, CurveSteps.Length - 1)));
        }

        protected override void AppendSignature(StringBuilder sb)
        {
            sb.Append('|').Append(_settingsMod != null ? _settingsMod.Name : "-").Append('|').Append(_setPage)
              .Append('|').Append(_groupScroll).Append('|').Append(_activeScroll)
              .Append('|').Append(DateTime.Now.Minute).Append('|').Append(_curveEntry != null ? _curveEntry.Value : 2);
            if (_settingsMod != null)
                foreach (PageLine l in ModSettingsLines(_settingsMod)) sb.Append('|').Append(l.ValueText).Append(l.On ? '1' : '0');
        }

        protected override List<PageLine> OwnLines()
        {
            List<PageLine> list = OwnSettings();
            string[] names = { "Flat", "A little", "Normal", "A lot" };
            list.Insert(0, new PageLine
            {
                Label = "Curve (VR)", Kind = LineKind.Value,
                Value = () => names[_curveEntry != null ? Mathf.Clamp(_curveEntry.Value, 0, 3) : 2],
                Dec = () => StepCurve(-1), Inc = () => StepCurve(1), Click = () => StepCurve(1)
            });
            return list;
        }

        private void StepCurve(int d)
        {
            if (_curveEntry != null) _curveEntry.Value = Mathf.Clamp(_curveEntry.Value + d, 0, CurveSteps.Length - 1);
        }

        // ---------------------------------------------------------------
        // Navigation
        // ---------------------------------------------------------------
        private void SelectTab(int tab)
        {
            OpenTab(tab);
            _settingsMod = null;
            _groupScroll = 0;
            List<string> groups = GroupsWithOwn(tab);
            if (groups.Count > 0) Group = groups[0];
        }

        private void SelectGroup(string g)
        {
            OpenGroup(g);
            _settingsMod = null;
        }

        protected override void OpenModSettingsHere(Mod mod)
        {
            _settingsMod = mod;
            _setPage = 0;
            MarkDirty();
        }

        protected override void Back()
        {
            if (_settingsMod != null) { _settingsMod = null; MarkDirty(); return; }
            SetOpen(false);
        }

        private List<PageLine> Tiles()
        {
            var tiles = new List<PageLine>();
            foreach (PageLine l in LinesWithOwn(Tab, Group)) if (l.Kind != LineKind.Header) tiles.Add(l);
            return tiles;
        }

        protected override int PageCount { get { return Mathf.Max(1, (Tiles().Count + TilesPerPage - 1) / TilesPerPage); } }

        private static int Pages(int count, int per) { return Mathf.Max(1, (count + per - 1) / per); }

        protected override void OnScroll(float x, float y, int dir)
        {
            if (x < LW)
            {
                int max = Mathf.Max(0, GroupsWithOwn(Tab).Count - GroupRows);
                _groupScroll = Mathf.Clamp(_groupScroll + dir * 2, 0, max);
            }
            else if (x >= RX)
            {
                int max = Mathf.Max(0, ActiveMods().Count - ActiveRows);
                _activeScroll = Mathf.Clamp(_activeScroll + dir * 2, 0, max);
            }
            else if (_settingsMod != null)
                _setPage = Mathf.Clamp(_setPage + dir, 0, Pages(ModSettingsLines(_settingsMod).Count, SetRowsPerPage) - 1);
            else { TurnPage(dir); return; }
            MarkDirty();
        }

        private static List<Mod> ActiveMods()
        {
            var list = new List<Mod>();
            try
            {
                foreach (Mod m in ModRegistry.DiscoveredMods)
                    if (m != null && m.Enabled && m.isToggle) list.Add(m);
            }
            catch { }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        // ---------------------------------------------------------------
        // Tilted parts (VR)
        // ---------------------------------------------------------------
        protected override bool TiltedRay(Vector3 origin, Vector3 direction, out Vector3 hitWorld, out Vector2 local)
        {
            hitWorld = Vector3.zero; local = Vector2.zero;
            if (Curve <= 0f) return false;
            return RayToChild(_left, origin, direction, out hitWorld, out local)
                || RayToChild(_right, origin, direction, out hitWorld, out local)
                || RayToChild(_dock, origin, direction, out hitWorld, out local);
        }

        private RectTransform Part(string name, float x, float y, float w, float h, Vector2 pivot, Vector3 euler)
        {
            RectTransform r = NonsenseUI.TopLeft(name, Root, x, y, w, h);
            r.pivot = pivot;
            r.anchoredPosition = new Vector2(x + w * pivot.x, -y - h * (1f - pivot.y));
            r.localRotation = Quaternion.Euler(euler);
            _part = r; _ox = x; _oy = y;
            return r;
        }

        // Drawing in the current part (local coordinates) with hits on the flat panel.
        private Image B(float x, float y, float w, float h, Color c, int radius) { return Box(x, y, w, h, c, radius, _part); }
        private Image S(float x, float y, float w, float h, Sprite s, Color c) { return Sprite(x, y, w, h, s, c, Image.Type.Simple, _part); }
        private Image I(float x, float y, float size, NonsenseIcon icon, Color c) { return Icon(x, y, size, icon, c, _part); }
        private TextMeshProUGUI T(float x, float y, float w, float h, string text, float size, Color c,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false)
        { return Text(x, y, w, h, text, size, c, align, bold, _part); }
        private HitBox HitL(float x, float y, float w, float h, Action click, Image img = null, Color? over = null, TextMeshProUGUI label = null, Color? labelOver = null)
        { return Hit(_ox + x, _oy + y, w, h, click, img, over, label, labelOver); }

        // ---------------------------------------------------------------
        // Drawing
        // ---------------------------------------------------------------
        protected override void Draw()
        {
            if (Tab < 0 || Tab >= TabCount) SelectTab(0);
            float curve = Curve;

            _left = Part("Left", 0f, 0f, LW, CardH, new Vector2(1f, 1f), new Vector3(0f, -curve, 0f));
            DrawLeft();
            Part("Center", CX, 0f, CW, CardH, new Vector2(0f, 1f), Vector3.zero);
            if (_settingsMod != null) DrawSettings(); else DrawGrid();
            _right = Part("Right", RX, 0f, RW, CardH, new Vector2(0f, 1f), new Vector3(0f, curve, 0f));
            DrawRight();
            float dockW = (TabCount + 2) * TabStep + 24f + ClockW;
            _dock = Part("Dock", (W - dockW) * 0.5f, DockY, dockW, DockH, new Vector2(0.5f, 1f), new Vector3(curve * 0.7f, 0f, 0f));
            DrawDock(dockW);
        }

        private Image CardBg(float w, float h)
        {
            Image bg = B(0f, 0f, w, h, CardColor, 28);
            GlassTarget.Mark(bg, false);
            return bg;
        }

        private void DrawLeft()
        {
            CardBg(LW, CardH);
            T(24f, 20f, LW - 48f, 20f, "NONSENSE", 12f, TextDim, TextAlignmentOptions.MidlineLeft, true);
            I(24f, 46f, 22f, TabIcon(Tab), TextMain);
            T(54f, 40f, LW - 78f, 34f, "<b>" + TabName(Tab) + "</b>", 24f, TextMain);

            List<string> groups = GroupsWithOwn(Tab);
            if (groups.Count == 0) groups.Add(null);
            _groupScroll = Mathf.Clamp(_groupScroll, 0, Mathf.Max(0, groups.Count - GroupRows));
            float y = 92f;
            for (int i = _groupScroll; i < groups.Count && i < _groupScroll + GroupRows; i++)
            {
                string g = groups[i];
                bool on = g == Group && _settingsMod == null;
                Image row = B(14f, y, LW - 28f, 46f, on ? new Color(1f, 1f, 1f, 0.92f) : new Color(1f, 1f, 1f, 0f), 16);
                S(30f, y + 19f, 8f, 8f, NonsenseSprites.Circle(), on ? Accent : new Color(1f, 1f, 1f, 0.25f));
                TextMeshProUGUI t = T(50f, y, LW - 80f, 46f, g ?? "All", 16f, on ? Ink : TextMain, TextAlignmentOptions.MidlineLeft, on);
                HitL(14f, y, LW - 28f, 46f, () => SelectGroup(g), row, on ? Color.white : Soft, t, on ? Ink : Color.white);
                y += 52f;
            }
            if (groups.Count > GroupRows)
                T(24f, CardH - 40f, LW - 48f, 24f, (_groupScroll + 1) + "-" + Mathf.Min(groups.Count, _groupScroll + GroupRows) + " of " + groups.Count + "  (scroll)", 12f, TextDim);
        }

        private void DrawGrid()
        {
            CardBg(CW, CardH);
            string title = Group ?? TabName(Tab);
            T(GridX, 22f, CW - 300f, 40f, "<b>" + title + "</b>", 26f, TextMain);

            List<PageLine> tiles = Tiles();
            int pages = Pages(tiles.Count, TilesPerPage);
            Page = Mathf.Clamp(Page, 0, pages - 1);
            DrawPageControls(CW, Page, pages, () => TurnPage(-1), () => TurnPage(1));

            int first = Page * TilesPerPage;
            for (int i = 0; i < TilesPerPage && first + i < tiles.Count; i++)
            {
                int c = i % Cols, r = i / Cols;
                DrawTile(tiles[first + i], GridX + c * (TileW + TileGapX), GridY + r * (TileH + TileGapY));
            }
            if (tiles.Count == 0) T(GridX, GridY, CW - 56f, 30f, "Nothing here yet.", 16f, TextDim);
        }

        private void DrawPageControls(float cardW, int page, int pages, Action prev, Action next)
        {
            if (pages <= 1) return;
            float x = cardW - 28f - 40f;
            Image b = B(x, 24f, 40f, 36f, page < pages - 1 ? Soft : new Color(1f, 1f, 1f, 0.03f), 14);
            I(x + 12f, 34f, 16f, NonsenseIcon.ChevronRight, page < pages - 1 ? TextMain : TextDim);
            HitL(x, 24f, 40f, 36f, next, b, new Color(1f, 1f, 1f, 0.16f));
            x -= 46f;
            Image a = B(x, 24f, 40f, 36f, page > 0 ? Soft : new Color(1f, 1f, 1f, 0.03f), 14);
            I(x + 12f, 34f, 16f, NonsenseIcon.ChevronLeft, page > 0 ? TextMain : TextDim);
            HitL(x, 24f, 40f, 36f, prev, a, new Color(1f, 1f, 1f, 0.16f));
            T(x - 90f, 24f, 82f, 36f, (page + 1) + " / " + pages, 14f, TextDim, TextAlignmentOptions.MidlineRight);
        }

        private void DrawTile(PageLine l, float x, float y)
        {
            bool toggle = IsToggle(l);
            bool on = toggle && l.On;
            Color bg = on ? new Color(1f, 1f, 1f, 0.93f) : new Color(1f, 1f, 1f, 0.06f);
            Color fg = on ? Ink : TextMain;
            Image tile = B(x, y, TileW, TileH, bg, 22);
            TextMeshProUGUI label = T(x + 18f, y + 14f, TileW - 36f, 50f, l.Label, 17f, fg, TextAlignmentOptions.TopLeft, true);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.maxVisibleLines = 2;

            switch (l.Kind)
            {
                case LineKind.On:
                case LineKind.Off:
                {
                    HitL(x, y, TileW, TileH, l.Click, tile, on ? Color.white : new Color(1f, 1f, 1f, 0.12f)).Line = l;
                    Image pill = B(x + 18f, y + TileH - 40f, 56f, 24f, on ? Accent : new Color(1f, 1f, 1f, 0.1f), 12);
                    T(x + 18f, y + TileH - 40f, 56f, 24f, on ? "On" : "Off", 13f, on ? Color.white : TextDim, TextAlignmentOptions.Center, true);
                    Mod mod = ModRegistry.Find(l.Label);
                    if (mod != null && mod.HasSettings)
                    {
                        Image g = B(x + TileW - 52f, y + TileH - 50f, 38f, 38f, on ? new Color(0f, 0f, 0f, 0.08f) : Soft, 19);
                        I(x + TileW - 43f, y + TileH - 41f, 20f, NonsenseIcon.Gear, fg);
                        HitL(x + TileW - 56f, y + TileH - 54f, 46f, 46f, () => { _settingsMod = mod; _setPage = 0; }, g, on ? new Color(0f, 0f, 0f, 0.18f) : new Color(1f, 1f, 1f, 0.18f));
                    }
                    return;
                }

                case LineKind.Info:
                    T(x + 18f, y + TileH - 44f, TileW - 36f, 30f, l.ValueText, 20f, Accent, TextAlignmentOptions.MidlineLeft, true);
                    HitL(x, y, TileW, TileH, null).Line = l;
                    return;

                case LineKind.Action:
                    HitL(x, y, TileW, TileH, l.Click, tile, new Color(1f, 1f, 1f, 0.12f)).Line = l;
                    T(x + 18f, y + TileH - 42f, TileW - 70f, 28f, l.ValueText, 15f, Accent, TextAlignmentOptions.MidlineLeft, true);
                    I(x + TileW - 40f, y + TileH - 38f, 20f, NonsenseIcon.ChevronRight, TextDim);
                    return;

                default:
                {
                    HitL(x, y, TileW, TileH, l.Click, tile, new Color(1f, 1f, 1f, 0.12f)).Line = l;
                    float cy = y + TileH - 46f, cw = TileW - 36f;
                    B(x + 18f, cy, cw, 32f, new Color(0f, 0f, 0f, 0.25f), 16);
                    T(x + 52f, cy, cw - 68f, 32f, l.ValueText, 15f, TextMain, TextAlignmentOptions.Center, true);
                    if (IsStepper(l))
                    {
                        Image dec = B(x + 20f, cy + 2f, 28f, 28f, Soft, 14);
                        I(x + 27f, cy + 9f, 14f, NonsenseIcon.ChevronLeft, TextMain);
                        HitL(x + 18f, cy, 34f, 32f, l.Dec, dec, new Color(1f, 1f, 1f, 0.2f)).Line = l;
                        Image inc = B(x + 18f + cw - 30f, cy + 2f, 28f, 28f, Soft, 14);
                        I(x + 18f + cw - 23f, cy + 9f, 14f, NonsenseIcon.ChevronRight, TextMain);
                        HitL(x + 18f + cw - 34f, cy, 34f, 32f, l.Inc, inc, new Color(1f, 1f, 1f, 0.2f)).Line = l;
                    }
                    return;
                }
            }
        }

        private void DrawSettings()
        {
            Mod mod = _settingsMod;
            CardBg(CW, CardH);
            Image back = B(GridX - 6f, 24f, 40f, 36f, Soft, 14);
            I(GridX + 6f, 34f, 16f, NonsenseIcon.ChevronLeft, TextMain);
            HitL(GridX - 6f, 24f, 40f, 36f, () => _settingsMod = null, back, new Color(1f, 1f, 1f, 0.16f));
            T(GridX + 46f, 22f, CW - 360f, 40f, "<b>" + mod.Name + "</b>  <color=#9aa3b5><size=70%>Settings</size></color>", 26f, TextMain);

            List<PageLine> lines = ModSettingsLines(mod);
            int pages = Pages(lines.Count, SetRowsPerPage);
            _setPage = Mathf.Clamp(_setPage, 0, pages - 1);
            DrawPageControls(CW, _setPage, pages, () => _setPage = Mathf.Max(0, _setPage - 1), () => _setPage = Mathf.Min(pages - 1, _setPage + 1));

            int first = _setPage * SetRowsPerPage;
            for (int i = 0; i < SetRowsPerPage && first + i < lines.Count; i++)
                DrawSetting(lines[first + i], GridX, GridY + i * SetStep, CW - GridX * 2f);
            if (lines.Count == 0) T(GridX, GridY, CW - 56f, 30f, "No settings.", 16f, TextDim);
        }

        private void DrawSetting(PageLine l, float x, float y, float w)
        {
            if (l.Kind == LineKind.Header)
            {
                T(x + 6f, y + 20f, w, 28f, (l.Label ?? "").ToUpperInvariant(), 12f, Accent, TextAlignmentOptions.MidlineLeft, true);
                return;
            }
            Image row = B(x, y, w, SetRowH, new Color(1f, 1f, 1f, 0.045f), 18);
            T(x + 18f, y, w * 0.55f, SetRowH, l.Label, 16f, l.Kind == LineKind.Info ? TextDim : TextMain);
            switch (l.Kind)
            {
                case LineKind.Info:
                    T(x + w * 0.4f, y, w * 0.6f - 18f, SetRowH, l.ValueText, 16f, TextMain, TextAlignmentOptions.MidlineRight);
                    return;
                case LineKind.On:
                case LineKind.Off:
                {
                    bool on = l.On;
                    float sx = x + w - 66f, sy = y + 13f;
                    B(sx, sy, 48f, 26f, on ? Accent : new Color(1f, 1f, 1f, 0.12f), 13);
                    S(on ? sx + 25f : sx + 3f, sy + 3f, 20f, 20f, NonsenseSprites.Circle(), Color.white);
                    HitL(x, y, w, SetRowH, l.Click, row, new Color(1f, 1f, 1f, 0.09f)).Line = l;
                    return;
                }
                case LineKind.Action:
                {
                    string v = l.ValueText;
                    B(x + w - 150f, y + 9f, 134f, 34f, Accent, 17);
                    T(x + w - 150f, y + 9f, 134f, 34f, Fit(string.IsNullOrEmpty(v) ? "Go" : v, 16), 14f, Color.white, TextAlignmentOptions.Center, true);
                    HitL(x, y, w, SetRowH, l.Click, row, new Color(1f, 1f, 1f, 0.09f)).Line = l;
                    return;
                }
                default:
                {
                    HitL(x, y, w, SetRowH, l.Click, row, new Color(1f, 1f, 1f, 0.09f)).Line = l;
                    float cw = 230f, cx = x + w - cw - 12f, cy = y + 9f;
                    B(cx, cy, cw, 34f, new Color(0f, 0f, 0f, 0.25f), 17);
                    T(cx + 36f, cy, cw - 72f, 34f, l.ValueText, 15f, Color.white, TextAlignmentOptions.Center, true);
                    if (IsStepper(l))
                    {
                        Image dec = B(cx + 3f, cy + 3f, 28f, 28f, Soft, 14);
                        I(cx + 10f, cy + 10f, 14f, NonsenseIcon.ChevronLeft, TextMain);
                        HitL(cx, cy, 36f, 34f, l.Dec, dec, new Color(1f, 1f, 1f, 0.2f)).Line = l;
                        Image inc = B(cx + cw - 31f, cy + 3f, 28f, 28f, Soft, 14);
                        I(cx + cw - 24f, cy + 10f, 14f, NonsenseIcon.ChevronRight, TextMain);
                        HitL(cx + cw - 36f, cy, 36f, 34f, l.Inc, inc, new Color(1f, 1f, 1f, 0.2f)).Line = l;
                    }
                    return;
                }
            }
        }

        private void DrawRight()
        {
            CardBg(RW, CardH);
            List<Mod> active = ActiveMods();
            T(24f, 20f, RW - 48f, 20f, "ON NOW", 12f, TextDim, TextAlignmentOptions.MidlineLeft, true);
            T(24f, 40f, RW - 48f, 34f, "<b>" + active.Count + "</b> <size=60%>active</size>", 24f, TextMain);

            _activeScroll = Mathf.Clamp(_activeScroll, 0, Mathf.Max(0, active.Count - ActiveRows));
            float y = 92f;
            for (int i = _activeScroll; i < active.Count && i < _activeScroll + ActiveRows; i++)
            {
                Mod m = active[i];
                Image row = B(14f, y, RW - 28f, 46f, Soft, 16);
                S(28f, y + 19f, 8f, 8f, NonsenseSprites.Circle(), Accent);
                T(46f, y, RW - 110f, 46f, m.Name, 15f, TextMain);
                I(RW - 52f, y + 14f, 18f, NonsenseIcon.Close, TextDim);
                string name = m.Name;
                HitL(14f, y, RW - 28f, 46f, () => ModRegistry.SetEnabledByName(name, false), row, new Color(0.9f, 0.3f, 0.35f, 0.35f));
                y += 52f;
            }
            if (active.Count == 0) T(24f, 96f, RW - 48f, 40f, "Nothing on. Tap a tile to switch a mod on.", 14f, TextDim);

            // Quick buttons.
            float by = CardH - 70f, bw = (RW - 28f - 10f) / 2f;
            Image rc = B(14f, by, bw, 50f, Soft, 18);
            I(30f, by + 15f, 20f, NonsenseIcon.Recenter, TextMain);
            T(56f, by, bw - 48f, 50f, "Recenter", 14f, TextMain);
            HitL(14f, by, bw, 50f, Recenter, rc, new Color(1f, 1f, 1f, 0.16f));
            Image off = B(24f + bw, by, bw, 50f, Soft, 18);
            I(40f + bw, by + 15f, 20f, NonsenseIcon.Close, TextMain);
            T(66f + bw, by, bw - 48f, 50f, "All off", 14f, TextMain);
            HitL(24f + bw, by, bw, 50f, ModRegistry.DisableAll, off, new Color(0.9f, 0.3f, 0.35f, 0.4f));
        }

        private void DrawDock(float dockW)
        {
            Image bg = B(0f, 0f, dockW, DockH, DockColor, 40);
            GlassTarget.Mark(bg, false);
            int[] counts = EnabledPerTab();
            for (int i = 0; i < TabCount; i++)
            {
                float x = 18f + i * TabStep;
                bool on = i == Tab;
                int t = i;
                Image c = S(x + 6f, 14f, 60f, 60f, NonsenseSprites.Circle(), on ? new Color(1f, 1f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0f));
                I(x + 23f, 31f, 26f, TabIcon(i), on ? Ink : TextMain);
                if (!on && counts.Length > i && counts[i] > 0) S(x + 33f, 80f, 6f, 6f, NonsenseSprites.Circle(), Accent);
                HitL(x + 6f, 14f, 60f, 60f, () => SelectTab(t), c, on ? Color.white : new Color(1f, 1f, 1f, 0.12f));
            }
            // Search and the style list.
            float ex = 18f + TabCount * TabStep;
            Image sc = S(ex + 6f, 14f, 60f, 60f, NonsenseSprites.Circle(), new Color(1f, 1f, 1f, 0.08f));
            I(ex + 23f, 31f, 26f, NonsenseIcon.Search, TextMain);
            HitL(ex + 6f, 14f, 60f, 60f, OpenSearch, sc, new Color(1f, 1f, 1f, 0.2f));
            ex += TabStep;
            Image st = S(ex + 6f, 14f, 60f, 60f, NonsenseSprites.Circle(), new Color(1f, 1f, 1f, 0.08f));
            I(ex + 23f, 31f, 26f, NonsenseIcon.Palette, TextMain);
            HitL(ex + 6f, 14f, 60f, 60f, OpenStyles, st, new Color(1f, 1f, 1f, 0.2f));

            // Divider and clock.
            float cx = dockW - ClockW;
            B(cx, 22f, 1.5f, DockH - 44f, new Color(1f, 1f, 1f, 0.12f), 0);
            T(cx + 18f, 18f, ClockW - 30f, 36f, "<b>" + DateTime.Now.ToString("HH:mm") + "</b>", 26f, TextMain);
            T(cx + 18f, 52f, ClockW - 30f, 22f, TabName(Tab), 13f, TextDim);
        }
    }
}
