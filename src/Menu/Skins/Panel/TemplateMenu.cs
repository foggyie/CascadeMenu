using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BepInEx.Configuration;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Template (menu style 10): the classic hand-held Gorilla Tag menu
    /// layout. The panel sits above your hand; it has a big italic title with
    /// the page number, an FPS line, eight long buttons per page, tall
    /// &lt; &gt; page buttons on both sides and a Disconnect bar on top. Buttons
    /// fill with a gradient when on, and values get - and + pieces.
    ///
    /// Layout and themes inspired by StupidTemplate by ZlothY29IQ (Apache-2.0,
    /// itself from iiTemplate); drawn here with Nonsense's own panel engine.
    /// </summary>
    internal sealed class TemplateMenu : PanelSkin
    {
        // Panel units: side buttons, gaps, main body.
        private const float SideW = 46f, SideGap = 10f, BodyW = 430f, BodyH = 610f, TopBar = 44f, TopGap = 10f;
        private const float RowH = 50f, RowGap = 8f;
        private const int Rows = 8;

        private static float BodyX { get { return SideW + SideGap; } }
        private static float BodyY { get { return TopBar + TopGap; } }

        private sealed class Theme
        {
            public string Name;
            public Color BgA, BgB, OnA, OnB, OffA, OffB, Edge;
        }

        private static Color C(byte r, byte g, byte b) { return new Color32(r, g, b, 255); }

        private static readonly Theme[] Themes =
        {
            new Theme { Name = "Purple", BgA = C(23, 16, 46), BgB = C(38, 25, 73), OnA = C(95, 75, 216), OnB = C(139, 109, 255), OffA = C(17, 13, 32), OffB = C(31, 23, 54), Edge = C(9, 7, 18) },
            new Theme { Name = "Blue", BgA = C(12, 20, 44), BgB = C(20, 36, 78), OnA = C(42, 110, 230), OnB = C(86, 160, 255), OffA = C(10, 16, 34), OffB = C(20, 30, 58), Edge = C(5, 9, 20) },
            new Theme { Name = "Red", BgA = C(40, 10, 14), BgB = C(70, 18, 26), OnA = C(205, 45, 60), OnB = C(255, 96, 104), OffA = C(30, 9, 12), OffB = C(52, 16, 22), Edge = C(16, 4, 6) },
            new Theme { Name = "Mint", BgA = C(10, 34, 30), BgB = C(16, 58, 50), OnA = C(36, 180, 140), OnB = C(96, 232, 190), OffA = C(8, 26, 23), OffB = C(15, 44, 38), Edge = C(4, 14, 12) },
            new Theme { Name = "Monochrome", BgA = C(18, 18, 20), BgB = C(36, 36, 40), OnA = C(150, 150, 158), OnB = C(225, 225, 232), OffA = C(14, 14, 16), OffB = C(30, 30, 34), Edge = C(6, 6, 7) },
            new Theme { Name = "Sunset", BgA = C(36, 14, 30), BgB = C(62, 22, 44), OnA = C(240, 100, 60), OnB = C(255, 170, 90), OffA = C(28, 11, 24), OffB = C(48, 18, 36), Edge = C(14, 5, 12) },
        };

        private ConfigEntry<int> _themeEntry;
        private ConfigEntry<bool> _rainbowEntry, _outlineEntry, _verticalEntry, _fpsEntry, _disconnectEntry, _animateEntry;

        // A mod whose settings are shown instead of the list (from its gear piece).
        private Mod _modView;
        private TextMeshProUGUI _fpsText;
        private float _fps;

        // Images re-coloured every frame for rainbow / animated colours.
        private readonly List<KeyValuePair<Image, float>> _live = new List<KeyValuePair<Image, float>>();
        private readonly List<KeyValuePair<Image, bool>> _liveButtons = new List<KeyValuePair<Image, bool>>();

        internal override int StyleId { get { return 10; } }
        protected override string SkinName { get { return "Template"; } }
        protected override Vector2 PanelSize { get { return new Vector2(BodyW + 2f * (SideW + SideGap), TopBar + TopGap + BodyH); } }
        protected override float VrWidth { get { return 0.42f; } }
        protected override float ScreenFill { get { return 0.85f; } }
        protected override Color LaserColor { get { return Lighter(Th.OnB, 0.2f); } }
        protected override bool IsDragArea(float x, float y) { return y > BodyY && y < BodyY + 80f && x > BodyX && x < BodyX + BodyW; }
        protected override bool DefaultHoldInHand { get { return true; } }

        private Theme Th { get { return Themes[_themeEntry != null ? Mathf.Clamp(_themeEntry.Value, 0, Themes.Length - 1) : 0]; } }
        private bool Rainbow { get { return _rainbowEntry != null && _rainbowEntry.Value; } }
        private bool Animated { get { return Rainbow || (_animateEntry != null && _animateEntry.Value); } }

        protected override void OnInitialized()
        {
            if (Config == null || Config.File == null) return;
            ConfigFile f = Config.File;
            _themeEntry = f.Bind(SkinName, "Theme", 0, new ConfigDescription("0 purple, 1 blue, 2 red, 3 mint, 4 monochrome, 5 sunset", new AcceptableValueRange<int>(0, Themes.Length - 1)));
            _rainbowEntry = f.Bind(SkinName, "Rainbow", false, "Rainbow colours that slowly change");
            _animateEntry = f.Bind(SkinName, "Animated Colours", false, "The theme's gradients slowly pulse");
            _outlineEntry = f.Bind(SkinName, "Outline", false, "A dark outline around the menu");
            _verticalEntry = f.Bind(SkinName, "Vertical Gradients", false, "Button gradients run top to bottom instead of left to right");
            _fpsEntry = f.Bind(SkinName, "FPS Counter", true, "Shows FPS under the title");
            _disconnectEntry = f.Bind(SkinName, "Disconnect Button", true, "A Disconnect bar above the menu");
        }

        protected override void AppendSignature(StringBuilder sb)
        {
            sb.Append('|').Append(_themeEntry != null ? _themeEntry.Value : 0)
              .Append(Rainbow ? 'r' : '-').Append(_animateEntry != null && _animateEntry.Value ? 'a' : '-')
              .Append(_outlineEntry != null && _outlineEntry.Value ? 'o' : '-')
              .Append(_verticalEntry != null && _verticalEntry.Value ? 'v' : '-')
              .Append(_fpsEntry != null && _fpsEntry.Value ? 'f' : '-')
              .Append(_disconnectEntry != null && _disconnectEntry.Value ? 'd' : '-')
              .Append(NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom ? 'R' : '-');
            if (_modView != null)
            {
                sb.Append("|M").Append(_modView.Name).Append(_modView.Enabled ? '1' : '0');
                foreach (PageLine l in ModSettingsLines(_modView)) sb.Append('|').Append(l.ValueText).Append(l.On ? '1' : '0');
            }
        }

        // ---------------------------------------------------------------
        // Theme settings (Settings > Template)
        // ---------------------------------------------------------------
        protected override List<PageLine> OwnLines()
        {
            var list = new List<PageLine>();
            list.Add(new PageLine
            {
                Label = "Theme", Kind = LineKind.Value,
                Value = () => Th.Name,
                Dec = () => StepTheme(-1), Inc = () => StepTheme(1), Click = () => StepTheme(1)
            });
            AddToggle(list, "Rainbow", _rainbowEntry);
            AddToggle(list, "Animated colours", _animateEntry);
            AddToggle(list, "Outline", _outlineEntry);
            AddToggle(list, "Vertical gradients", _verticalEntry);
            AddToggle(list, "FPS counter", _fpsEntry);
            AddToggle(list, "Disconnect button", _disconnectEntry);
            list.AddRange(OwnSettings());
            return list;
        }

        private void AddToggle(List<PageLine> list, string label, ConfigEntry<bool> entry)
        {
            if (entry == null) return;
            list.Add(new PageLine
            {
                Label = label,
                Kind = entry.Value ? LineKind.On : LineKind.Off,
                IsOn = () => entry.Value,
                Click = () => { entry.Value = !entry.Value; MarkDirty(); }
            });
        }

        private void StepTheme(int d)
        {
            if (_themeEntry == null) return;
            _themeEntry.Value = ((_themeEntry.Value + d) % Themes.Length + Themes.Length) % Themes.Length;
            MarkDirty();
        }

        // ---------------------------------------------------------------
        // What the list shows: tabs → sub-tabs → lines (or a mod's settings)
        // ---------------------------------------------------------------
        private struct Item
        {
            public string Label;
            public System.Action Click;
            public PageLine Line;
            public bool Back;
        }

        private List<Item> Items()
        {
            var items = new List<Item>();
            if (_modView != null)
            {
                Mod mod = _modView;
                items.Add(new Item { Label = "Return", Back = true, Click = Back });
                items.Add(new Item
                {
                    Line = new PageLine
                    {
                        Label = mod.Name,
                        Kind = mod.Enabled ? LineKind.On : LineKind.Off,
                        IsOn = () => mod.Enabled,
                        Click = () => { mod.Toggle(); MarkDirty(); }
                    }
                });
                foreach (PageLine l in ModSettingsLines(mod)) items.Add(new Item { Line = l });
                return items;
            }

            if (Tab < 0)
            {
                for (int i = 0; i < TabCount; i++)
                {
                    int tab = i;
                    items.Add(new Item { Label = TabName(i), Click = () => OpenTab(tab) });
                }
                return items;
            }

            List<string> groups = GroupsWithOwn(Tab);
            if (groups.Count > 0 && Group == null)
            {
                items.Add(new Item { Label = "Return to Main", Back = true, Click = Back });
                foreach (string g in groups)
                {
                    string group = g;
                    items.Add(new Item { Label = g, Click = () => OpenGroup(group) });
                }
                return items;
            }

            items.Add(new Item { Label = groups.Count > 0 ? "Return to " + TabName(Tab) : "Return to Main", Back = true, Click = Back });
            foreach (PageLine l in LinesWithOwn(Tab, Group))
            {
                if (l == null) continue;
                if (l.Kind == LineKind.Header && string.Equals(l.Label, Group, System.StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new Item { Line = l });
            }
            return items;
        }

        protected override void Back()
        {
            if (_modView != null) { _modView = null; Page = 0; MarkDirty(); return; }
            base.Back();
        }

        protected override void OpenModSettingsHere(Mod mod)
        {
            if (mod == null) return;
            _modView = mod;
            Page = 0;
            MarkDirty();
        }

        protected override int PageCount { get { return Mathf.Max(1, (Items().Count + Rows - 1) / Rows); } }

        // Pages wrap around, like the classic menus.
        private void Flip(int d)
        {
            int pages = PageCount;
            Page = ((Page + d) % pages + pages) % pages;
            MarkDirty();
        }

        protected override void OnScroll(float x, float y, int dir) { Flip(dir); }

        // ---------------------------------------------------------------
        // Drawing
        // ---------------------------------------------------------------
        private Sprite Gradient(string tag, int w, int h, int radius, Color a, Color b, bool vertical)
        {
            string key = "tpl_" + tag + "_" + w + "x" + h + "_" + radius + "_" + ColorUtility.ToHtmlStringRGB(a) + ColorUtility.ToHtmlStringRGB(b) + (vertical ? "v" : "h");
            return PanelArt.Bake(key, w, h, radius, false, (u, v) => Color.Lerp(a, b, vertical ? v : u));
        }

        private bool Vertical { get { return _verticalEntry != null && _verticalEntry.Value; } }

        /// <summary>A button background: themed gradient, or white shading that Tick() tints.</summary>
        private Image ButtonBg(float x, float y, float w, float h, bool on)
        {
            Theme t = Th;
            int iw = Mathf.RoundToInt(w), ih = Mathf.RoundToInt(h);
            if (Animated)
            {
                Image img = Sprite(x, y, w, h, Gradient("shade", iw, ih, 12, Color.white, new Color(0.72f, 0.72f, 0.72f), Vertical), Color.white);
                _liveButtons.Add(new KeyValuePair<Image, bool>(img, on));
                return img;
            }
            return Sprite(x, y, w, h, on ? Gradient("on", iw, ih, 12, t.OnA, t.OnB, Vertical) : Gradient("off", iw, ih, 12, t.OffA, t.OffB, Vertical), Color.white);
        }

        protected override void Draw()
        {
            _live.Clear();
            _liveButtons.Clear();
            Theme t = Th;
            Color text = Color.white;
            Color dim = new Color(1f, 1f, 1f, 0.55f);
            Color hover = Lighter(t.OnB, 0.45f);

            // Disconnect bar on top.
            bool inRoom = NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom;
            if (_disconnectEntry == null || _disconnectEntry.Value)
            {
                float dx = BodyX + 50f, dw = BodyW - 100f;
                ButtonBg(dx, 0f, dw, TopBar, false);
                TextMeshProUGUI dt = Text(dx, 0f, dw, TopBar, "<i>" + (inRoom ? "Disconnect" : "Not in a room") + "</i>", 20f, inRoom ? text : dim, TextAlignmentOptions.Center);
                if (inRoom) Hit(dx, 0f, dw, TopBar, () => { NetworkSystem.Instance?.ReturnToSinglePlayer(); MarkDirty(); }, null, null, dt, new Color(1f, 0.45f, 0.45f));
            }

            // Body.
            if (_outlineEntry != null && _outlineEntry.Value)
                Box(BodyX - 6f, BodyY - 6f, BodyW + 12f, BodyH + 12f, t.Edge, 30);
            Image body = Sprite(BodyX, BodyY, BodyW, BodyH, Gradient("bg", (int)BodyW, (int)BodyH, 26, t.BgB, t.BgA, true), Color.white);
            if (Animated)
            {
                body.sprite = Gradient("bgshade", (int)BodyW, (int)BodyH, 26, Color.white, new Color(0.6f, 0.6f, 0.6f), true);
                _live.Add(new KeyValuePair<Image, float>(body, 0f));
            }

            List<Item> items = Items();
            int pages = Mathf.Max(1, (items.Count + Rows - 1) / Rows);
            Page = Mathf.Clamp(Page, 0, pages - 1);

            // Title  "Nonsense [1]"  and FPS.
            string title = "<i>" + MenuBrand.Name + " <color=#9a9a9a>[</color>" + (Page + 1) + "<color=#9a9a9a>]</color></i>";
            Text(BodyX + 10f, BodyY + 10f, BodyW - 20f, 46f, title, 30f, text, TextAlignmentOptions.Center);
            _fpsText = null;
            if (_fpsEntry == null || _fpsEntry.Value)
                _fpsText = Text(BodyX + 10f, BodyY + 54f, BodyW - 20f, 20f, FpsLine(), 14f, dim, TextAlignmentOptions.Center);

            // Search and Menu style, under the buttons.
            float bw2 = (BodyW - 44f - 8f) * 0.5f, by2 = BodyY + BodyH - 50f;
            ButtonBg(BodyX + 22f, by2, bw2, 38f, false);
            TextMeshProUGUI st = Text(BodyX + 22f, by2, bw2, 38f, "<i>Search</i>", 17f, text, TextAlignmentOptions.Center);
            Hit(BodyX + 22f, by2, bw2, 38f, OpenSearch, null, null, st, hover);
            ButtonBg(BodyX + 30f + bw2, by2, bw2, 38f, false);
            TextMeshProUGUI sm = Text(BodyX + 30f + bw2, by2, bw2, 38f, "<i>Menu style</i>", 17f, text, TextAlignmentOptions.Center);
            Hit(BodyX + 30f + bw2, by2, bw2, 38f, OpenStyles, null, null, sm, hover);

            // Rows.
            float rx = BodyX + 22f, rw = BodyW - 44f;
            float ry = BodyY + 84f;
            int first = Page * Rows;
            for (int i = 0; i < Rows && first + i < items.Count; i++)
            {
                DrawItem(items[first + i], rx, ry, rw, RowH, text, dim, hover);
                ry += RowH + RowGap;
            }

            // Side page buttons.
            float sy = BodyY + 70f, sh = BodyH - 140f;
            ButtonBg(0f, sy, SideW, sh, false);
            TextMeshProUGUI lt = Text(0f, sy, SideW, sh, "<i><</i>", 30f, text, TextAlignmentOptions.Center);
            Hit(0f, sy, SideW, sh, () => Flip(-1), null, null, lt, hover);
            float rxs = W - SideW;
            ButtonBg(rxs, sy, SideW, sh, false);
            TextMeshProUGUI rt = Text(rxs, sy, SideW, sh, "<i>></i>", 30f, text, TextAlignmentOptions.Center);
            Hit(rxs, sy, SideW, sh, () => Flip(1), null, null, rt, hover);

            Tick();
        }

        private void DrawItem(Item it, float x, float y, float w, float h, Color text, Color dim, Color hover)
        {
            if (it.Line == null)
            {
                ButtonBg(x, y, w, h, false);
                TextMeshProUGUI t = Text(x + 10f, y, w - 20f, h, "<i>" + it.Label + "</i>", 19f, it.Back ? dim : text, TextAlignmentOptions.Center);
                Hit(x, y, w, h, it.Click, null, null, t, hover);
                return;
            }

            PageLine l = it.Line;
            switch (l.Kind)
            {
                case LineKind.Header:
                    Text(x, y + 8f, w, h - 8f, "<i>" + (l.Label ?? "").ToUpperInvariant() + "</i>", 14f, Lighter(Th.OnB, 0.3f), TextAlignmentOptions.Center);
                    return;

                case LineKind.Info:
                {
                    ButtonBg(x, y, w, h, false);
                    string v = l.ValueText;
                    Text(x + 10f, y, w - 20f, h, "<i>" + l.Label + (string.IsNullOrEmpty(v) ? "" : ": " + v) + "</i>", 16f, dim, TextAlignmentOptions.Center);
                    Hit(x, y, w, h, null).Line = l;
                    return;
                }

                case LineKind.On:
                case LineKind.Off:
                {
                    bool on = l.On;
                    Mod mod = ModRegistry.Find(l.Label);
                    bool gear = _modView == null && mod != null && mod.HasSettings;
                    float bw = gear ? w - 56f : w;
                    ButtonBg(x, y, bw, h, on);
                    TextMeshProUGUI t = Text(x + 10f, y, bw - 20f, h, "<i>" + l.Label + "</i>", 19f, text, TextAlignmentOptions.Center);
                    Hit(x, y, bw, h, l.Click, null, null, t, hover).Line = l;
                    if (gear) Gear(x + w - 50f, y, 50f, h, mod, hover);
                    return;
                }

                case LineKind.Action:
                {
                    Mod mod = ModRegistry.Find(l.Label);
                    bool gear = _modView == null && mod != null && mod.HasSettings;
                    float bw = gear ? w - 56f : w;
                    ButtonBg(x, y, bw, h, false);
                    string v = l.ValueText;
                    TextMeshProUGUI t = Text(x + 10f, y, bw - 20f, h, "<i>" + l.Label + (string.IsNullOrEmpty(v) ? "" : "  <color=#b0b0b0>" + v + "</color>") + "</i>", 19f, text, TextAlignmentOptions.Center);
                    Hit(x, y, bw, h, l.Click, null, null, t, hover).Line = l;
                    if (gear) Gear(x + w - 50f, y, 50f, h, mod, hover);
                    return;
                }

                default:
                {
                    // Value: the classic  -  | label: value |  +  pieces.
                    string label = "<i>" + l.Label + ": " + l.ValueText + "</i>";
                    if (!IsStepper(l))
                    {
                        ButtonBg(x, y, w, h, false);
                        TextMeshProUGUI t = Text(x + 10f, y, w - 20f, h, label, 17f, text, TextAlignmentOptions.Center);
                        Hit(x, y, w, h, l.Click, null, null, t, hover).Line = l;
                        return;
                    }
                    float side = Mathf.Round(w * 0.17f), gap = 5f, mid = w - 2f * (side + gap);
                    ButtonBg(x, y, side, h, false);
                    TextMeshProUGUI minus = Text(x, y, side, h, "<i>-</i>", 24f, text, TextAlignmentOptions.Center);
                    Hit(x, y, side, h, l.Dec, null, null, minus, hover).Line = l;

                    ButtonBg(x + side + gap, y, mid, h, false);
                    TextMeshProUGUI centre = Text(x + side + gap + 6f, y, mid - 12f, h, label, 16f, text, TextAlignmentOptions.Center);
                    Hit(x + side + gap, y, mid, h, l.Click, null, null, centre, hover).Line = l;

                    ButtonBg(x + w - side, y, side, h, false);
                    TextMeshProUGUI plus = Text(x + w - side, y, side, h, "<i>+</i>", 24f, text, TextAlignmentOptions.Center);
                    Hit(x + w - side, y, side, h, l.Inc, null, null, plus, hover).Line = l;
                    return;
                }
            }
        }

        private string Where()
        {
            return _modView != null ? _modView.Name : Tab < 0 ? "Main" : Group != null ? TabName(Tab) + " › " + Group : TabName(Tab);
        }

        private string FpsLine()
        {
            return "<i>FPS: " + Mathf.RoundToInt(_fps).ToString(CultureInfo.InvariantCulture) + "  ·  " + Where() + "</i>";
        }

        private void Gear(float x, float y, float w, float h, Mod mod, Color hover)
        {
            ButtonBg(x, y, w, h, false);
            Image icon = Icon(x + (w - 22f) * 0.5f, y + (h - 22f) * 0.5f, 22f, NonsenseIcon.Gear, new Color(1f, 1f, 1f, 0.8f));
            Hit(x, y, w, h, () => OpenModSettingsHere(mod), icon, Color.white, null, hover);
        }

        // ---------------------------------------------------------------
        protected override void Tick()
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            _fps = Mathf.Lerp(_fps <= 0f ? 1f / dt : _fps, 1f / dt, 0.08f);
            if (_fpsText != null && Time.frameCount % 15 == 0)
                _fpsText.text = FpsLine();

            if (!Animated || (_live.Count == 0 && _liveButtons.Count == 0)) return;
            Theme t = Th;
            float time = Time.unscaledTime;
            float pulse = 0.5f + 0.5f * Mathf.Sin(time * 1.6f);
            foreach (KeyValuePair<Image, float> pair in _live)
            {
                if (pair.Key == null) continue;
                pair.Key.color = Rainbow
                    ? Color.HSVToRGB(Mathf.Repeat(time * 0.08f, 1f), 0.75f, 0.32f)
                    : Color.Lerp(t.BgA, t.BgB, pulse) * 1.35f;
            }
            for (int i = 0; i < _liveButtons.Count; i++)
            {
                KeyValuePair<Image, bool> pair = _liveButtons[i];
                if (pair.Key == null) continue;
                Color c;
                if (Rainbow)
                {
                    float hue = Mathf.Repeat(time * 0.08f + i * 0.035f, 1f);
                    c = pair.Value ? Color.HSVToRGB(hue, 0.7f, 1f) : Color.HSVToRGB(hue, 0.6f, 0.22f);
                }
                else
                {
                    c = pair.Value ? Color.Lerp(t.OnA, t.OnB, pulse) : Color.Lerp(t.OffA, t.OffB, pulse) * 1.2f;
                }
                c.a = 1f;
                pair.Key.color = c;
            }
        }
    }
}
