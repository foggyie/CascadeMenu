using System.Collections.Generic;
using CascadeMenu.Menu;
using CascadeMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CascadeMenu.Mods.Movement
{
    /// <summary>
    /// The on-screen controller for Controller Play: a 360-style pad (white
    /// body, two grips, offset sticks, coloured A / B / X / Y) drawn in the
    /// bottom-left corner. Buttons light up and the sticks move as you use
    /// them, triggers fill as you squeeze, and a legend lists what each input
    /// does. A small crosshair marks where a bumper-held hand reaches. The
    /// top line shows what your gorilla is doing (Walk, Backpedal, Strafe,
    /// Circle strafe, Jump...) with a needle for the direction, and a ring
    /// round A fills while you charge a jump.
    /// No console logo: the guide button is a plain silver ring.
    /// </summary>
    internal sealed class ControllerOverlay : MonoBehaviour
    {
        // Layout in overlay units (top-left origin); the body texture fills Body.
        private const float OW = 820f, OH = 280f;
        private const float BodyY = 34f, BodyW = 320f, BodyH = 230f;

        private static readonly Color FaceA = new Color(0.33f, 0.76f, 0.24f, 1f);
        private static readonly Color FaceB = new Color(0.88f, 0.23f, 0.22f, 1f);
        private static readonly Color FaceX = new Color(0.22f, 0.47f, 0.92f, 1f);
        private static readonly Color FaceY = new Color(0.97f, 0.78f, 0.16f, 1f);
        private static readonly Color Well = new Color(0.20f, 0.21f, 0.23f, 1f);
        private static readonly Color KnobCol = new Color(0.32f, 0.33f, 0.36f, 1f);
        private static readonly Color KnobHot = new Color(0.55f, 0.85f, 0.45f, 1f);
        private static readonly Color Part = new Color(0.78f, 0.79f, 0.81f, 1f);
        private static readonly Color PartHot = new Color(0.55f, 0.85f, 0.45f, 1f);
        private static readonly Color Panel = new Color(0.07f, 0.08f, 0.09f, 0.78f);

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

        private sealed class Button
        {
            public Image Img;
            public Color Idle, Hot;
            public RectTransform Rect;
            public Vector2 Size;
            public System.Func<Gamepad, bool> Read;
        }
        private readonly List<Button> _buttons = new List<Button>();
        private RectTransform _leftKnob, _rightKnob;
        private Image _leftKnobImg, _rightKnobImg;
        private Vector2 _leftCentre, _rightCentre;

        private float _alpha;
        private float _lastInput = -100f;
        private int _lastSignature;

        /// <summary>0 off, 1 when used (fades after a few idle seconds), 2 always.</summary>
        internal int Mode = 1;

        internal static ControllerOverlay Create()
        {
            var go = new GameObject("CascadeControllerOverlay");
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            ControllerOverlay overlay = go.AddComponent<ControllerOverlay>();
            overlay.Build();
            return overlay;
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 120;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _root = CascadeUI.Rect("Root", transform);
            _root.anchorMin = _root.anchorMax = _root.pivot = Vector2.zero;
            _root.sizeDelta = new Vector2(OW, OH);
            _root.anchoredPosition = new Vector2(28f, 24f);
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;

            // Triggers (behind the bumpers) with a fill that follows the squeeze.
            Trigger("LT", 62f, 20f, p => p.leftTrigger.ReadValue());
            Trigger("RT", 214f, 20f, p => p.rightTrigger.ReadValue());
            // Bumpers.
            AddButton("LB", 46f, 36f, 84f, 22f, CascadeSprites.Rounded(9), Part, PartHot, p => p.leftShoulder.isPressed);
            AddButton("RB", 190f, 36f, 84f, 22f, CascadeSprites.Rounded(9), Part, PartHot, p => p.rightShoulder.isPressed);

            RectTransform body = CascadeUI.TopLeft("Body", _root, 0f, BodyY, BodyW, BodyH);
            CascadeUI.Image(body, ControllerArt.Body(), Color.white, Image.Type.Simple);

            // Sticks: dark wells with knobs that move.
            _leftCentre = new Vector2(86f, BodyY + 74f);
            _rightCentre = new Vector2(204f, BodyY + 132f);
            StickWell("LSW", _leftCentre);
            StickWell("RSW", _rightCentre);
            _leftKnobImg = Knob("LS", _leftCentre, out _leftKnob);
            _rightKnobImg = Knob("RS", _rightCentre, out _rightKnob);

            // D-pad.
            Vector2 d = new Vector2(118f, BodyY + 132f);
            RectTransform dBase = CascadeUI.TopLeft("DPad", _root, d.x - 22f, d.y - 22f, 44f, 44f);
            CascadeUI.Image(dBase, CascadeSprites.Circle(), Well, Image.Type.Simple);
            AddButton("DU", d.x - 6f, d.y - 19f, 12f, 15f, CascadeSprites.Rounded(3), Part, PartHot, p => p.dpad.up.isPressed);
            AddButton("DD", d.x - 6f, d.y + 4f, 12f, 15f, CascadeSprites.Rounded(3), Part, PartHot, p => p.dpad.down.isPressed);
            AddButton("DL", d.x - 19f, d.y - 6f, 15f, 12f, CascadeSprites.Rounded(3), Part, PartHot, p => p.dpad.left.isPressed);
            AddButton("DR", d.x + 4f, d.y - 6f, 15f, 12f, CascadeSprites.Rounded(3), Part, PartHot, p => p.dpad.right.isPressed);

            // Guide (plain ring, no logo), Back and Start.
            RectTransform guide = CascadeUI.TopLeft("Guide", _root, 160f - 17f, BodyY + 66f - 17f, 34f, 34f);
            CascadeUI.Image(guide, CascadeSprites.Circle(), new Color(0.70f, 0.72f, 0.75f, 1f), Image.Type.Simple);
            RectTransform ring = CascadeUI.TopLeft("GuideR", _root, 160f - 17f, BodyY + 66f - 17f, 34f, 34f);
            CascadeUI.Image(ring, CascadeSprites.CircleRing(3f), new Color(0.50f, 0.78f, 0.42f, 1f), Image.Type.Simple);
            AddButton("Back", 124f, BodyY + 72f, 16f, 11f, CascadeSprites.Rounded(5), Well, PartHot, p => p.selectButton.isPressed);
            AddButton("Start", 180f, BodyY + 72f, 16f, 11f, CascadeSprites.Rounded(5), Well, PartHot, p => p.startButton.isPressed);

            // Face buttons.
            Vector2 f = new Vector2(236f, BodyY + 74f);
            Face("Y", f + new Vector2(0f, -22f), FaceY, p => p.buttonNorth.isPressed);
            Face("X", f + new Vector2(-22f, 0f), FaceX, p => p.buttonWest.isPressed);
            Face("B", f + new Vector2(22f, 0f), FaceB, p => p.buttonEast.isPressed);
            Face("A", f + new Vector2(0f, 22f), FaceA, p => p.buttonSouth.isPressed);
            // Jump charge: a ring round A that fills while you hold it.
            Vector2 a = f + new Vector2(0f, 22f);
            RectTransform ringA = CascadeUI.TopLeft("ACharge", _root, a.x - 16f, a.y - 16f, 32f, 32f);
            _chargeRing = CascadeUI.Image(ringA, CascadeSprites.CircleRing(3f), new Color(0.62f, 0.95f, 0.45f, 1f), Image.Type.Filled);
            _chargeRing.fillMethod = Image.FillMethod.Radial360;
            _chargeRing.fillOrigin = (int)Image.Origin360.Top;
            _chargeRing.fillClockwise = true;
            _chargeRing.fillAmount = 0f;
            _chargeRing.raycastTarget = false;

            // Legend.
            RectTransform panel = CascadeUI.TopLeft("Legend", _root, 344f, 22f, OW - 344f, OH - 22f);
            CascadeUI.Image(panel, CascadeSprites.Rounded(14), Panel);
            _status = CascadeUI.Label(_root, "Status", "", 19f, new Color(0.62f, 0.90f, 0.52f, 1f), 364f, 32f, 230f, 30f, TextAlignmentOptions.MidlineLeft, true);
            _status.textWrappingMode = TextWrappingModes.NoWrap;
            _status.overflowMode = TextOverflowModes.Ellipsis;

            // What the gorilla is doing, with a needle for the direction it moves.
            _gait = CascadeUI.Label(_root, "Gait", "", 18f, new Color(0.95f, 0.95f, 0.97f, 1f), 600f, 32f, 168f, 30f, TextAlignmentOptions.MidlineRight, true);
            _gait.textWrappingMode = TextWrappingModes.NoWrap;
            _gait.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform compass = CascadeUI.TopLeft("Compass", _root, OW - 46f, 33f, 28f, 28f);
            CascadeUI.Image(compass, CascadeSprites.Circle(), Well, Image.Type.Simple);
            RectTransform compassRing = CascadeUI.TopLeft("CompassR", _root, OW - 46f, 33f, 28f, 28f);
            CascadeUI.Image(compassRing, CascadeSprites.CircleRing(1.5f), new Color(0.55f, 0.57f, 0.60f, 1f), Image.Type.Simple);
            _needle = CascadeUI.Rect("Needle", compass);
            _needle.anchorMin = _needle.anchorMax = new Vector2(0.5f, 0.5f);
            _needle.pivot = new Vector2(0.5f, 0f);
            _needle.sizeDelta = new Vector2(4f, 12f);
            _needle.anchoredPosition = Vector2.zero;
            _needleImg = CascadeUI.Image(_needle, CascadeSprites.Rounded(2), PartHot);
            RectTransform hub = CascadeUI.Rect("Hub", compass);
            hub.anchorMin = hub.anchorMax = hub.pivot = new Vector2(0.5f, 0.5f);
            hub.sizeDelta = new Vector2(6f, 6f);
            hub.anchoredPosition = Vector2.zero;
            CascadeUI.Image(hub, CascadeSprites.Circle(), new Color(0.9f, 0.9f, 0.92f, 1f), Image.Type.Simple);
            string[] lines =
            {
                "<b>LS</b>  Move  ·  click to run",
                "<b>RS</b>  Look around",
                "<b>A</b>  Jump (hold = higher)   <b>B</b>  Down (fly)",
                "<b>LB / RB</b>  Hold left / right hand out",
                "<b>LT / RT</b>  Grip / trigger  ·  <b>D-pad</b> reach",
                "<b>BACK</b>  Menu  ·  in menus: LS cursor, A click, B back, RS scroll",
            };
            for (int i = 0; i < lines.Length; i++)
            {
                TextMeshProUGUI t = CascadeUI.Label(_root, "L" + i, lines[i], 17f, new Color(0.92f, 0.93f, 0.95f, 1f), 364f, 66f + i * 32f, OW - 384f, 30f, TextAlignmentOptions.MidlineLeft);
                t.richText = true;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Ellipsis;
                _legend.Add(t);
            }

            // Crosshair at the screen centre (bumper-held hands reach there).
            _crosshair = CascadeUI.Rect("Crosshair", transform);
            _crosshair.anchorMin = _crosshair.anchorMax = _crosshair.pivot = new Vector2(0.5f, 0.5f);
            _crosshair.sizeDelta = new Vector2(14f, 14f);
            _crosshair.anchoredPosition = Vector2.zero;
            CascadeUI.Image(_crosshair, CascadeSprites.CircleRing(2.5f), new Color(1f, 1f, 1f, 0.9f), Image.Type.Simple);
            _crosshair.gameObject.SetActive(false);
        }

        private void Trigger(string name, float x, float y, System.Func<Gamepad, float> read)
        {
            RectTransform back = CascadeUI.TopLeft(name, _root, x, y, 44f, 18f);
            CascadeUI.Image(back, CascadeSprites.Rounded(6), new Color(0.55f, 0.56f, 0.59f, 1f));
            RectTransform fill = CascadeUI.TopLeft(name + "F", _root, x, y, 0f, 18f);
            CascadeUI.Image(fill, CascadeSprites.Rounded(6), PartHot);
            _triggers.Add(new KeyValuePair<RectTransform, System.Func<Gamepad, float>>(fill, read));
        }
        private readonly List<KeyValuePair<RectTransform, System.Func<Gamepad, float>>> _triggers = new List<KeyValuePair<RectTransform, System.Func<Gamepad, float>>>();

        private void StickWell(string name, Vector2 c)
        {
            RectTransform w = CascadeUI.TopLeft(name, _root, c.x - 25f, c.y - 25f, 50f, 50f);
            CascadeUI.Image(w, CascadeSprites.Circle(), Well, Image.Type.Simple);
        }

        private Image Knob(string name, Vector2 c, out RectTransform rect)
        {
            rect = CascadeUI.TopLeft(name, _root, c.x - 16f, c.y - 16f, 32f, 32f);
            return CascadeUI.Image(rect, CascadeSprites.Circle(), KnobCol, Image.Type.Simple);
        }

        private void Face(string letter, Vector2 c, Color colour, System.Func<Gamepad, bool> read)
        {
            Color idle = Color.Lerp(colour, new Color(0.25f, 0.25f, 0.27f, 1f), 0.25f);
            Color hot = Color.Lerp(colour, Color.white, 0.35f);
            AddButton(letter, c.x - 11f, c.y - 11f, 22f, 22f, CascadeSprites.Circle(), idle, hot, read, Image.Type.Simple);
            TextMeshProUGUI t = CascadeUI.Label(_root, letter + "T", letter, 14f, Color.white, c.x - 11f, c.y - 11f, 22f, 22f, TextAlignmentOptions.Center, true);
            t.raycastTarget = false;
        }

        private void AddButton(string name, float x, float y, float w, float h, Sprite sprite, Color idle, Color hot,
            System.Func<Gamepad, bool> read, Image.Type type = Image.Type.Sliced)
        {
            RectTransform r = CascadeUI.TopLeft(name, _root, x, y, w, h);
            Image img = CascadeUI.Image(r, sprite, idle, type);
            _buttons.Add(new Button { Img = img, Idle = idle, Hot = hot, Rect = r, Size = new Vector2(w, h), Read = read });
        }

        /// <summary>Called every frame by Controller Play.</summary>
        internal void Tick(Gamepad pad, bool showCrosshair)
        {
            bool connected = pad != null;
            _status.text = connected ? "Controller: " + Name(pad) : "No controller: plug in an Xbox controller";
            _status.color = connected ? new Color(0.62f, 0.90f, 0.52f, 1f) : new Color(1f, 0.62f, 0.45f, 1f);

            int signature = 0;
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
                    if (on) signature = signature * 31 + b.Img.GetInstanceID();
                }
                foreach (var t in _triggers)
                {
                    float v = 0f;
                    try { v = Mathf.Clamp01(t.Value(pad)); } catch { }
                    t.Key.sizeDelta = new Vector2(44f * v, 18f);
                    if (v > 0.1f) signature += 7;
                }
                if (ls.sqrMagnitude > 0.04f || rs.sqrMagnitude > 0.04f) signature += 13;
            }
            // Movement readout from Walk Sim.
            string gait = WalkSimMod.Gait ?? "";
            if (_gait.text != gait) _gait.text = gait;
            float angle = WalkSimMod.MoveAngle;
            bool moving = !float.IsNaN(angle);
            if (_needle.gameObject.activeSelf != moving) _needle.gameObject.SetActive(moving);
            if (moving) _needle.localRotation = Quaternion.Euler(0f, 0f, -angle);
            float charge = WalkSimMod.JumpCharge;
            _chargeRing.fillAmount = charge > 0f ? charge : 0f;
            _needleImg.color = charge >= 0f ? FaceY : PartHot;
            if (charge >= 0f) _lastInput = Time.unscaledTime;

            PlaceKnob(_leftKnob, _leftKnobImg, _leftCentre, ls, connected && pad.leftStickButton.isPressed);
            PlaceKnob(_rightKnob, _rightKnobImg, _rightCentre, rs, connected && pad.rightStickButton.isPressed);

            if (signature != 0 && signature != _lastSignature) _lastInput = Time.unscaledTime;
            if (signature != 0) _lastInput = Time.unscaledTime;
            _lastSignature = signature;

            // Visibility: Always, or When used (fades after 5 s without input; shown while no pad is found).
            float target;
            if (Mode <= 0) target = 0f;
            else if (Mode >= 2) target = 1f;
            else target = !connected || Time.unscaledTime - _lastInput < 5f ? 1f : 0f;
            // Hidden in VR: a headset player doesn't need it.
            if (CascadeMenuBehaviour.IsVrActive()) target = 0f;
            _alpha = Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime * (target > _alpha ? 6f : 1.5f));
            _group.alpha = _alpha;

            bool cross = showCrosshair && !CascadeMenuBehaviour.IsVrActive();
            if (_crosshair.gameObject.activeSelf != cross) _crosshair.gameObject.SetActive(cross);
        }

        internal void ShowNow() { _lastInput = Time.unscaledTime; }

        /// <summary>The legend follows the current button layout (VR Simulation's can be changed).</summary>
        internal void SetLegend(string[] lines)
        {
            if (lines == null) return;
            for (int i = 0; i < _legend.Count; i++)
            {
                string text = i < lines.Length ? lines[i] : "";
                if (_legend[i].text != text) _legend[i].text = text;
            }
        }

        private static void PlaceKnob(RectTransform knob, Image img, Vector2 centre, Vector2 stick, bool clicked)
        {
            Vector2 p = centre + new Vector2(stick.x, -stick.y) * 10f;
            knob.anchoredPosition = new Vector2(p.x - 16f, -(p.y - 16f));
            img.color = clicked ? KnobHot : KnobCol;
        }

        private static string Name(Gamepad pad)
        {
            string n = pad.displayName;
            if (string.IsNullOrEmpty(n)) n = pad.name;
            return string.IsNullOrEmpty(n) ? "connected" : n;
        }
    }

    /// <summary>The pad's body, painted once from distance shapes (body + two grips, outlined).</summary>
    internal static class ControllerArt
    {
        private static Sprite _body;

        internal static Sprite Body()
        {
            if (_body != null) return _body;
            const int tw = 640, th = 460;   // 2x the 320 x 230 overlay units
            var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[tw * th];
            Color top = new Color(0.96f, 0.96f, 0.97f, 1f);
            Color bottom = new Color(0.80f, 0.81f, 0.83f, 1f);
            Color edge = new Color(0.42f, 0.44f, 0.47f, 1f);
            for (int y = 0; y < th; y++)
            {
                for (int x = 0; x < tw; x++)
                {
                    // body units, y down
                    var p = new Vector2((x + 0.5f) * 0.5f, 230f - (y + 0.5f) * 0.5f);
                    float d = Sdf(p);
                    float a = Mathf.Clamp01(0.5f - d * 2f);
                    if (a <= 0f) continue;
                    float shade = Mathf.Clamp01(p.y / 220f);
                    Color c = Color.Lerp(top, bottom, shade * shade);
                    float rim = Mathf.Clamp01((d + 3.2f) * 0.8f);   // dark outline at the edge
                    c = Color.Lerp(c, edge, rim);
                    c.a = a;
                    px[y * tw + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _body = Sprite.Create(tex, new Rect(0, 0, tw, th), new Vector2(0.5f, 0.5f), 100f);
            _body.hideFlags = HideFlags.HideAndDontSave;
            return _body;
        }

        private static float Sdf(Vector2 p)
        {
            float top = Box(p, new Vector2(160f, 76f), new Vector2(140f, 56f), 48f);
            float left = Capsule(p, new Vector2(84f, 104f), new Vector2(56f, 186f), 44f);
            float right = Capsule(p, new Vector2(236f, 104f), new Vector2(264f, 186f), 44f);
            return SmoothMin(SmoothMin(top, left, 28f), right, 28f);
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
