using System;
using System.Collections.Generic;
using System.Text;
using NonsenseMenu.ImGuiMenu;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// The setup guide: pick a menu from moving pictures, (Dear ImGui) Simple
    /// mode or a skin, on your hand or in the world, where notifications go,
    /// then a short "Getting ready" screen applies it all and opens the menu.
    /// Shown on the first launch and from Settings → Appearance. Nothing is
    /// changed until the last step, so it can be closed at any time.
    /// The pictures are in SetupGuide.Pictures.cs.
    /// </summary>
    internal sealed partial class SetupGuide : PanelSkin
    {
        internal const int GuideId = -2; // never a MenuStyle value
        internal static SetupGuide Current { get; private set; }

        private enum Step { Style, Skin, Place, Notify, Ready }

        private const int Cols = 3, PerPage = 6;
        private const float CardW = 330f, CardH = 252f, CardGap = 15f, Left = 30f, Top = 112f;
        private const float ReadySeconds = 2.6f;

        private static readonly Color Bg = new Color32(16, 17, 23, 252);
        private static readonly Color CardBg = new Color32(28, 30, 40, 255);
        private static readonly Color CardOver = new Color32(44, 48, 66, 255);
        private static readonly Color Accent = new Color32(124, 108, 255, 255);
        private static readonly Color Ink = new Color32(240, 241, 248, 255);
        private static readonly Color Dim = new Color32(158, 163, 182, 255);

        private Step _step;
        private int _style, _skin;         // skin: 0 = Simple mode, 1.. = ImGuiSkin index + 1
        private bool _hand, _notifyHand;
        private float _stepAt, _readyAt;
        private int _readyStage, _shownPage;
        private Image _bar;
        private TextMeshProUGUI _status;

        /// <summary>Things that move, called every frame with the time.</summary>
        private readonly List<Action<float>> _moving = new List<Action<float>>();

        internal override int StyleId { get { return GuideId; } }
        protected override string SkinName { get { return "Setup Guide"; } }
        protected override Vector2 PanelSize { get { return new Vector2(1080f, 716f); } }
        protected override Color LaserColor { get { return Accent; } }
        protected override Transform RideHand { get { return null; } }
        protected override bool StyleInUse { get { return true; } }
        protected override bool HasMenuTools { get { return false; } }
        protected override bool IsDragArea(float x, float y) { return y < 100f; }

        protected override void OnInitialized() { Current = this; }

        /// <summary>Starts from the first step, with your current choices marked.</summary>
        internal void Begin()
        {
            _style = Mathf.Clamp(Config.MenuStyle.Value, 0, MenuStyles.Names.Length - 1);
            // New players start on Simple; otherwise the look in use is marked.
            _skin = Config.ImGuiSimple.Value || !Config.SetupDone.Value ? 0 : Mathf.Clamp(Config.ImGuiSkin.Value, 0, ImGuiSkin.Names.Length - 1) + 1;
            _hand = MenuPlacement.OnHand(Config, _style);
            _notifyHand = Config.NotifyHand.Value != 0;
            Go(Step.Style);
            Page = _style / PerPage;
            SetOpen(true);
        }

        private void Go(Step step)
        {
            _step = step;
            _stepAt = Time.unscaledTime;
            Page = 0;
            if (step == Step.Ready) { _readyAt = Time.unscaledTime; _readyStage = 0; }
            Dirty = true;
        }

        protected override void Back()
        {
            switch (_step)
            {
                case Step.Style: SetOpen(false); break;
                case Step.Skin: Go(Step.Style); Page = _style / PerPage; break;
                case Step.Place: Go(_style == 2 ? Step.Skin : Step.Style); if (_step == Step.Style) Page = _style / PerPage; break;
                case Step.Notify: Go(Step.Place); break;
            }
        }

        private int Count { get { return _step == Step.Style ? MenuStyles.Names.Length : _step == Step.Skin ? ImGuiSkin.Names.Length + 1 : 0; } }
        protected override int PageCount { get { return Mathf.Max(1, (Count + PerPage - 1) / PerPage); } }

        protected override void AppendSignature(StringBuilder sb)
        {
            sb.Append("|G").Append((int)_step).Append('|').Append(_style).Append('|').Append(_skin)
              .Append(_hand ? 'h' : 'w').Append(_notifyHand ? 'h' : 'w');
        }

        // ---------------------------------------------------------------
        // Every frame: moving pictures, the ready bar
        // ---------------------------------------------------------------
        protected override void Tick()
        {
            // Animations off (Settings → Appearance): the pictures hold still.
            float t = Config.Animations.Value ? Time.unscaledTime : 1.3f;
            for (int i = 0; i < _moving.Count; i++) _moving[i](t);
            if (_step == Step.Ready && IsOpen) TickReady();
        }

        private void TickReady()
        {
            float k = Mathf.Clamp01((Time.unscaledTime - _readyAt) / ReadySeconds);
            if (_bar != null) _bar.rectTransform.sizeDelta = new Vector2(Mathf.Max(16f, 620f * k), 16f);

            // One piece of the work at each mark, so the game never hitches on all of it at once.
            if (_readyStage == 0 && k > 0.12f) { Do("Setting up " + LookName() + "...", ApplyLook); }
            else if (_readyStage == 1 && k > 0.35f) { Do(_hand ? "Putting it on your hand..." : "Placing it in the world...", () => MenuPlacement.Set(Config, _style, _hand)); }
            else if (_readyStage == 2 && k > 0.55f) { Do("Placing notifications...", ApplyNotify); }
            else if (_readyStage == 3 && k > 0.72f) { Do("Loading your mods...", () => Menu.BuildPagesForImGui()); }
            else if (_readyStage == 4 && k > 0.88f) { Do("Ready!", null); }
            else if (_readyStage == 5 && k >= 1f)
            {
                _readyStage = 6;
                Menu.FinishSetup(_style);
            }
        }

        private void Do(string status, Action work)
        {
            _readyStage++;
            if (_status != null) _status.text = status;
            if (work == null) return;
            try { work(); } catch (Exception e) { Plugin.Always?.LogWarning("Setup guide: " + e.Message); }
        }

        private void ApplyLook()
        {
            if (_style != 2) return;
            Config.ImGuiSimple.Value = _skin == 0;
            if (_skin > 0) Config.ImGuiSkin.Value = _skin - 1;
        }

        private void ApplyNotify()
        {
            if (!_notifyHand) Config.NotifyHand.Value = 0;
            else if (Config.NotifyHand.Value == 0) Config.NotifyHand.Value = 1; // keep a left / right choice made before
        }

        private string LookName()
        {
            return _style == 2 ? "Dear ImGui (" + SkinTitle(_skin) + ")" : MenuStyles.Name(_style);
        }

        private static string SkinTitle(int skin) { return skin == 0 ? "Simple" : ImGuiSkin.Names[skin - 1]; }

        // ---------------------------------------------------------------
        // Layout
        // ---------------------------------------------------------------
        protected override void BuildChrome(RectTransform panel)
        {
            Sprite(-26f, -20f, W + 52f, H + 52f, NonsenseSprites.Shadow(24, 28), new Color(0f, 0f, 0f, 0.6f), Image.Type.Sliced, panel);
            Box(0f, 0f, W, H, Bg, 24, panel);
            Outline(0f, 0f, W, H, new Color(1f, 1f, 1f, 0.09f), 24, 2, panel);
        }

        protected override void Draw()
        {
            _moving.Clear();
            _bar = null;
            _status = null;
            if (_step == Step.Ready) { DrawReady(); return; }

            string title, sub;
            switch (_step)
            {
                case Step.Style: title = "Pick your menu"; sub = "Every menu has the same mods. You can come back here from Settings, Appearance."; break;
                case Step.Skin: title = "Dear ImGui look"; sub = "Simple is plain ImGui. The others are full skins."; break;
                case Step.Place: title = "Where should the menu be?"; sub = "This is for VR. On PC the menu is always on your screen."; break;
                default: title = "Where should notifications be?"; sub = "This is for VR. On PC they are always on your screen."; break;
            }
            Text(Left, 20f, 640f, 42f, title, 30f, Ink, TextAlignmentOptions.MidlineLeft, true);
            Text(Left, 62f, 760f, 28f, sub, 16f, Dim);
            DrawDots();

            bool first = _step == Step.Style;
            Button(W - 30f - 130f, 26f, 130f, 54f, first ? "Close" : "Back", first ? (Action)(() => SetOpen(false)) : Back);

            if (_step == Step.Style)
                Grid(i => MenuStyles.Names[i], i => MenuStyles.Blurbs[i], (i, p) => StylePicture(p, i), i => i == _style, i =>
                {
                    if (i != _style) _hand = MenuPlacement.OnHand(Config, i);
                    _style = i;
                    Go(i == 2 ? Step.Skin : Step.Place);
                });
            else if (_step == Step.Skin)
                Grid(SkinTitle, i => i == 0 ? "Plain ImGui, easy to read" : i == 1 ? "The regular Nonsense layout" : SkinTitle(i) + " skin",
                    (i, p) => ImGuiPicture(p, i), i => i == _skin, i => { _skin = i; Go(Step.Place); });
            else if (_step == Step.Place)
            {
                bool canHand = MenuPlacement.CanHand(_style), canWorld = MenuPlacement.CanWorld(_style);
                Big(0, "On my hand", canHand ? "It goes where your hand goes" : MenuStyles.Name(_style) + " always floats. Hold grip to carry it", canHand,
                    canHand && (_hand || !canWorld), p => PlacePicture(p, true), () => { _hand = true; Go(Step.Notify); });
                Big(1, "In the world", canWorld ? "It stays where you leave it. Hold grip to move it" : MenuStyles.Name(_style) + " is always held in your hand", canWorld,
                    canWorld && (!_hand || !canHand), p => PlacePicture(p, false), () => { _hand = false; Go(Step.Notify); });
            }
            else
            {
                Big(0, "On my hand", "They pop up above your pointing hand", true, _notifyHand, p => NotifyPicture(p, true), () => { _notifyHand = true; Go(Step.Ready); });
                Big(1, "Fixed in front of me", "They stay in the same corner of your view", true, !_notifyHand, p => NotifyPicture(p, false), () => { _notifyHand = false; Go(Step.Ready); });
            }
        }

        private void DrawDots()
        {
            bool imgui = _style == 2;
            int n = imgui ? 4 : 3;
            int at = _step == Step.Style ? 0 : _step == Step.Skin ? 1 : _step == Step.Place ? n - 2 : n - 1;
            float x = W - 30f - 130f - 24f - n * 26f;
            for (int i = 0; i < n; i++) Box(x + i * 26f, 48f, i == at ? 20f : 10f, 10f, i <= at ? Accent : new Color(1f, 1f, 1f, 0.16f), 5);
        }

        private void Button(float x, float y, float w, float h, string label, Action click)
        {
            Image bg = Box(x, y, w, h, CardBg, 14);
            Text(x, y, w, h, label, 19f, Ink, TextAlignmentOptions.Center, true);
            Hit(x, y, w, h, click, bg, CardOver);
        }

        private void Grid(Func<int, string> name, Func<int, string> blurb, Action<int, Pic> picture, Func<int, bool> chosen, Action<int> pick)
        {
            Page = Mathf.Clamp(Page, 0, PageCount - 1);
            if (Page != _shownPage) { _shownPage = Page; _stepAt = Time.unscaledTime; }
            for (int slot = 0; slot < PerPage; slot++)
            {
                int i = Page * PerPage + slot;
                if (i >= Count) break;
                float x = Left + slot % Cols * (CardW + CardGap), y = Top + slot / Cols * (CardH + CardGap);
                Card(slot, x, y, CardW, CardH, name(i), blurb(i), chosen(i), true, p => picture(i, p), () => pick(i));
            }
            if (PageCount < 2) return;
            float py = H - 60f;
            if (Page > 0) Button(Left, py, 180f, 48f, "\u2039 Previous", () => TurnPage(-1));
            Text(0f, py, W, 48f, (Page + 1) + " / " + PageCount, 18f, Dim, TextAlignmentOptions.Center);
            if (Page < PageCount - 1) Button(W - Left - 180f, py, 180f, 48f, "More \u203A", () => TurnPage(1));
        }

        private void Big(int slot, string name, string blurb, bool enabled, bool chosen, Action<Pic> picture, Action pick)
        {
            const float w = 502f, h = 392f;
            Card(slot, Left + slot * (w + 16f), 150f, w, h, name, blurb, chosen, enabled, picture, pick);
        }

        /// <summary>A picture with a name and a line under it. The whole card is the button.</summary>
        private void Card(int slot, float x, float y, float w, float h, string name, string blurb, bool chosen, bool enabled, Action<Pic> picture, Action pick)
        {
            RectTransform card = NonsenseUI.TopLeft("Card", Root, x, y, w, h);
            CanvasGroup group = card.gameObject.AddComponent<CanvasGroup>();
            Image bg = Box(0f, 0f, w, h, CardBg, 16, card);
            const float pad = 6f, footer = 60f;
            RectTransform frame = NonsenseUI.TopLeft("Picture", card, pad, pad, w - pad * 2f, h - pad - footer);
            // A picture is 100 units wide; its height in units depends on the card.
            var pic = new Pic { Root = frame, U = (w - pad * 2f) / 100f, Hu = (h - pad - footer) / ((w - pad * 2f) / 100f) };
            Fill(pic, 0f, 0f, 100f, pic.Hu, new Color32(11, 13, 20, 255), 12);
            try { picture(pic); } catch (Exception e) { Plugin.Log?.LogWarning("Setup picture: " + e.Message); }

            Text(14f, h - footer + 5f, w - 28f, 28f, name, 19f, Ink, TextAlignmentOptions.MidlineLeft, true, card);
            Text(14f, h - footer + 31f, w - 28f, 22f, blurb, 13f, Dim, TextAlignmentOptions.MidlineLeft, false, card);
            if (chosen)
            {
                Outline(0f, 0f, w, h, Accent, 16, 3, card);
                Text(w - 114f, h - footer + 5f, 100f, 28f, "Current", 14f, Lighter(Accent, 0.35f), TextAlignmentOptions.MidlineRight, true, card);
            }

            // Cards rise in one after another when a step or page appears.
            float full = enabled ? 1f : 0.35f, from = _stepAt + slot * 0.05f;
            bool animate = Config.Animations.Value;
            group.alpha = animate ? 0f : full;
            _moving.Add(_ =>
            {
                float k = animate ? Mathf.Clamp01((Time.unscaledTime - from) / 0.28f) : 1f;
                k = 1f - (1f - k) * (1f - k);
                group.alpha = full * k;
                card.anchoredPosition = new Vector2(x, -y - (1f - k) * 26f);
            });
            if (enabled) Hit(x, y, w, h, pick, bg, CardOver);
        }

        private void DrawReady()
        {
            const float w = 460f;
            RectTransform frame = NonsenseUI.TopLeft("Picture", Root, (W - w) * 0.5f, 96f, w, w * 0.56f);
            var pic = new Pic { Root = frame, U = w / 100f, Hu = 56f };
            Fill(pic, 0f, 0f, 100f, 56f, new Color32(11, 13, 20, 255), 14);
            if (_style == 2) ImGuiPicture(pic, _skin); else StylePicture(pic, _style);

            Text(0f, 392f, W, 50f, "Getting ready", 34f, Ink, TextAlignmentOptions.Center, true);
            _status = Text(0f, 446f, W, 32f, LookName(), 18f, Dim, TextAlignmentOptions.Center);
            float bx = (W - 620f) * 0.5f;
            Box(bx, 506f, 620f, 16f, new Color(1f, 1f, 1f, 0.09f), 8);
            _bar = Box(bx, 506f, 16f, 16f, Accent, 8);
            Text(0f, 540f, W, 28f, "Your menu button opens and closes it from now on", 15f, Dim, TextAlignmentOptions.Center);
        }
    }

    /// <summary>"On my hand" or "in the world" for any menu style, whichever setting that style keeps it in.</summary>
    internal static class MenuPlacement
    {
        internal static bool CanHand(int style) { return style != 3 && style != 4; }   // Wave, Fateful float
        internal static bool CanWorld(int style) { return style != 11; }               // Synapse is always held

        internal static bool OnHand(MenuConfig c, int style)
        {
            if (!CanHand(style)) return false;
            if (!CanWorld(style)) return true;
            switch (style)
            {
                case 0: case 5: case 6: return c.HoldMenu.Value;
                case 1: return c.HandheldAttach.Value != 1;
                case 2: return c.ImGuiDisplay.Value >= 3;
                case 12: return OnyxMenu.OnHand;
                default: PanelSkin p = PanelSkin.For(style); return p != null && p.HeldInHand;
            }
        }

        internal static void Set(MenuConfig c, int style, bool hand)
        {
            if (!CanHand(style) || !CanWorld(style) || OnHand(c, style) == hand) return;
            switch (style)
            {
                case 0: case 5: case 6: c.HoldMenu.Value = hand; break;
                case 1: c.HandheldAttach.Value = hand ? 0 : 1; break;
                case 2: c.ImGuiDisplay.Value = hand ? 4 : 0; break;
                case 12: OnyxMenu.OnHand = hand; break;
                default: PanelSkin p = PanelSkin.For(style); if (p != null) p.HeldInHand = hand; break;
            }
        }
    }
}
