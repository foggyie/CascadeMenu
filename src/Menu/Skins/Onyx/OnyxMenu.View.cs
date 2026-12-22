using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    internal sealed partial class OnyxMenu
    {
        // -----------------------------------------------------------------
        // Palette
        // -----------------------------------------------------------------
        private struct Pal
        {
            public Color Bg, Side, Card, Edge, Text, Sub, Faint, Field, FieldEdge, Hover, Knob, Off;
        }

        private static Color C(byte r, byte g, byte b, byte a = 255) { return new Color32(r, g, b, a); }

        private static readonly Pal Dark = new Pal
        {
            Bg = C(17, 18, 22), Side = C(22, 23, 28), Card = C(20, 21, 26), Edge = C(46, 48, 57), Text = C(226, 228, 234),
            Sub = C(138, 142, 154), Faint = C(92, 96, 108), Field = C(28, 29, 35), FieldEdge = C(50, 52, 61), Hover = C(36, 38, 46),
            Knob = C(240, 241, 245), Off = C(54, 56, 66)
        };

        private static readonly Pal Light = new Pal
        {
            Bg = C(255, 255, 255), Side = C(248, 248, 250), Card = C(255, 255, 255), Edge = C(226, 228, 233), Text = C(28, 30, 36),
            Sub = C(118, 122, 134), Faint = C(160, 164, 174), Field = C(255, 255, 255), FieldEdge = C(220, 222, 228), Hover = C(240, 242, 246),
            Knob = C(255, 255, 255), Off = C(206, 209, 216)
        };

        private Pal P { get { return _theme != null && _theme.Value == 1 ? Light : Dark; } }

        internal static readonly string[] AccentNames = { "Blue", "Violet", "Cyan", "Green", "Orange", "Pink", "Red" };
        private static readonly string[] AccentHex = { "4F7CFF", "8B5CF6", "22B8CF", "22C55E", "F59E0B", "EC4899", "EF4444" };

        private Color Accent
        {
            get
            {
                Color c;
                string hex = _accent != null ? _accent.Value : "4F7CFF";
                if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString("#" + hex.TrimStart('#'), out c)) return c;
                return C(79, 124, 255);
            }
        }

        private string AccentHexNow { get { return ColorUtility.ToHtmlStringRGB(Accent); } }

        // -----------------------------------------------------------------
        // Model
        // -----------------------------------------------------------------
        private enum View { Tab, Search, Inventory, Configs, Menu, Mod }

        private sealed class Hit
        {
            public float X, Y, Bw, Bh;
            public bool Scroll, InPop;
            public Action Click;
            public Action<float, float> Drag;    // sliders, colour square: where in the box (0..1)
            public Action<float> Turn;           // spinning a preview: how far the pointer moved
            public Image Img;
            public Color Base, Over;
        }

        private sealed class Card
        {
            public string Title, Note;
            public List<PageLine> Lines;
            public Func<float, float> Measure;              // custom cards: body height for a width
            public Action<float, float, float> Draw;        // custom cards: draw the body at x, y, width
        }

        private readonly List<Hit> _hits = new List<Hit>();
        private Func<Hit, Rect> _rectOfHit;
        private Func<Hit, Rect> RectOfHit { get { return _rectOfHit ?? (_rectOfHit = RectOf); } }
        private static readonly Rect Far = new Rect(-5000f, -5000f, 1f, 1f);

        private View _view = View.Tab;
        private int _tab;
        private Mod _mod;
        private View _modBack = View.Tab;
        private float _scroll, _contentH;
        private string _signature;
        private float _nextCheck, _lastBuild = -100f;

        private List<NonsensePage> _pages;
        private float _pagesAt = -100f;
        private readonly Dictionary<string, List<Card>> _cardCache = new Dictionary<string, List<Card>>();

        private Rect RectOf(Hit h)
        {
            if (h == null) return Far;
            if (_pop != Pop.None && !h.InPop) return Far;
            if (!h.Scroll) return new Rect(h.X, h.Y, h.Bw, h.Bh);
            float y0 = h.Y + VY - _scroll, y1 = y0 + h.Bh;
            float top = Mathf.Max(y0, VY), bottom = Mathf.Min(y1, VY + VH);
            if (bottom - top < 4f) return Far;
            return new Rect(h.X + VX, top, h.Bw, bottom - top);
        }

        private void ScrollBy(float delta) { if (_pop == Pop.None) SetScroll(_scroll + delta * (_screen ? 120f : 1f)); }

        private void SetScroll(float value)
        {
            float max = Mathf.Max(0f, _contentH - VH);
            _scroll = Mathf.Clamp(value, 0f, max);
            if (_scrollRoot != null) _scrollRoot.anchoredPosition = new Vector2(0f, _scroll);
            _sticky.Has = false;
        }

        private void Go(View view, int tab = -1)
        {
            if (view == View.Inventory) EnterInventory(); else LeaveInventory();
            _view = view;
            if (tab >= 0) _tab = tab;
            _scroll = 0f;
            ClosePop();
            _dirty = true;
        }

        private void Back()
        {
            if (_edit != null) { FinishKeys(false); return; }
            if (_pop != Pop.None) { ClosePop(); return; }
            if (_view == View.Mod) { Go(_modBack); return; }
            if (_view == View.Search) { Go(View.Tab); return; }
            if (_screen) SetOpen(false);
        }

        private List<NonsensePage> Pages()
        {
            if (_pages == null || Time.unscaledTime - _pagesAt > 5f)
            {
                try
                {
                    _pages = _menu.BuildPagesForImGui();
                    if (!_config.SimpleTabs.Value) SimpleTabs.Apply(_pages);
                }
                catch (Exception e) { Plugin.Log?.LogWarning("Onyx pages: " + e.Message); }
                _pagesAt = Time.unscaledTime;
                _cardCache.Clear();
            }
            return _pages;
        }

        // -----------------------------------------------------------------
        // Refresh
        // -----------------------------------------------------------------
        private static readonly float[] RefreshEvery = { 0.15f, 0.25f, 0.4f, 0.7f };

        private void TickLive()
        {
            FlushColor();
        }

        private void Refresh()
        {
            if (!_dirty && Time.unscaledTime < _nextCheck) return;
            if (Time.unscaledTime - _lastBuild < (_dragHit != null ? 0.06f : 0.05f)) return;
            _nextCheck = Time.unscaledTime + RefreshEvery[Quality];

            List<Card> cards = CardsNow();
            var sb = new StringBuilder(512);
            sb.Append((int)_view).Append('|').Append(_tab).Append('|').Append(_mod != null ? _mod.Name : "").Append('|')
              .Append(_theme != null ? _theme.Value : 0).Append(AccentHexNow).Append(Quality).Append('|')
              .Append(ModRegistry.EnabledCount).Append('|').Append(_query).Append('|').Append(PopSignature()).Append('|')
              .Append(_config != null ? _config.CurrentProfile.Value : "").Append('|').Append(_groupFilter).Append('|')
              .Append(_config != null ? _config.FavoriteMods.Value : "").Append('|').Append(InventorySignature());
            foreach (Card c in cards)
            {
                sb.Append('#').Append(c.Title);
                if (c.Lines == null) continue;
                foreach (PageLine l in c.Lines)
                {
                    sb.Append('|').Append(l.Label).Append(l.ValueText).Append(l.On ? '1' : '0');
                    if (l.ColorGet != null) { try { sb.Append(ColorUtility.ToHtmlStringRGB(l.ColorGet())); } catch { } }
                }
            }
            string sig = sb.ToString();
            if (!_dirty && sig == _signature) return;
            _signature = sig;
            _dirty = false;
            _lastBuild = Time.unscaledTime;
            Build(cards);
        }

        private List<Card> CardsNow()
        {
            switch (_view)
            {
                case View.Search: return SearchCards();
                case View.Inventory: return InventoryCards();
                case View.Configs: return ConfigCards();
                case View.Menu: return MenuCards();
                case View.Mod: return ModCards();
                default: return TabCards(_tab);
            }
        }

        private List<Card> TabCards(int tab)
        {
            List<NonsensePage> pages = Pages();
            NonsensePage page = PageLines.TabPage(pages, tab);
            string key = "tab" + tab + "|" + (page != null ? page.GetHashCode() : 0);
            if (_cardCache.TryGetValue(key, out List<Card> cached)) return cached;
            var cards = new List<Card>();
            if (page == null)
            {
                cards.Add(new Card { Title = "Nothing here", Lines = new List<PageLine> { new PageLine { Label = "This tab is empty", Kind = LineKind.Info } } });
            }
            else
            {
                List<string> groups = PageLines.Groups(page);
                if (groups.Count == 0) cards.AddRange(SplitByHeaders(page.Title, Lines(page, null)));
                foreach (string g in groups)
                {
                    List<PageLine> lines = Lines(page, g);
                    if (lines.Count > 0 && lines[0].Kind == LineKind.Header && lines.Count > 1 && CountHeaders(lines) == 1) lines.RemoveAt(0);
                    cards.Add(new Card { Title = PageLines.Clean(g), Lines = lines });
                }
            }
            _cardCache[key] = cards;
            return cards;
        }

        private static int CountHeaders(List<PageLine> lines)
        {
            int n = 0;
            foreach (PageLine l in lines) if (l.Kind == LineKind.Header) n++;
            return n;
        }

        private List<PageLine> Lines(NonsensePage page, string group)
        {
            var lines = new List<PageLine>();
            try { PageLines.BuildEditable(page, group, lines); }
            catch (Exception e) { Plugin.Log?.LogWarning("Onyx lines: " + e.Message); }
            foreach (PageLine l in lines)
            {
                if (l == null || l.TextSet == null) continue;
                PageLine text = l;
                text.Click = () => OpenText(text);
            }
            return lines;
        }

        /// <summary>One list → a card per header (so a long page still reads as cards).</summary>
        private static List<Card> SplitByHeaders(string title, List<PageLine> lines)
        {
            var cards = new List<Card>();
            Card current = null;
            foreach (PageLine l in lines)
            {
                if (l.Kind == LineKind.Header)
                {
                    current = new Card { Title = l.Label, Lines = new List<PageLine>() };
                    cards.Add(current);
                    continue;
                }
                if (current == null) { current = new Card { Title = PageLines.Clean(title), Lines = new List<PageLine>() }; cards.Add(current); }
                current.Lines.Add(l);
            }
            cards.RemoveAll(c => c.Lines != null && c.Lines.Count == 0);
            return cards;
        }

        // -----------------------------------------------------------------
        // Building
        // -----------------------------------------------------------------
        private void Build(List<Card> cards)
        {
            Clear(_root); Clear(_scrollRoot); Clear(_popRoot);
            _hits.Clear();
            _hover = null;
            _sticky.Has = false;
            Pal p = P;

            // Window, sidebar and top bar.
            NonsenseUI.Image(NonsenseUI.TopLeft("Edge", _root, -1f, -1f, W + 2f, H + 2f), NonsenseSprites.Rounded(19), p.Edge);
            NonsenseUI.Image(NonsenseUI.TopLeft("Bg", _root, 0f, 0f, W, H), NonsenseSprites.Rounded(18), p.Bg);
            NonsenseUI.Image(NonsenseUI.TopLeft("Side", _root, 0f, 0f, SideW, H), NonsenseSprites.Rounded(18), p.Side);
            NonsenseUI.Image(NonsenseUI.TopLeft("SideFix", _root, SideW - 20f, 0f, 20f, H), NonsenseSprites.White(), p.Side, Image.Type.Simple);
            NonsenseUI.Image(NonsenseUI.TopLeft("SideLine", _root, SideW, 0f, 1f, H), NonsenseSprites.White(), p.Edge, Image.Type.Simple);
            NonsenseUI.Image(NonsenseUI.TopLeft("TopLine", _root, SideW, TopH, W - SideW, 1f), NonsenseSprites.White(), p.Edge, Image.Type.Simple);

            BuildSidebar(p);
            BuildTopBar(p);
            BuildHeading(p);
            BuildCards(p, cards);
            BuildPop(p);
        }

        private static void Clear(RectTransform t)
        {
            if (t == null) return;
            for (int i = t.childCount - 1; i >= 0; i--) Destroy(t.GetChild(i).gameObject);
        }

        private struct SideItem
        {
            public string Label, Icon;
            public Action Go;
            public bool Selected;
            public int Count;
        }

        private void BuildSidebar(Pal p)
        {
            // Logo and name.
            Color acc = Accent;
            NonsenseUI.Image(NonsenseUI.TopLeft("Logo", _root, 18f, 18f, 34f, 34f), NonsenseSprites.Rounded(10), acc);
            string brand = string.IsNullOrEmpty(MenuBrand.Name) ? "Nonsense" : MenuBrand.Name;
            Lbl(_root, "LogoL", brand.Substring(0, 1).ToUpperInvariant(), 20f, Color.white, 18f, 18f, 34f, 34f, TextAlignmentOptions.Center, true);
            Lbl(_root, "Brand", brand, 17f, p.Text, 62f, 16f, SideW - 70f, 22f, TextAlignmentOptions.MidlineLeft, true);
            Lbl(_root, "BrandSub", "Gorilla Tag", 12f, p.Sub, 62f, 37f, SideW - 70f, 16f, TextAlignmentOptions.MidlineLeft);

            int[] counts = EnabledPerTab();
            var sections = new List<KeyValuePair<string, List<SideItem>>>
            {
                new KeyValuePair<string, List<SideItem>>("MAIN", new List<SideItem>()),
                new KeyValuePair<string, List<SideItem>>("CORE", new List<SideItem>()),
                new KeyValuePair<string, List<SideItem>>("MENU", new List<SideItem>())
            };
            for (int i = 0; i < SimpleTabs.Tabs.Length; i++)
            {
                string name = SimpleTabs.Tabs[i].Name;
                int idx = i;
                string lower = name.ToLowerInvariant();
                int section = lower == "movement" || lower == "player" || lower == "guns" ? 0 :
                              lower == "enabled" || lower == "settings" ? 2 : 1;
                sections[section].Value.Add(new SideItem
                {
                    Label = name, Icon = FlowIcons.ForTab(name), Go = () => Go(View.Tab, idx),
                    Selected = _view == View.Tab && _tab == i, Count = i < counts.Length ? counts[i] : 0
                });
            }
            sections[2].Value.Insert(0, new SideItem { Label = "Inventory", Icon = "hand", Go = () => Go(View.Inventory), Selected = _view == View.Inventory });
            sections[2].Value.Insert(1, new SideItem { Label = "Configs", Icon = "monitor", Go = () => Go(View.Configs), Selected = _view == View.Configs });

            float y = 72f;
            const float rowH = 31f;
            foreach (var section in sections)
            {
                if (section.Value.Count == 0) continue;
                Lbl(_root, "Sec" + section.Key, section.Key, 11f, p.Faint, 20f, y, 120f, 20f, TextAlignmentOptions.MidlineLeft, true);
                y += 21f;
                foreach (SideItem item in section.Value)
                {
                    float x = 10f, w = SideW - 20f;
                    Color bg = item.Selected ? p.Hover : new Color(p.Hover.r, p.Hover.g, p.Hover.b, 0f);
                    Image img = NonsenseUI.Image(NonsenseUI.TopLeft("SI" + item.Label, _root, x, y, w, rowH - 3f), NonsenseSprites.Rounded(8), bg);
                    Color ic = item.Selected ? acc : p.Sub;
                    Icon(_root, "SII" + item.Label, FlowIcons.Get(item.Icon), x + 10f, y + 6f, 16f, ic);
                    Lbl(_root, "SIL" + item.Label, item.Label, 14f, item.Selected ? p.Text : p.Sub, x + 34f, y, w - 70f, rowH - 3f, TextAlignmentOptions.MidlineLeft);
                    if (item.Count > 0)
                        Lbl(_root, "SIC" + item.Label, item.Count.ToString(CultureInfo.InvariantCulture), 11f, acc, x + w - 36f, y, 28f, rowH - 3f, TextAlignmentOptions.MidlineRight, true);
                    Action go = item.Go;
                    AddHit(x, y, w, rowH - 3f, go, img, bg, p.Hover);
                    y += rowH;
                }
                y += 8f;
            }

            // Profile card at the bottom: you, and the way into the menu's own settings.
            float py = H - 62f;
            NonsenseUI.Image(NonsenseUI.TopLeft("ProfLine", _root, 0f, py - 8f, SideW, 1f), NonsenseSprites.White(), p.Edge, Image.Type.Simple);
            Image pimg = NonsenseUI.Image(NonsenseUI.TopLeft("Prof", _root, 10f, py, SideW - 20f, 50f), NonsenseSprites.Rounded(10),
                _view == View.Menu ? p.Hover : new Color(p.Hover.r, p.Hover.g, p.Hover.b, 0f));
            Color me = MyColor();
            NonsenseUI.Image(NonsenseUI.TopLeft("Ava", _root, 18f, py + 7f, 36f, 36f), NonsenseSprites.Circle(), new Color(me.r, me.g, me.b, 0.22f), Image.Type.Simple);
            Icon(_root, "AvaI", OnyxArt.Avatar(), 18f, py + 7f, 36f, me);
            Lbl(_root, "Name", MyName(), 14f, p.Text, 62f, py + 6f, SideW - 100f, 20f, TextAlignmentOptions.MidlineLeft, true);
            Lbl(_root, "Ver", "v" + PluginInfo.VERSION + "  \u00B7  Menu settings", 11f, p.Sub, 62f, py + 25f, SideW - 100f, 18f, TextAlignmentOptions.MidlineLeft);
            Icon(_root, "ProfC", OnyxArt.ChevronRight(), SideW - 38f, py + 15f, 20f, p.Sub);
            AddHit(10f, py, SideW - 20f, 50f, () => Go(View.Menu), pimg, pimg.color, p.Hover);
        }

        private void BuildTopBar(Pal p)
        {
            float x = SideW + 14f, y = 13f, h = 36f;
            // Save: saves the current config (asks for a name the first time).
            Image s = Field(_root, "Save", x, y, h, h, p);
            Icon(_root, "SaveI", OnyxArt.Save(), x + 9f, y + 9f, 18f, p.Sub);
            AddHit(x, y, h, h, SaveCurrent, s, p.Field, p.Hover);
            x += h + 8f;

            string current = _config != null && !string.IsNullOrEmpty(_config.CurrentProfile.Value) ? _config.CurrentProfile.Value : "No Current Config";
            float cw = 200f;
            Image cfg = Field(_root, "Cfg", x, y, cw, h, p);
            Lbl(_root, "CfgT", current, 13f, p.Text, x + 12f, y, cw - 40f, h, TextAlignmentOptions.MidlineLeft);
            Icon(_root, "CfgC", OnyxArt.ChevronDown(), x + cw - 28f, y + 10f, 16f, p.Sub);
            float cfgX = x;
            AddHit(x, y, cw, h, () => OpenConfigChoice(new Rect(cfgX, y, cw, h)), cfg, p.Field, p.Hover);
            x += cw + 8f;

            float gw = 130f;
            Image grp = Field(_root, "Grp", x, y, gw, h, p);
            Lbl(_root, "GrpT", string.IsNullOrEmpty(_groupFilter) ? "Global" : _groupFilter, 13f, p.Text, x + 12f, y, gw - 40f, h, TextAlignmentOptions.MidlineLeft);
            Icon(_root, "GrpC", OnyxArt.ChevronDown(), x + gw - 28f, y + 10f, 16f, p.Sub);
            float grpX = x;
            AddHit(x, y, gw, h, () => OpenGroupChoice(new Rect(grpX, y, gw, h)), grp, p.Field, p.Hover);

            // Search: a field while searching, else the magnifier.
            if (_view == View.Search)
            {
                float sw = 300f, sx = W - 14f - sw;
                Image f = Field(_root, "SearchF", sx, y, sw, h, p);
                Icon(_root, "SearchI", FlowIcons.Get("search"), sx + 10f, y + 10f, 16f, p.Sub);
                string q = string.IsNullOrEmpty(_query) ? "<color=#" + ColorUtility.ToHtmlStringRGB(p.Faint) + ">Search mods and settings</color>" : Esc(_query);
                Lbl(_root, "SearchT", q, 13f, p.Text, sx + 34f, y, sw - 70f, h, TextAlignmentOptions.MidlineLeft);
                AddHit(sx, y, sw - 36f, h, OpenSearchKeys, f, p.Field, p.Hover);
                Image close = NonsenseUI.Image(NonsenseUI.TopLeft("SearchX", _root, sx + sw - 34f, y + 4f, 28f, 28f), NonsenseSprites.Rounded(8), new Color(0f, 0f, 0f, 0f));
                Icon(_root, "SearchXI", FlowIcons.Get("close"), sx + sw - 28f, y + 10f, 16f, p.Sub);
                AddHit(sx + sw - 34f, y + 4f, 28f, 28f, () => { _query = string.Empty; Go(View.Tab); }, close, new Color(0f, 0f, 0f, 0f), p.Hover);
            }
            else
            {
                float sx = W - 14f - h;
                Image b = NonsenseUI.Image(NonsenseUI.TopLeft("Search", _root, sx, y, h, h), NonsenseSprites.Rounded(9), new Color(p.Hover.r, p.Hover.g, p.Hover.b, 0f));
                Icon(_root, "SearchI", FlowIcons.Get("search"), sx + 9f, y + 9f, 18f, p.Sub);
                AddHit(sx, y, h, h, StartSearch, b, b.color, p.Hover);
            }
        }

        private void BuildHeading(Pal p)
        {
            float y = TopH + 8f;
            string title;
            switch (_view)
            {
                case View.Search: title = string.IsNullOrEmpty(_query) ? "SEARCH" : "RESULTS FOR \"" + _query.ToUpperInvariant() + "\""; break;
                case View.Inventory: title = "INVENTORY  \u00B7  ONLY YOU SEE WHAT YOU WEAR HERE"; break;
                case View.Configs: title = "CONFIGS"; break;
                case View.Menu: title = "MENU SETTINGS"; break;
                case View.Mod: title = (_mod != null ? _mod.Name : "SETTINGS").ToUpperInvariant(); break;
                default:
                    title = _tab >= 0 && _tab < SimpleTabs.Tabs.Length ? SimpleTabs.Tabs[_tab].Name.ToUpperInvariant() + "  \u00B7  " + SimpleTabs.Tabs[_tab].Subtitle.ToUpperInvariant() : "";
                    break;
            }
            float x = VX + 2f;
            if (_view == View.Mod)
            {
                Image b = NonsenseUI.Image(NonsenseUI.TopLeft("Back", _root, x - 4f, y - 2f, 70f, 24f), NonsenseSprites.Rounded(7), new Color(0f, 0f, 0f, 0f));
                Icon(_root, "BackI", OnyxArt.ChevronLeft(), x, y + 3f, 14f, Accent);
                Lbl(_root, "BackT", "Back", 12f, Accent, x + 16f, y - 2f, 50f, 24f, TextAlignmentOptions.MidlineLeft, true);
                AddHit(x - 4f, y - 2f, 70f, 24f, () => Go(_modBack), b, b.color, p.Hover);
                x += 76f;
            }
            Lbl(_root, "Heading", title, 11f, p.Faint, x, y, VW - (x - VX), 20f, TextAlignmentOptions.MidlineLeft, true);
        }

        // ---- cards ------------------------------------------------------------
        private const float CardGap = 14f, CardHead = 40f, CardPad = 12f;

        private void BuildCards(Pal p, List<Card> cards)
        {
            float colW = (VW - CardGap) * 0.5f;
            float[] colY = { 0f, 0f };
            bool single = cards.Count == 1 && cards[0].Draw == null;
            for (int i = 0; i < cards.Count; i++)
            {
                Card card = cards[i];
                float w = single ? VW : colW;
                int col = single ? 0 : (colY[0] <= colY[1] ? 0 : 1);
                float x = single ? 0f : col * (colW + CardGap);
                float y = colY[col];
                float bodyH = card.Draw != null ? card.Measure(w - 2f * CardPad) : LinesHeight(card.Lines, w - 2f * CardPad);
                float h = CardHead + bodyH + CardPad;
                DrawCard(p, card, i, x, y, w, h, bodyH);
                colY[col] = y + h + CardGap;
                if (single) colY[1] = colY[0];
            }
            _contentH = Mathf.Max(colY[0], colY[1]);
            _scrollRoot.sizeDelta = new Vector2(VW, Mathf.Max(VH, _contentH));
            SetScroll(_scroll);
            if (cards.Count == 0) Lbl(_scrollRoot, "Empty", "Nothing here yet.", 15f, p.Sub, 0f, 20f, VW, 30f, TextAlignmentOptions.Center);
        }

        private void DrawCard(Pal p, Card card, int i, float x, float y, float w, float h, float bodyH)
        {
            string n = "C" + i;
            if (Quality <= 1)
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Sh", _scrollRoot, x + 1f, y + 3f, w, h), NonsenseSprites.Rounded(14),
                    new Color(0f, 0f, 0f, _theme != null && _theme.Value == 1 ? 0.05f : 0.25f));
            NonsenseUI.Image(NonsenseUI.TopLeft(n + "E", _scrollRoot, x, y, w, h), NonsenseSprites.Rounded(14), p.Edge);
            NonsenseUI.Image(NonsenseUI.TopLeft(n + "F", _scrollRoot, x + 1f, y + 1f, w - 2f, h - 2f), NonsenseSprites.Rounded(13), p.Card);
            Lbl(_scrollRoot, n + "T", card.Title ?? string.Empty, 14f, p.Text, x + CardPad + 2f, y + 10f, w - 2f * CardPad - 100f, 22f, TextAlignmentOptions.MidlineLeft, true);
            if (!string.IsNullOrEmpty(card.Note))
                Lbl(_scrollRoot, n + "N", card.Note, 11f, p.Sub, x + w - CardPad - 160f, y + 10f, 158f, 22f, TextAlignmentOptions.MidlineRight);
            NonsenseUI.Image(NonsenseUI.TopLeft(n + "L", _scrollRoot, x + CardPad, y + CardHead - 4f, w - 2f * CardPad, 1f), NonsenseSprites.White(), p.Edge, Image.Type.Simple);
            float bx = x + CardPad, by = y + CardHead, bw = w - 2f * CardPad;
            if (card.Draw != null) { card.Draw(bx, by, bw); return; }
            float ly = by;
            for (int r = 0; r < card.Lines.Count; r++)
            {
                PageLine line = card.Lines[r];
                float lh = LineHeight(line, bw);
                if (lh <= 0f) continue;
                DrawLine(p, line, n + "R" + r, bx, ly, bw, lh);
                ly += lh;
            }
        }

        private static float LinesHeight(List<PageLine> lines, float w)
        {
            float h = 0f;
            if (lines != null) foreach (PageLine l in lines) h += LineHeight(l, w);
            return Mathf.Max(h, 30f);
        }

        private static float LineHeight(PageLine l, float w)
        {
            if (l == null) return 0f;
            if (l.Kind == LineKind.Header) return 30f;
            if (l.Kind == LineKind.Image) return Mathf.Min(w * 0.66f, 260f) + 8f;
            if (l.SliderSet != null && !(l.Options != null)) return 54f;
            return 40f;
        }

        private static bool IsSwitch(PageLine l) { return l.Kind == LineKind.On || l.Kind == LineKind.Off; }

        /// <summary>One row inside a card, drawn by what kind of setting it is.</summary>
        private void DrawLine(Pal p, PageLine l, string n, float x, float y, float w, float h)
        {
            Color acc = Accent;
            Transform t = _scrollRoot;
            string label = l.Label ?? string.Empty;

            if (l.Kind == LineKind.Header)
            {
                Lbl(t, n + "H", label.ToUpperInvariant(), 10.5f, p.Faint, x, y + 8f, w, 20f, TextAlignmentOptions.BottomLeft, true);
                return;
            }
            if (l.Kind == LineKind.Image)
            {
                float ih = h - 8f, iw = Mathf.Min(w, ih / 0.66f);
                float ix = x + (w - iw) * 0.5f;
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "IB", t, ix, y + 2f, iw, ih), NonsenseSprites.Rounded(10), p.Field);
                RectTransform r = NonsenseUI.TopLeft(n + "I", t, ix + 2f, y + 4f, iw - 4f, ih - 4f);
                RawImage raw = r.gameObject.AddComponent<RawImage>();
                raw.raycastTarget = false;
                try { raw.texture = l.Image != null ? l.Image() : null; } catch { }
                Action<float> drag = l.Drag;
                _hits.Add(new Hit { X = ix, Y = y + 2f, Bw = iw, Bh = ih, Scroll = true, Turn = drag != null ? (Action<float>)(dx => drag(dx)) : null });
                return;
            }

            // Row hover background (the whole row is the button for switches).
            bool rowClick = IsSwitch(l) || (l.Kind == LineKind.Action && l.Click != null && l.Options == null);
            Image rowImg = NonsenseUI.Image(NonsenseUI.TopLeft(n + "B", t, x - 6f, y + 2f, w + 12f, h - 4f), NonsenseSprites.Rounded(8), new Color(p.Hover.r, p.Hover.g, p.Hover.b, 0f));

            bool slider = l.SliderSet != null && l.Options == null;
            float labelW = slider ? w * 0.65f : w * 0.55f;
            float ly = slider ? y + 4f : y;
            float lh = slider ? 24f : h;
            Color lc = l.Kind == LineKind.Info ? p.Sub : p.Text;
            Lbl(t, n + "T", Esc(label), 13.5f, lc, x, ly, labelW, lh, TextAlignmentOptions.MidlineLeft);

            if (IsSwitch(l))
            {
                bool on = l.On;
                Mod mod = ModRegistry.Find(label);
                float sx = x + w - 40f, sy = y + (h - 22f) * 0.5f;
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Sw", t, sx, sy, 40f, 22f), NonsenseSprites.Rounded(11), on ? acc : p.Off);
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Kn", t, on ? sx + 20f : sx + 2f, sy + 2f, 18f, 18f), NonsenseSprites.Circle(), p.Knob, Image.Type.Simple);
                Action click = l.Click;
                string usage = mod != null ? mod.Name : null;
                AddScrollHit(x - 6f, y + 2f, w + 12f, h - 4f, () => { click?.Invoke(); if (usage != null) CountUse(usage); }, rowImg, rowImg.color, p.Hover);
                // Three dots: this mod's own settings.
                if (mod != null && mod.HasSettings)
                {
                    float dx = sx - 36f;
                    Image dots = NonsenseUI.Image(NonsenseUI.TopLeft(n + "Dt", t, dx, y + (h - 28f) * 0.5f, 28f, 28f), NonsenseSprites.Rounded(8), new Color(0f, 0f, 0f, 0f));
                    Icon(t, n + "DtI", FlowIcons.Get("dots"), dx + 6f, y + (h - 16f) * 0.5f, 16f, p.Sub);
                    Mod m = mod;
                    AddScrollHit(dx, y + (h - 28f) * 0.5f, 28f, 28f, () => OpenMod(m), dots, dots.color, p.Hover);
                }
                // Star: pin to favourites (shown in Enabled / the wrist menu).
                if (mod != null)
                {
                    bool pinned = Favorites.Contains(mod.Name);
                    if (pinned) Icon(t, n + "St", FlowIcons.Get("star"), x + Mathf.Min(labelW, Measure(label, 13.5f)) + 6f, y + (h - 12f) * 0.5f, 12f, acc);
                }
                return;
            }

            if (slider)
            {
                float v = 0f;
                try { v = l.SliderGet != null ? l.SliderGet() : l.Min; } catch { }
                float frac = l.Max > l.Min ? Mathf.Clamp01((v - l.Min) / (l.Max - l.Min)) : 0f;
                Lbl(t, n + "V", Esc(l.ValueText), 12.5f, p.Sub, x + w * 0.6f, ly, w * 0.4f, lh, TextAlignmentOptions.MidlineRight);
                float ty = y + 36f;
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Tk", t, x, ty, w, 5f), NonsenseSprites.Rounded(3), p.Off);
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Fl", t, x, ty, Mathf.Max(5f, w * frac), 5f), NonsenseSprites.Rounded(3), acc);
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Kn", t, x + w * frac - 8f, ty - 6f, 16f, 16f), NonsenseSprites.Circle(), p.Knob, Image.Type.Simple);
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "KnR", t, x + w * frac - 8f, ty - 6f, 16f, 16f), NonsenseSprites.CircleRing(2f), acc, Image.Type.Simple);
                PageLine line = l;
                float min = l.Min, max = l.Max;
                bool whole = l.Whole;
                _hits.Add(new Hit
                {
                    X = x - 6f, Y = y + 22f, Bw = w + 12f, Bh = h - 22f, Scroll = true,
                    Drag = (fx, fy) =>
                    {
                        float val = min + Mathf.Clamp01((fx * (w + 12f) - 6f) / w) * (max - min);
                        val = whole ? Mathf.Round(val) : Mathf.Round(val / Mathf.Max(1e-5f, (max - min) / 200f)) * ((max - min) / 200f);
                        try { line.SliderSet(Mathf.Clamp(val, min, max)); } catch { }
                    }
                });
                return;
            }

            float ctrlW = Mathf.Min(170f, w * 0.42f);
            float cx = x + w - ctrlW, cy = y + (h - 28f) * 0.5f;
            if (l.Options != null && l.Choose != null)
            {
                Image box = Field(t, n + "Dd", cx, cy, ctrlW, 28f, p);
                Lbl(t, n + "DdT", Esc(l.ValueText), 12.5f, p.Text, cx + 10f, cy, ctrlW - 34f, 28f, TextAlignmentOptions.MidlineLeft);
                Icon(t, n + "DdC", OnyxArt.ChevronDown(), cx + ctrlW - 22f, cy + 7f, 14f, p.Sub);
                PageLine line = l;
                float bx0 = cx, by0 = cy;
                AddScrollHit(cx, cy, ctrlW, 28f, () => OpenChoice(line, ScrollToPanel(new Rect(bx0, by0, ctrlW, 28f))), box, p.Field, p.Hover);
                return;
            }
            if (l.ColorGet != null && l.ColorSet != null)
            {
                Color c = Color.white;
                try { c = l.ColorGet(); } catch { }
                float sw = 46f;
                Image sw0 = Field(t, n + "CoB", x + w - sw, cy, sw, 28f, p);
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Co", t, x + w - sw + 4f, cy + 4f, sw - 8f, 20f), NonsenseSprites.Rounded(5), c);
                Lbl(t, n + "CoH", "#" + ColorUtility.ToHtmlStringRGB(c), 11.5f, p.Sub, x + w - sw - 90f, cy, 84f, 28f, TextAlignmentOptions.MidlineRight);
                PageLine line = l;
                AddScrollHit(x + w - sw - 90f, cy, sw + 90f, 28f, () => OpenColor(line.Label, line.ColorGet, line.ColorSet), sw0, p.Field, p.Hover);
                return;
            }
            if (l.TextSet != null)
            {
                Image box = Field(t, n + "Tx", cx, cy, ctrlW, 28f, p);
                string val = l.ValueText;
                Lbl(t, n + "TxT", string.IsNullOrEmpty(val) ? "<color=#" + ColorUtility.ToHtmlStringRGB(p.Faint) + ">Type...</color>" : Esc(val), 12.5f, p.Text, cx + 10f, cy, ctrlW - 20f, 28f, TextAlignmentOptions.MidlineLeft);
                AddScrollHit(cx, cy, ctrlW, 28f, l.Click, box, p.Field, p.Hover);
                return;
            }
            if (l.Dec != null || l.Inc != null)
            {
                // Steppers without a range (swatches...): < value >.
                float bw = 28f;
                Image dec = Field(t, n + "Dc", cx, cy, bw, 28f, p);
                Icon(t, n + "DcI", OnyxArt.ChevronLeft(), cx + 7f, cy + 7f, 14f, p.Sub);
                Image inc = Field(t, n + "Ic", x + w - bw, cy, bw, 28f, p);
                Icon(t, n + "IcI", OnyxArt.ChevronRight(), x + w - bw + 7f, cy + 7f, 14f, p.Sub);
                Lbl(t, n + "V", Esc(l.ValueText), 12.5f, p.Text, cx + bw, cy, ctrlW - 2f * bw, 28f, TextAlignmentOptions.Center);
                if (l.Dec != null) AddScrollHit(cx, cy, bw, 28f, l.Dec, dec, p.Field, p.Hover);
                if (l.Inc != null) AddScrollHit(x + w - bw, cy, bw, 28f, l.Inc, inc, p.Field, p.Hover);
                return;
            }
            if (l.Kind == LineKind.Action && l.Click != null)
            {
                string val = l.ValueText;
                if (string.IsNullOrEmpty(val)) val = "Run";
                float bw = Mathf.Clamp(Measure(val, 12f) + 26f, 60f, ctrlW);
                NonsenseUI.Image(NonsenseUI.TopLeft(n + "Ab", t, x + w - bw, cy, bw, 28f), NonsenseSprites.Rounded(8), new Color(acc.r, acc.g, acc.b, 0.16f));
                Lbl(t, n + "AbT", Esc(Cap(val)), 12f, acc, x + w - bw, cy, bw, 28f, TextAlignmentOptions.Center, true);
                AddScrollHit(x - 6f, y + 2f, w + 12f, h - 4f, l.Click, rowImg, rowImg.color, p.Hover);
                return;
            }
            // Read only.
            Lbl(t, n + "V", Esc(l.ValueText), 12.5f, p.Sub, x + w * 0.45f, y, w * 0.55f, h, TextAlignmentOptions.MidlineRight);
        }

        private static string Cap(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (s.ToUpperInvariant() != s) return s;
            return s.Substring(0, 1) + s.Substring(1).ToLowerInvariant();
        }

        private Rect ScrollToPanel(Rect r) { return new Rect(r.x + VX, r.y + VY - _scroll, r.width, r.height); }

        // ---- small helpers -----------------------------------------------------
        private Image Field(Transform parent, string name, float x, float y, float w, float h, Pal p)
        {
            NonsenseUI.Image(NonsenseUI.TopLeft(name + "E", parent, x, y, w, h), NonsenseSprites.Rounded(9), p.FieldEdge);
            return NonsenseUI.Image(NonsenseUI.TopLeft(name, parent, x + 1f, y + 1f, w - 2f, h - 2f), NonsenseSprites.Rounded(8), p.Field);
        }

        private void AddHit(float x, float y, float w, float h, Action click, Image img, Color baseCol, Color over)
        {
            _hits.Add(new Hit { X = x, Y = y, Bw = w, Bh = h, Click = click, Img = img, Base = baseCol, Over = over, InPop = _buildingPop });
        }

        private void AddScrollHit(float x, float y, float w, float h, Action click, Image img, Color baseCol, Color over)
        {
            _hits.Add(new Hit { X = x, Y = y, Bw = w, Bh = h, Click = click, Img = img, Base = baseCol, Over = over, Scroll = true });
        }

        private static void Icon(Transform parent, string name, Sprite sprite, float x, float y, float size, Color color)
        {
            if (sprite == null) return;
            Image img = NonsenseUI.Image(NonsenseUI.TopLeft(name, parent, x, y, size, size), sprite, color, Image.Type.Simple);
            img.raycastTarget = false;
        }

        private static TextMeshProUGUI Lbl(Transform parent, string name, string text, float size, Color color, float x, float y, float w, float h,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        {
            TextMeshProUGUI label = NonsenseUI.Label(parent, name, text, size, color, x, y, w, h, align, bold);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = true;
            label.raycastTarget = false;
            return label;
        }

        private static float Measure(string text, float size)
        {
            return string.IsNullOrEmpty(text) ? 0f : text.Length * size * 0.56f;
        }

        private static string Esc(string s)
        {
            return string.IsNullOrEmpty(s) ? string.Empty : s.Replace("<", "<noparse><</noparse>");
        }

        private static string MyName()
        {
            try
            {
                string n = NetworkSystem.Instance != null ? NetworkSystem.Instance.GetMyNickName() : null;
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch { }
            return "Gorilla";
        }

        private static Color MyColor()
        {
            try { if (VRRig.LocalRig != null) return VRRig.LocalRig.playerColor; } catch { }
            return new Color(0.95f, 0.55f, 0.3f);
        }

        private static int[] EnabledPerTab()
        {
            var counts = new int[SimpleTabs.Tabs.Length];
            try
            {
                foreach (Mod mod in ModRegistry.DiscoveredMods)
                {
                    if (mod == null || !mod.Enabled) continue;
                    int t = SimpleTabs.TabOfCategory(ModRegistry.CategoryOf(mod));
                    if (t >= 0 && t < counts.Length) counts[t]++;
                }
            }
            catch { }
            return counts;
        }
    }
}
