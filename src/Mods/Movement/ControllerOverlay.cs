using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// The on-screen controller for Controller Play (the HUD).
    ///
    /// Styles: Auto (matches the controller you plugged in), Xbox 360 (white),
    /// Xbox One / Series (black), PlayStation (light body, touchpad, shape
    /// buttons), Nintendo (dark Pro-style body, A / B / X / Y in Nintendo
    /// places) and Simple (just a row of button chips). Buttons light up, the
    /// sticks move and the triggers fill as you use them; a legend lists what
    /// each input does with the names printed on your controller; the top line
    /// shows what your gorilla is doing, with a needle for the direction, and a
    /// ring round the jump button fills while you charge a jump.
    ///
    /// Size, corner, opacity and the legend are adjustable. No console logos:
    /// guide / home buttons are plain rings.
    /// </summary>
    internal sealed class ControllerOverlay : MonoBehaviour
    {
        internal const int StyleAuto = 0, Style360 = 1, StyleOne = 2, StylePS = 3, StyleNintendo = 4, StyleSimple = 5;
        internal static readonly string[] StyleNames = { "Auto (match my controller)", "Xbox 360", "Xbox One / Series", "PlayStation", "Nintendo", "Simple (buttons only)" };
        internal static readonly string[] CornerNames = { "Bottom left", "Bottom right", "Top left", "Top right" };

        private const float BodyY = 34f, BodyW = 320f, BodyH = 230f;
        private const float LegendW = 476f;

        private static readonly Color PartHot = new Color(0.55f, 0.85f, 0.45f, 1f);
        private static readonly Color PanelCol = new Color(0.07f, 0.08f, 0.09f, 0.78f);

        private Canvas _canvas;
        private RectTransform _root;
        private CanvasGroup _group;
        private RectTransform _crosshair;
        private TextMeshProUGUI _status;
        private TextMeshProUGUI _gait;
        private RectTransform _needle;
        private Image _needleImg;
        private Image _chargeRing;
        private readonly List<TextMeshProUGUI> _legend = new List<TextMeshProUGUI>();
        private string[] _legendLines;

        private sealed class Button
        {
            public Image Img;
            public Color Idle, Hot;
            public System.Func<Gamepad, bool> Read;
        }
        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<KeyValuePair<RectTransform, System.Func<Gamepad, float>>> _triggers = new List<KeyValuePair<RectTransform, System.Func<Gamepad, float>>>();
        private float _triggerW = 44f;
        private RectTransform _leftKnob, _rightKnob;
        private Image _leftKnobImg, _rightKnobImg;
        private Vector2 _leftCentre, _rightCentre;
        private Color _knobIdle, _knobHot;

        private float _alpha;
        private float _lastInput = -100f;

        /// <summary>0 off, 1 when used (fades after a few idle seconds), 2 always.</summary>
        internal int Mode = 1;

        // HUD options
        private int _style = StyleAuto;
        private float _size = 1f;
        private int _corner;
        private float _opacity = 1f;
        private bool _showLegend = true;
        private int _builtStyle = -1;
        private bool _builtLegend;

        internal static ControllerOverlay Create()
        {
            var go = new GameObject("NonsenseControllerOverlay");
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            ControllerOverlay overlay = go.AddComponent<ControllerOverlay>();
            overlay.BuildCanvas();
            return overlay;
        }

        /// <summary>HUD options from Controller Play's settings.</summary>
        internal void Configure(int style, float size, int corner, float opacity, bool legend)
        {
            _style = Mathf.Clamp(style, 0, StyleNames.Length - 1);
            _size = Mathf.Clamp(size, 0.4f, 2f);
            _corner = Mathf.Clamp(corner, 0, 3);
            _opacity = Mathf.Clamp(opacity, 0.2f, 1f);
            _showLegend = legend;
        }

        private int ResolvedStyle()
        {
            if (_style != StyleAuto) return _style;
            switch (GamepadInput.Family)
            {
                case PadFamily.XboxOne: return StyleOne;
                case PadFamily.PlayStation: return StylePS;
                case PadFamily.Nintendo: return StyleNintendo;
                default: return Style360;
            }
        }

        private static PadFamily LabelFamily(int style)
        {
            switch (style)
            {
                case StyleOne: return PadFamily.XboxOne;
                case StylePS: return PadFamily.PlayStation;
                case StyleNintendo: return PadFamily.Nintendo;
                case Style360: return PadFamily.Xbox360;
                default: return GamepadInput.Family;
            }
        }

        private void BuildCanvas()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 120;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Crosshair at the screen centre (a reached hand goes there).
            _crosshair = NonsenseUI.Rect("Crosshair", transform);
            _crosshair.anchorMin = _crosshair.anchorMax = _crosshair.pivot = new Vector2(0.5f, 0.5f);
            _crosshair.sizeDelta = new Vector2(14f, 14f);
            _crosshair.anchoredPosition = Vector2.zero;
            NonsenseUI.Image(_crosshair, NonsenseSprites.CircleRing(2.5f), new Color(1f, 1f, 1f, 0.9f), Image.Type.Simple);
            _crosshair.gameObject.SetActive(false);
        }

        // -----------------------------------------------------------------
        // Building one style
        // -----------------------------------------------------------------

        private void Rebuild(int style)
        {
            if (_root != null) Destroy(_root.gameObject);
            _buttons.Clear();
            _triggers.Clear();
            _legend.Clear();
            _leftKnob = _rightKnob = null;
            _chargeRing = null;
            _builtStyle = style;
            _builtLegend = _showLegend;

            bool simple = style == StyleSimple;
            float bodyW = simple ? 380f : BodyW;
            float w = bodyW + (_showLegend ? LegendW + 24f : 224f);
            float h = simple ? 132f : 280f;
            _root = NonsenseUI.Rect("Root", transform);
            NonsenseMenu.Mods.Overlays.HudHandle.Attach(_root.gameObject, "NonsenseControllerOverlay", "Controller", true);
            _root.sizeDelta = new Vector2(w, h);
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = _alpha * _opacity;
            _group.blocksRaycasts = false;
            _group.interactable = false;

            PadFamily fam = LabelFamily(style);
            if (simple) BuildChips(fam);
            else BuildPad(style, fam);

            // Status / gait strip, then the legend.
            float px = bodyW + 24f;
            float pw = w - px;
            float panelTop = simple ? 0f : 22f;
            float panelH = _showLegend ? h - panelTop : 70f;
            RectTransform panel = NonsenseUI.TopLeft("Legend", _root, px, panelTop, pw, panelH);
            NonsenseUI.Image(panel, NonsenseSprites.Rounded(14), PanelCol);
            float top = panelTop + 10f;
            _status = NonsenseUI.Label(_root, "Status", "", 19f, new Color(0.62f, 0.90f, 0.52f, 1f), px + 20f, top, Mathf.Max(60f, pw * 0.48f), 30f, TextAlignmentOptions.MidlineLeft, true);
            _status.textWrappingMode = TextWrappingModes.NoWrap;
            _status.overflowMode = TextOverflowModes.Ellipsis;
            _gait = NonsenseUI.Label(_root, "Gait", "", 18f, new Color(0.95f, 0.95f, 0.97f, 1f), px + pw * 0.5f, top, pw * 0.5f - 66f, 30f, TextAlignmentOptions.MidlineRight, true);
            _gait.textWrappingMode = TextWrappingModes.NoWrap;
            _gait.overflowMode = TextOverflowModes.Ellipsis;
            BuildCompass(px + pw - 46f, top + 1f);

            if (_showLegend)
            {
                int lines = simple ? 3 : 6;
                float step = simple ? 26f : 32f;
                for (int i = 0; i < lines; i++)
                {
                    TextMeshProUGUI t = NonsenseUI.Label(_root, "L" + i, "", simple ? 15f : 17f, new Color(0.92f, 0.93f, 0.95f, 1f),
                        px + 20f, top + 34f + i * step, pw - 40f, 28f, TextAlignmentOptions.MidlineLeft);
                    t.richText = true;
                    t.textWrappingMode = TextWrappingModes.NoWrap;
                    t.overflowMode = TextOverflowModes.Ellipsis;
                    _legend.Add(t);
                }
                if (_legendLines != null) SetLegend(_legendLines, true);
            }
            Place();
        }

        private void Place()
        {
            if (_root == null) return;
            bool right = _corner == 1 || _corner == 3;
            bool topSide = _corner >= 2;
            Vector2 a = new Vector2(right ? 1f : 0f, topSide ? 1f : 0f);
            _root.anchorMin = _root.anchorMax = _root.pivot = a;
            _root.anchoredPosition = new Vector2(right ? -28f : 28f, topSide ? -24f : 24f);
            _root.localScale = Vector3.one * _size;
        }

        private void BuildCompass(float x, float y)
        {
            RectTransform compass = NonsenseUI.TopLeft("Compass", _root, x, y, 28f, 28f);
            NonsenseUI.Image(compass, NonsenseSprites.Circle(), new Color(0.12f, 0.13f, 0.14f, 1f), Image.Type.Simple);
            RectTransform ring = NonsenseUI.TopLeft("CompassR", _root, x, y, 28f, 28f);
            NonsenseUI.Image(ring, NonsenseSprites.CircleRing(1.5f), new Color(0.55f, 0.57f, 0.60f, 1f), Image.Type.Simple);
            _needle = NonsenseUI.Rect("Needle", compass);
            _needle.anchorMin = _needle.anchorMax = new Vector2(0.5f, 0.5f);
            _needle.pivot = new Vector2(0.5f, 0f);
            _needle.sizeDelta = new Vector2(4f, 12f);
            _needle.anchoredPosition = Vector2.zero;
            _needleImg = NonsenseUI.Image(_needle, NonsenseSprites.Rounded(2), PartHot);
            RectTransform hub = NonsenseUI.Rect("Hub", compass);
            hub.anchorMin = hub.anchorMax = hub.pivot = new Vector2(0.5f, 0.5f);
            hub.sizeDelta = new Vector2(6f, 6f);
            hub.anchoredPosition = Vector2.zero;
            NonsenseUI.Image(hub, NonsenseSprites.Circle(), new Color(0.9f, 0.9f, 0.92f, 1f), Image.Type.Simple);
        }

        /// <summary>A full controller drawing.</summary>
        private void BuildPad(int style, PadFamily fam)
        {
            bool dark = style == StyleOne || style == StyleNintendo;
            bool ps = style == StylePS;
            Color well = dark ? new Color(0.06f, 0.06f, 0.07f, 1f) : new Color(0.20f, 0.21f, 0.23f, 1f);
            Color part = dark ? new Color(0.30f, 0.31f, 0.34f, 1f) : new Color(0.78f, 0.79f, 0.81f, 1f);
            Color trig = dark ? new Color(0.22f, 0.23f, 0.25f, 1f) : new Color(0.55f, 0.56f, 0.59f, 1f);
            _knobIdle = dark ? new Color(0.18f, 0.19f, 0.21f, 1f) : new Color(0.32f, 0.33f, 0.36f, 1f);
            _knobHot = PartHot;

            // Triggers and bumpers (behind the body).
            Trigger("LT", 62f, 20f, trig, p => p.leftTrigger.ReadValue());
            Trigger("RT", 214f, 20f, trig, p => p.rightTrigger.ReadValue());
            AddButton("LB", 46f, 36f, 84f, 22f, NonsenseSprites.Rounded(9), part, PartHot, p => p.leftShoulder.isPressed);
            AddButton("RB", 190f, 36f, 84f, 22f, NonsenseSprites.Rounded(9), part, PartHot, p => p.rightShoulder.isPressed);

            RectTransform body = NonsenseUI.TopLeft("Body", _root, 0f, BodyY, BodyW, BodyH);
            NonsenseUI.Image(body, ControllerArt.Body(style), Color.white, Image.Type.Simple);

            // Where things go: offset sticks (Xbox, Nintendo) or level sticks below (PlayStation).
            Vector2 ls, rs, dpad, face, back, start, guide;
            if (ps)
            {
                ls = new Vector2(116f, BodyY + 136f);
                rs = new Vector2(204f, BodyY + 136f);
                dpad = new Vector2(70f, BodyY + 80f);
                face = new Vector2(250f, BodyY + 80f);
                back = new Vector2(98f, BodyY + 30f);
                start = new Vector2(222f, BodyY + 30f);
                guide = new Vector2(160f, BodyY + 120f);
                RectTransform touch = NonsenseUI.TopLeft("Touchpad", _root, 112f, BodyY + 14f, 96f, 60f);
                NonsenseUI.Image(touch, NonsenseSprites.Rounded(10), new Color(0.13f, 0.14f, 0.16f, 1f));
            }
            else
            {
                ls = new Vector2(86f, BodyY + 74f);
                rs = new Vector2(204f, BodyY + 132f);
                dpad = new Vector2(118f, BodyY + 132f);
                face = new Vector2(236f, BodyY + 74f);
                back = new Vector2(132f, BodyY + 78f);
                start = new Vector2(188f, BodyY + 78f);
                guide = new Vector2(160f, BodyY + 66f);
            }

            _leftCentre = ls;
            _rightCentre = rs;
            StickWell("LSW", ls, well);
            StickWell("RSW", rs, well);
            _leftKnobImg = Knob("LS", ls, out _leftKnob);
            _rightKnobImg = Knob("RS", rs, out _rightKnob);

            // D-pad.
            if (!ps)
            {
                RectTransform dBase = NonsenseUI.TopLeft("DPad", _root, dpad.x - 22f, dpad.y - 22f, 44f, 44f);
                NonsenseUI.Image(dBase, NonsenseSprites.Circle(), well, Image.Type.Simple);
            }
            Sprite dSprite = NonsenseSprites.Rounded(3);
            Color dIdle = ps ? new Color(0.20f, 0.21f, 0.23f, 1f) : part;
            AddButton("DU", dpad.x - 6f, dpad.y - 19f, 12f, 15f, dSprite, dIdle, PartHot, p => p.dpad.up.isPressed);
            AddButton("DD", dpad.x - 6f, dpad.y + 4f, 12f, 15f, dSprite, dIdle, PartHot, p => p.dpad.down.isPressed);
            AddButton("DL", dpad.x - 19f, dpad.y - 6f, 15f, 12f, dSprite, dIdle, PartHot, p => p.dpad.left.isPressed);
            AddButton("DR", dpad.x + 4f, dpad.y - 6f, 15f, 12f, dSprite, dIdle, PartHot, p => p.dpad.right.isPressed);

            // Guide / home (plain ring, no logo), back / start.
            float gr = ps ? 12f : 17f;
            RectTransform g = NonsenseUI.TopLeft("Guide", _root, guide.x - gr, guide.y - gr, gr * 2f, gr * 2f);
            NonsenseUI.Image(g, NonsenseSprites.Circle(), dark || ps ? new Color(0.16f, 0.17f, 0.19f, 1f) : new Color(0.70f, 0.72f, 0.75f, 1f), Image.Type.Simple);
            RectTransform gRing = NonsenseUI.TopLeft("GuideR", _root, guide.x - gr, guide.y - gr, gr * 2f, gr * 2f);
            NonsenseUI.Image(gRing, NonsenseSprites.CircleRing(2.5f), style == Style360 ? new Color(0.50f, 0.78f, 0.42f, 1f) : new Color(0.75f, 0.77f, 0.80f, 1f), Image.Type.Simple);
            Color small = dark ? new Color(0.40f, 0.41f, 0.44f, 1f) : new Color(0.20f, 0.21f, 0.23f, 1f);
            AddButton("Back", back.x - 8f, back.y - 5f, 16f, 11f, NonsenseSprites.Rounded(5), small, PartHot, p => p.selectButton.isPressed);
            AddButton("Start", start.x - 8f, start.y - 5f, 16f, 11f, NonsenseSprites.Rounded(5), small, PartHot, p => p.startButton.isPressed);

            // Face buttons, each in its own controller's look.
            Face("A", face + new Vector2(0f, 22f), style, fam, p => p.buttonSouth.isPressed);
            Face("B", face + new Vector2(22f, 0f), style, fam, p => p.buttonEast.isPressed);
            Face("X", face + new Vector2(-22f, 0f), style, fam, p => p.buttonWest.isPressed);
            Face("Y", face + new Vector2(0f, -22f), style, fam, p => p.buttonNorth.isPressed);

            // Jump charge: a ring round the bottom button.
            Vector2 a = face + new Vector2(0f, 22f);
            RectTransform ringA = NonsenseUI.TopLeft("ACharge", _root, a.x - 16f, a.y - 16f, 32f, 32f);
            _chargeRing = NonsenseUI.Image(ringA, NonsenseSprites.CircleRing(3f), new Color(0.62f, 0.95f, 0.45f, 1f), Image.Type.Filled);
            _chargeRing.fillMethod = Image.FillMethod.Radial360;
            _chargeRing.fillOrigin = (int)Image.Origin360.Top;
            _chargeRing.fillClockwise = true;
            _chargeRing.fillAmount = 0f;
        }

        /// <summary>Simple: a block of button chips named for your controller, plus trigger bars.</summary>
        private void BuildChips(PadFamily fam)
        {
            _knobIdle = new Color(0.32f, 0.33f, 0.36f, 1f);
            _knobHot = PartHot;
            RectTransform back = NonsenseUI.TopLeft("ChipsBack", _root, 0f, 0f, 380f, 132f);
            NonsenseUI.Image(back, NonsenseSprites.Rounded(14), PanelCol);
            string[] ids = { "A", "B", "X", "Y", "LB", "RB", "L3", "R3", "Back", "Start" };
            System.Func<Gamepad, bool>[] reads =
            {
                p => p.buttonSouth.isPressed, p => p.buttonEast.isPressed, p => p.buttonWest.isPressed, p => p.buttonNorth.isPressed,
                p => p.leftShoulder.isPressed, p => p.rightShoulder.isPressed, p => p.leftStickButton.isPressed, p => p.rightStickButton.isPressed,
                p => p.selectButton.isPressed, p => p.startButton.isPressed,
            };
            Color idle = new Color(0.20f, 0.21f, 0.23f, 1f);
            for (int i = 0; i < ids.Length; i++)
            {
                float x = 12f + (i % 5) * 72f, y = 12f + (i / 5) * 40f;
                AddButton("C" + i, x, y, 66f, 32f, NonsenseSprites.Rounded(8), idle, PartHot, reads[i]);
                TextMeshProUGUI t = NonsenseUI.Label(_root, "CT" + i, GamepadInput.Label(ids[i], fam), 15f, Color.white, x, y, 66f, 32f, TextAlignmentOptions.Center, true);
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Ellipsis;
            }
            Trigger(GamepadInput.Label("LT", fam), 12f, 98f, idle, p => p.leftTrigger.ReadValue(), 170f, true);
            Trigger(GamepadInput.Label("RT", fam), 198f, 98f, idle, p => p.rightTrigger.ReadValue(), 170f, true);
        }

        private void Trigger(string label, float x, float y, Color back, System.Func<Gamepad, float> read, float w = 44f, bool labelled = false)
        {
            _triggerW = w;
            RectTransform bg = NonsenseUI.TopLeft("T" + label, _root, x, y, w, 18f);
            NonsenseUI.Image(bg, NonsenseSprites.Rounded(6), back);
            RectTransform fill = NonsenseUI.TopLeft("TF" + label, _root, x, y, 0f, 18f);
            NonsenseUI.Image(fill, NonsenseSprites.Rounded(6), PartHot);
            _triggers.Add(new KeyValuePair<RectTransform, System.Func<Gamepad, float>>(fill, read));
            if (labelled)
            {
                TextMeshProUGUI t = NonsenseUI.Label(_root, "TL" + label, label, 13f, Color.white, x, y, w, 18f, TextAlignmentOptions.Center, true);
                t.textWrappingMode = TextWrappingModes.NoWrap;
            }
        }

        private void StickWell(string name, Vector2 c, Color col)
        {
            RectTransform w = NonsenseUI.TopLeft(name, _root, c.x - 25f, c.y - 25f, 50f, 50f);
            NonsenseUI.Image(w, NonsenseSprites.Circle(), col, Image.Type.Simple);
        }

        private Image Knob(string name, Vector2 c, out RectTransform rect)
        {
            rect = NonsenseUI.TopLeft(name, _root, c.x - 16f, c.y - 16f, 32f, 32f);
            return NonsenseUI.Image(rect, NonsenseSprites.Circle(), _knobIdle, Image.Type.Simple);
        }

        /// <summary>
        /// One face button. <paramref name="id"/> is its position by Xbox name
        /// (A bottom, B right, X left, Y top); the look follows the style.
        /// </summary>
        private void Face(string id, Vector2 c, int style, PadFamily fam, System.Func<Gamepad, bool> read)
        {
            Color baseCol, glyphCol;
            string letter = GamepadInput.Label(id, fam);
            int glyph = -1;
            switch (style)
            {
                case StylePS:
                    baseCol = new Color(0.14f, 0.15f, 0.17f, 1f);
                    glyph = id == "A" ? 0 : id == "B" ? 1 : id == "X" ? 2 : 3;
                    glyphCol = id == "A" ? new Color(0.50f, 0.66f, 0.98f, 1f) : id == "B" ? new Color(0.95f, 0.40f, 0.42f, 1f)
                             : id == "X" ? new Color(0.92f, 0.55f, 0.80f, 1f) : new Color(0.35f, 0.85f, 0.70f, 1f);
                    break;
                case StyleNintendo:
                    baseCol = new Color(0.24f, 0.25f, 0.27f, 1f);
                    glyphCol = Color.white;
                    break;
                case StyleOne:
                    baseCol = new Color(0.10f, 0.10f, 0.11f, 1f);
                    glyphCol = XboxColour(id);
                    break;
                default:
                    baseCol = Color.Lerp(XboxColour(id), new Color(0.25f, 0.25f, 0.27f, 1f), 0.25f);
                    glyphCol = Color.white;
                    break;
            }
            Color hot = Color.Lerp(style == Style360 ? XboxColour(id) : baseCol, Color.white, 0.4f);
            AddButton(id, c.x - 11f, c.y - 11f, 22f, 22f, NonsenseSprites.Circle(), baseCol, hot, read, Image.Type.Simple);
            if (glyph >= 0)
            {
                RectTransform gr = NonsenseUI.TopLeft(id + "G", _root, c.x - 7f, c.y - 7f, 14f, 14f);
                NonsenseUI.Image(gr, ControllerArt.Glyph(glyph), glyphCol, Image.Type.Simple);
            }
            else
            {
                TextMeshProUGUI t = NonsenseUI.Label(_root, id + "T", letter, 14f, glyphCol, c.x - 11f, c.y - 11f, 22f, 22f, TextAlignmentOptions.Center, true);
                t.raycastTarget = false;
            }
        }

        private static Color XboxColour(string id)
        {
            switch (id)
            {
                case "A": return new Color(0.33f, 0.76f, 0.24f, 1f);
                case "B": return new Color(0.88f, 0.23f, 0.22f, 1f);
                case "X": return new Color(0.22f, 0.47f, 0.92f, 1f);
                default: return new Color(0.97f, 0.78f, 0.16f, 1f);
            }
        }

        private void AddButton(string name, float x, float y, float w, float h, Sprite sprite, Color idle, Color hot,
            System.Func<Gamepad, bool> read, Image.Type type = Image.Type.Sliced)
        {
            RectTransform r = NonsenseUI.TopLeft(name, _root, x, y, w, h);
            Image img = NonsenseUI.Image(r, sprite, idle, type);
            _buttons.Add(new Button { Img = img, Idle = idle, Hot = hot, Read = read });
        }

        // -----------------------------------------------------------------
        // Per frame
        // -----------------------------------------------------------------

        /// <summary>Called every frame by Controller Play.</summary>
        internal void Tick(Gamepad pad, bool showCrosshair)
        {
            int style = ResolvedStyle();
            if (_root == null || style != _builtStyle || _showLegend != _builtLegend) Rebuild(style);
            Place();

            bool connected = pad != null;
            _status.text = connected ? GamepadInput.FamilyName(GamepadInput.Family) + ": " + Name(pad) : "No controller: plug one in";
            _status.color = connected ? new Color(0.62f, 0.90f, 0.52f, 1f) : new Color(1f, 0.62f, 0.45f, 1f);

            bool used = false;
            Vector2 ls = Vector2.zero, rs = Vector2.zero;
            if (connected)
            {
                ls = pad.leftStick.ReadValue();
                rs = pad.rightStick.ReadValue();
                foreach (Button b in _buttons)
                {
                    bool on = false;
                    try { on = b.Read(pad); } catch { }
                    b.Img.color = on ? b.Hot : b.Idle;
                    used |= on;
                }
                foreach (var t in _triggers)
                {
                    float v = 0f;
                    try { v = Mathf.Clamp01(t.Value(pad)); } catch { }
                    t.Key.sizeDelta = new Vector2(_triggerW * v, 18f);
                    used |= v > 0.1f;
                }
                used |= ls.sqrMagnitude > 0.04f || rs.sqrMagnitude > 0.04f;
            }
            if (_leftKnob != null) PlaceKnob(_leftKnob, _leftKnobImg, _leftCentre, ls, connected && pad.leftStickButton.isPressed);
            if (_rightKnob != null) PlaceKnob(_rightKnob, _rightKnobImg, _rightCentre, rs, connected && pad.rightStickButton.isPressed);

            // Movement readout (Walk Sim / VR Simulation).
            string gait = WalkSimMod.Gait ?? "";
            if (_gait.text != gait) _gait.text = gait;
            float angle = WalkSimMod.MoveAngle;
            bool moving = !float.IsNaN(angle);
            if (_needle.gameObject.activeSelf != moving) _needle.gameObject.SetActive(moving);
            if (moving) _needle.localRotation = Quaternion.Euler(0f, 0f, -angle);
            float charge = WalkSimMod.JumpCharge;
            if (_chargeRing != null) _chargeRing.fillAmount = charge > 0f ? charge : 0f;
            _needleImg.color = charge >= 0f ? new Color(0.97f, 0.78f, 0.16f, 1f) : PartHot;
            if (charge >= 0f || used) _lastInput = Time.unscaledTime;

            // Visibility: Always, or When used (fades after 5 s without input; shown while no pad is found).
            float target;
            if (Mode <= 0) target = 0f;
            else if (Mode >= 2) target = 1f;
            else target = !connected || Time.unscaledTime - _lastInput < 5f ? 1f : 0f;
            if (NonsenseMenu.Mods.Overlays.HudEditorMod.Editing && Mode > 0) target = 1f;   // show it to move it
            if (NonsenseMenuBehaviour.IsVrActive()) target = 0f;   // a headset player doesn't need it
            _alpha = Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime * (target > _alpha ? 6f : 1.5f));
            _group.alpha = _alpha * _opacity;

            bool cross = showCrosshair && !NonsenseMenuBehaviour.IsVrActive();
            if (_crosshair.gameObject.activeSelf != cross) _crosshair.gameObject.SetActive(cross);
        }

        internal void ShowNow() { _lastInput = Time.unscaledTime; }

        /// <summary>The legend follows the current button layout.</summary>
        internal void SetLegend(string[] lines) { SetLegend(lines, false); }

        private void SetLegend(string[] lines, bool force)
        {
            if (lines == null) return;
            _legendLines = lines;
            for (int i = 0; i < _legend.Count; i++)
            {
                string text = i < lines.Length ? lines[i] : "";
                if (force || _legend[i].text != text) _legend[i].text = text;
            }
        }

        private void PlaceKnob(RectTransform knob, Image img, Vector2 centre, Vector2 stick, bool clicked)
        {
            Vector2 p = centre + new Vector2(stick.x, -stick.y) * 10f;
            knob.anchoredPosition = new Vector2(p.x - 16f, -(p.y - 16f));
            img.color = clicked ? _knobHot : _knobIdle;
        }

        private static string Name(Gamepad pad)
        {
            string n = pad.displayName;
            if (string.IsNullOrEmpty(n)) n = pad.name;
            return string.IsNullOrEmpty(n) ? "connected" : n;
        }
    }

    /// <summary>Controller bodies and button glyphs, painted once from distance shapes.</summary>
    internal static class ControllerArt
    {
        private static readonly Dictionary<int, Sprite> Bodies = new Dictionary<int, Sprite>();
        private static readonly Sprite[] Glyphs = new Sprite[4];

        internal static Sprite Body(int style)
        {
            Sprite cached;
            if (Bodies.TryGetValue(style, out cached) && cached != null) return cached;

            Color top, bottom, edge;
            switch (style)
            {
                case ControllerOverlay.StyleOne:
                    top = new Color(0.23f, 0.24f, 0.26f, 1f); bottom = new Color(0.10f, 0.10f, 0.11f, 1f); edge = new Color(0.02f, 0.02f, 0.03f, 1f);
                    break;
                case ControllerOverlay.StylePS:
                    top = new Color(0.95f, 0.96f, 0.97f, 1f); bottom = new Color(0.80f, 0.82f, 0.86f, 1f); edge = new Color(0.30f, 0.32f, 0.36f, 1f);
                    break;
                case ControllerOverlay.StyleNintendo:
                    top = new Color(0.22f, 0.23f, 0.25f, 1f); bottom = new Color(0.12f, 0.12f, 0.13f, 1f); edge = new Color(0.03f, 0.03f, 0.04f, 1f);
                    break;
                default:
                    top = new Color(0.96f, 0.96f, 0.97f, 1f); bottom = new Color(0.80f, 0.81f, 0.83f, 1f); edge = new Color(0.42f, 0.44f, 0.47f, 1f);
                    break;
            }

            const int tw = 640, th = 460;   // 2x the 320 x 230 overlay units
            var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[tw * th];
            for (int y = 0; y < th; y++)
            {
                for (int x = 0; x < tw; x++)
                {
                    var p = new Vector2((x + 0.5f) * 0.5f, 230f - (y + 0.5f) * 0.5f);   // body units, y down
                    float d = style == ControllerOverlay.StylePS ? SdfPS(p) : style == ControllerOverlay.StyleNintendo ? SdfPro(p) : SdfXbox(p);
                    float a = Mathf.Clamp01(0.5f - d * 2f);
                    if (a <= 0f) continue;
                    float shade = Mathf.Clamp01(p.y / 220f);
                    Color c = Color.Lerp(top, bottom, shade * shade);
                    float rim = Mathf.Clamp01((d + 3.2f) * 0.8f);
                    c = Color.Lerp(c, edge, rim);
                    c.a = a;
                    px[y * tw + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tw, th), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Bodies[style] = sprite;
            return sprite;
        }

        /// <summary>PlayStation-style button shapes: 0 cross, 1 circle, 2 square, 3 triangle (white, tinted by the image).</summary>
        internal static Sprite Glyph(int kind)
        {
            kind = Mathf.Clamp(kind, 0, 3);
            if (Glyphs[kind] != null) return Glyphs[kind];
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[n * n];
            const float stroke = 4.2f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f);
                    float d;
                    switch (kind)
                    {
                        case 0:
                            d = Mathf.Min(Segment(p, new Vector2(-20f, -20f), new Vector2(20f, 20f)),
                                          Segment(p, new Vector2(-20f, 20f), new Vector2(20f, -20f))) - stroke;
                            break;
                        case 1:
                            d = Mathf.Abs(p.magnitude - 21f) - stroke;
                            break;
                        case 2:
                        {
                            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - new Vector2(19f, 19f);
                            float box = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f);
                            d = Mathf.Abs(box) - stroke;
                            break;
                        }
                        default:
                        {
                            Vector2 a = new Vector2(0f, 23f), b = new Vector2(-22f, -16f), c = new Vector2(22f, -16f);
                            d = Mathf.Min(Segment(p, a, b), Mathf.Min(Segment(p, b, c), Segment(p, c, a))) - stroke;
                            break;
                        }
                    }
                    float alpha = Mathf.Clamp01(0.5f - d);
                    px[y * n + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            Sprite s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            s.hideFlags = HideFlags.HideAndDontSave;
            Glyphs[kind] = s;
            return s;
        }

        private static float SdfXbox(Vector2 p)
        {
            float top = Box(p, new Vector2(160f, 76f), new Vector2(140f, 56f), 48f);
            float left = Capsule(p, new Vector2(84f, 104f), new Vector2(56f, 186f), 44f);
            float right = Capsule(p, new Vector2(236f, 104f), new Vector2(264f, 186f), 44f);
            return SmoothMin(SmoothMin(top, left, 28f), right, 28f);
        }

        private static float SdfPro(Vector2 p)
        {
            float top = Box(p, new Vector2(160f, 78f), new Vector2(146f, 58f), 40f);
            float left = Capsule(p, new Vector2(80f, 104f), new Vector2(50f, 192f), 42f);
            float right = Capsule(p, new Vector2(240f, 104f), new Vector2(270f, 192f), 42f);
            return SmoothMin(SmoothMin(top, left, 24f), right, 24f);
        }

        private static float SdfPS(Vector2 p)
        {
            float top = Box(p, new Vector2(160f, 74f), new Vector2(152f, 52f), 36f);
            float left = Capsule(p, new Vector2(66f, 100f), new Vector2(42f, 200f), 38f);
            float right = Capsule(p, new Vector2(254f, 100f), new Vector2(278f, 200f), 38f);
            return SmoothMin(SmoothMin(top, left, 22f), right, 22f);
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude;
        }

        private static float Box(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(r, r);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
        }

        private static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }

        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }
    }
}
