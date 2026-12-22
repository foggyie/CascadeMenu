using System;
using System.Collections.Generic;
using NonsenseMenu.Menu;
using ImGuiNET;
using UnityEngine;
using UnityEngine.InputSystem;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// The VR keyboard: its own floating panel (not part of the menu), typed
    /// on with both hands at once. Each hand has its own laser; pull either
    /// trigger on a key to type it. Grip the keyboard to move it; it then stays
    /// at that spot relative to you. While a hand points at the keyboard the
    /// menu ignores that hand, so typing never clicks the menu behind it.
    /// </summary>
    internal sealed partial class ImGuiHost
    {
        private const int KbWidth = 1280;
        private const int KbHeight = 560;
        private const float KbWidthMeters = 0.62f;
        private const float KbPad = 22f;
        private const float KbTop = 100f;

        private sealed class KbKey
        {
            public string Label;
            public string Value;
            public bool Special;
            public Rect Box;  // drawn, in panel pixels (top-left origin)
            public Rect Hit;  // hit area: the box plus half the gap, so there are no dead spots
        }

        private sealed class KbHand
        {
            public bool Left;
            public bool HasSmooth;
            public Vector3 Origin;
            public Vector3 Direction;
            public bool Down;
            public bool Hit;
            public Vector2 Pixel;
            public int Hover = -1;
            public bool Captured;
            public bool Grabbing;
            public int RepeatKey = -1;
            public float RepeatAt;
            public LineRenderer Laser;
        }

        private IntPtr _kbContext;
        private ImGuiRenderer _kbRenderer;
        private GameObject _kbQuad;
        private Material _kbMaterial;
        private Mesh _kbMesh;
        private bool _kbMeshFlipped;
        private bool _kbFailed;
        private bool _kbShown;
        private bool _kbHoldsMenu;
        // Where the keyboard sits relative to the player (kept while you move).
        private bool _kbHasPose;
        private Vector3 _kbLocalPosition;
        private Quaternion _kbLocalRotation = Quaternion.identity;
        private Vector3 _kbGrabPosition;
        private Quaternion _kbGrabRotation;
        private readonly List<KbKey> _kbKeys = new List<KbKey>();
        private float[] _kbFlash = new float[0];
        private readonly KbHand[] _kbHands = { new KbHand { Left = true }, new KbHand { Left = false } };

        /// <summary>False only if the separate keyboard could not start (the menu then shows its own).</summary>
        internal bool SeparateKeyboard
        {
            get { return !_kbFailed; }
        }

        private static Transform KbAnchor
        {
            get { return GorillaLocomotion.GTPlayer.Instance != null ? GorillaLocomotion.GTPlayer.Instance.transform : null; }
        }

        // -----------------------------------------------------------------
        // Layout
        // -----------------------------------------------------------------
        private void BuildKeyLayout()
        {
            if (_kbKeys.Count > 0) return;
            var rows = new[]
            {
                new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "Back:1.5" },
                new[] { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "-" },
                new[] { "a", "s", "d", "f", "g", "h", "j", "k", "l", "Enter:2" },
                new[] { "Shift:1.75", "z", "x", "c", "v", "b", "n", "m", ".", "_" },
                new[] { "@", "#", "Space:5", "Clear:1.75", "Close:1.75" }
            };
            const float gap = 8f;
            float unit = (KbWidth - KbPad * 2f) / 11.5f;
            float rowH = (KbHeight - KbTop - KbPad) / rows.Length;
            for (int r = 0; r < rows.Length; r++)
            {
                float total = 0f;
                foreach (string spec in rows[r]) total += KeyUnits(spec) * unit;
                float x = (KbWidth - total) * 0.5f;
                float y = KbTop + r * rowH;
                foreach (string spec in rows[r])
                {
                    float w = KeyUnits(spec) * unit;
                    int colon = spec.IndexOf(':');
                    string name = colon > 0 ? spec.Substring(0, colon) : spec;
                    _kbKeys.Add(new KbKey
                    {
                        Label = name,
                        Value = name,
                        Special = name.Length > 1,
                        Box = new Rect(x + gap * 0.5f, y + gap * 0.5f, w - gap, rowH - gap),
                        Hit = new Rect(x, y, w, rowH)
                    });
                    x += w;
                }
            }
            _kbFlash = new float[_kbKeys.Count];
        }

        private static float KeyUnits(string spec)
        {
            int colon = spec.IndexOf(':');
            if (colon < 0) return 1f;
            float units;
            return float.TryParse(spec.Substring(colon + 1), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out units) ? units : 1f;
        }

        private int KeyAt(Vector2 pixel)
        {
            for (int i = 0; i < _kbKeys.Count; i++)
            {
                if (_kbKeys[i].Hit.Contains(pixel)) return i;
            }
            return -1;
        }

        // -----------------------------------------------------------------
        // Setup
        // -----------------------------------------------------------------
        private bool EnsureKeyboard()
        {
            if (_kbFailed) return false;
            if (_kbContext != IntPtr.Zero) return true;
            try
            {
                ImGui.SetCurrentContext(_context);
                ImFontAtlasPtr shared = ImGui.GetIO().Fonts;
                _kbContext = ImGui.CreateContext(shared);
                ImGui.SetCurrentContext(_kbContext);
                ImGuiIOPtr io = ImGui.GetIO();
                unsafe
                {
                    io.NativePtr->IniFilename = null;
                    io.NativePtr->LogFilename = null;
                }
                io.ConfigErrorRecovery = true;
                io.ConfigErrorRecoveryEnableAssert = false;
                io.ConfigErrorRecoveryEnableDebugLog = false;
                io.ConfigErrorRecoveryEnableTooltip = true;
                io.ConfigDebugHighlightIdConflicts = false;
                io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
                io.ConfigFlags |= ImGuiConfigFlags.NoMouseCursorChange | ImGuiConfigFlags.NoMouse;

                _kbRenderer = new ImGuiRenderer();
                if (!_kbRenderer.Ok) throw new InvalidOperationException("renderer not ready");
                _kbRenderer.ShareFontFrom(_renderer);

                _kbQuad = new GameObject("NonsenseImGuiKeyboard");
                if (Plugin.Root != null) _kbQuad.transform.SetParent(Plugin.Root.transform, false);
                _kbQuad.AddComponent<MeshFilter>();
                var mr = _kbQuad.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _kbMaterial = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3101 };
                mr.sharedMaterial = _kbMaterial;
                _kbMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "Nonsense Keyboard" };
                _kbQuad.GetComponent<MeshFilter>().sharedMesh = _kbMesh;
                _kbMeshFlipped = Flipped();
                FillQuad(_kbMesh, _kbMeshFlipped);
                _kbQuad.SetActive(false);
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("VR keyboard failed to start (using the in-menu one): " + exception);
                _kbFailed = true;
                return false;
            }
            finally
            {
                ImGui.SetCurrentContext(_context);
            }
        }

        // -----------------------------------------------------------------
        // Input (before the menu reads its pointer)
        // -----------------------------------------------------------------
        private void KeyboardInput()
        {
            if (_view == null || !_view.KeyboardOpen || !EnsureKeyboard())
            {
                HideKeyboard();
                return;
            }
            BuildKeyLayout();
            if (!_kbShown)
            {
                _kbShown = true;
                _kbQuad.SetActive(true);
                PlaceKeyboard();
            }
            else
            {
                FollowKeyboardAnchor();
            }

            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            bool vr = NonsenseMenuBehaviour.IsVrActive();
            for (int i = 0; i < _kbHands.Length; i++)
            {
                if (!_view.KeyboardOpen) break; // Enter / Close from the other hand
                UpdateKeyboardHand(_kbHands[i], vr, dt);
            }
            for (int i = 0; i < _kbFlash.Length; i++) _kbFlash[i] = Mathf.Max(0f, _kbFlash[i] - dt * 5f);
        }

        private void UpdateKeyboardHand(KbHand hand, bool vr, float dt)
        {
            Transform t = null;
            bool click, grip = false;
            Vector3 origin, direction;
            if (vr)
            {
                if (GorillaTagger.Instance == null) return;
                t = hand.Left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
                if (t == null) return;
                Vector3 rawOrigin = t.position + t.forward * 0.04f;
                Vector3 rawDirection = t.forward;
                float k = 1f - Mathf.Exp(-24f * dt);
                if (!hand.HasSmooth)
                {
                    hand.Origin = rawOrigin;
                    hand.Direction = rawDirection;
                    hand.HasSmooth = true;
                }
                hand.Origin = Vector3.Lerp(hand.Origin, rawOrigin, k);
                hand.Direction = Vector3.Slerp(hand.Direction, rawDirection, k).normalized;
                origin = hand.Origin;
                direction = hand.Direction;

                ControllerInputPoller poller = ControllerInputPoller.instance;
                float trigger = poller != null ? (hand.Left ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) : 0f;
                bool held = VrInput.Held(hand.Left ? VrButton.LeftTrigger : VrButton.RightTrigger);
                // A little hysteresis: quick taps register, half-pulls don't stutter.
                click = held || trigger > (hand.Down ? 0.35f : 0.6f);
                grip = poller != null && (hand.Left ? poller.leftControllerGripFloat : poller.rightControllerGripFloat) > 0.5f;
                grip |= VrInput.Held(hand.Left ? VrButton.LeftGrip : VrButton.RightGrip);
            }
            else
            {
                // Flat screen in world mode: the mouse is one pointer (the right slot).
                Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
                Mouse mouse = Mouse.current;
                if (hand.Left || camera == null || mouse == null)
                {
                    hand.Hit = false;
                    hand.Hover = -1;
                    if (hand.Laser != null) hand.Laser.enabled = false;
                    return;
                }
                Ray ray = camera.ScreenPointToRay(mouse.position.ReadValue());
                origin = ray.origin;
                direction = ray.direction;
                click = mouse.leftButton.isPressed;
            }

            Transform kb = _kbQuad.transform;
            Vector3 hitWorld;
            Vector2 pixel;
            hand.Hit = RayToPanel(kb, origin, direction, KbWidth, KbHeight, out hitWorld, out pixel);
            hand.Pixel = pixel;
            hand.Hover = hand.Hit ? KeyAt(pixel) : -1;

            // Grip the keyboard to move it.
            KbHand other = _kbHands[hand.Left ? 1 : 0];
            if (t != null)
            {
                if (grip && !hand.Grabbing && !other.Grabbing && hand.Hit)
                {
                    hand.Grabbing = true;
                    _kbGrabPosition = t.InverseTransformPoint(kb.position);
                    _kbGrabRotation = Quaternion.Inverse(t.rotation) * kb.rotation;
                    Buzz(hand.Left, 0.25f, 0.04f);
                }
                else if (!grip && hand.Grabbing)
                {
                    hand.Grabbing = false;
                    StoreKeyboardPose(true);
                }
                if (hand.Grabbing)
                {
                    kb.SetPositionAndRotation(t.TransformPoint(_kbGrabPosition), t.rotation * _kbGrabRotation);
                    hand.Hit = RayToPanel(kb, origin, direction, KbWidth, KbHeight, out hitWorld, out pixel);
                    hand.Hover = -1;
                }
            }

            // Typing: each hand on its own, on the press (not the release), so
            // two hands can alternate as fast as you can pull.
            bool pressedNow = click && !hand.Down;
            hand.Down = click;
            float now = Time.unscaledTime;
            if (pressedNow)
            {
                hand.Captured = hand.Hit;
                hand.RepeatKey = -1;
                if (hand.Hit && hand.Hover >= 0 && !hand.Grabbing)
                {
                    int key = hand.Hover;
                    PressKey(key, hand.Left);
                    if (_kbKeys[key].Value == "Back")
                    {
                        hand.RepeatKey = key;
                        hand.RepeatAt = now + 0.45f;
                    }
                }
            }
            if (!click)
            {
                hand.Captured = false;
                hand.RepeatKey = -1;
            }
            else if (hand.RepeatKey >= 0)
            {
                // Hold Back to keep deleting.
                if (hand.Hover != hand.RepeatKey) hand.RepeatKey = -1;
                else if (now >= hand.RepeatAt)
                {
                    PressKey(hand.RepeatKey, hand.Left);
                    hand.RepeatAt = now + 0.07f;
                }
            }

            if (!vr) return;
            // Lasers: a hand on the keyboard shows its own beam; the menu's pointer
            // hand keeps the menu's beam while it is off the keyboard.
            bool menuPointer = hand.Left == PointWithLeft;
            if (hand.Hit || hand.Grabbing)
            {
                PaintLaser(ref hand.Laser, origin, hitWorld, true, click || hand.Grabbing);
            }
            else if (!menuPointer)
            {
                PaintLaser(ref hand.Laser, origin, origin + direction * 0.35f * PlayerScale, false, false);
            }
            else if (hand.Laser != null)
            {
                hand.Laser.enabled = false;
            }
        }

        private void PressKey(int index, bool left)
        {
            if (index < 0 || index >= _kbKeys.Count) return;
            _kbFlash[index] = 1f;
            Buzz(left, 0.3f, 0.025f);
            _view.KeyboardKey(_kbKeys[index].Value);
        }

        private static void Buzz(bool left, float strength, float duration)
        {
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(left, strength, duration);
        }

        /// <summary>
        /// The menu's pointer is the keyboard's while that hand aims at it,
        /// holds it, or pressed on it (until the trigger is let go).
        /// </summary>
        private bool KeyboardOwns(bool left, bool click)
        {
            KbHand hand = _kbHands[left ? 0 : 1];
            bool visible = _kbQuad != null && _kbQuad.activeSelf;
            bool owns = visible && (hand.Hit || hand.Captured || hand.Grabbing);
            if (owns && click) _kbHoldsMenu = true;
            if (!click) _kbHoldsMenu = false;
            return owns || _kbHoldsMenu;
        }

        // -----------------------------------------------------------------
        // Placement
        // -----------------------------------------------------------------
        private void PlaceKeyboard()
        {
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null) return;
            float scale = PlayerScale;
            float width = KbWidthMeters * scale;
            float height = width * KbHeight / KbWidth;
            Transform kb = _kbQuad.transform;
            kb.localScale = new Vector3(width, height, 1f);

            Transform anchor = KbAnchor;
            if (_kbHasPose && anchor != null)
            {
                FollowKeyboardAnchor();
                return;
            }

            Vector3 head = camera.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = camera.transform.forward;
            forward.Normalize();

            Vector3 position;
            if (!WristMode && _panel != null && _panel.activeSelf)
            {
                // Just under the floating menu, a little closer to you.
                Transform panel = _panel.transform;
                position = panel.position - Vector3.up * (panel.lossyScale.y * 0.5f + height * 0.5f + 0.03f * scale);
                Vector3 toHead = head - position;
                toHead.y = 0f;
                if (toHead.sqrMagnitude > 0.0001f) position += toHead.normalized * (0.1f * scale);
                position.y = Mathf.Max(position.y, head.y - 0.7f * scale);
            }
            else
            {
                // Wrist menu: in front of your chest.
                position = head + forward * (0.42f * scale) - Vector3.up * (0.3f * scale);
            }
            kb.SetPositionAndRotation(position, Quaternion.LookRotation(position - head, Vector3.up));
            StoreKeyboardPose(false);
        }

        /// <summary>Remembers the keyboard's spot relative to the player; moved by hand, it is kept for next time.</summary>
        private void StoreKeyboardPose(bool chosen)
        {
            Transform anchor = KbAnchor;
            if (anchor == null || _kbQuad == null) return;
            Transform kb = _kbQuad.transform;
            _kbLocalPosition = anchor.InverseTransformPoint(kb.position);
            _kbLocalRotation = Quaternion.Inverse(anchor.rotation) * kb.rotation;
            if (chosen) _kbHasPose = true;
        }

        /// <summary>Moves with you (walking, turning), so it never gets left behind.</summary>
        private void FollowKeyboardAnchor()
        {
            if (_kbHands[0].Grabbing || _kbHands[1].Grabbing) return;
            Transform anchor = KbAnchor;
            if (anchor == null) return;
            float width = KbWidthMeters * PlayerScale;
            _kbQuad.transform.localScale = new Vector3(width, width * KbHeight / KbWidth, 1f);
            _kbQuad.transform.SetPositionAndRotation(anchor.TransformPoint(_kbLocalPosition), anchor.rotation * _kbLocalRotation);
        }

        private void HideKeyboard()
        {
            _kbShown = false;
            if (_kbQuad != null && _kbQuad.activeSelf) _kbQuad.SetActive(false);
            for (int i = 0; i < _kbHands.Length; i++)
            {
                KbHand hand = _kbHands[i];
                hand.Hit = false;
                hand.Hover = -1;
                hand.RepeatKey = -1;
                if (hand.Grabbing)
                {
                    hand.Grabbing = false;
                    StoreKeyboardPose(true);
                }
                if (hand.Laser != null && hand.Laser.enabled) hand.Laser.enabled = false;
            }
        }

        // -----------------------------------------------------------------
        // Drawing (its own ImGui context and texture)
        // -----------------------------------------------------------------
        private void KeyboardRender()
        {
            if (_kbQuad == null || !_kbQuad.activeSelf || _kbRenderer == null || !_kbRenderer.Ok) return;
            ImGui.SetCurrentContext(_kbContext);
            try
            {
                ImGuiIOPtr io = ImGui.GetIO();
                io.DisplaySize = new NVec2(KbWidth, KbHeight);
                io.DisplayFramebufferScale = NVec2.One;
                io.DeltaTime = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
                ImGuiStyleBuilder.Apply(_config);
                ImGui.NewFrame();
                try
                {
                    DrawKeyboardPanel();
                }
                catch (Exception exception)
                {
                    ReportError("keyboard", exception);
                }
                ImGui.Render();
                _kbRenderer.Render(ImGui.GetDrawData(), KbWidth, KbHeight);
            }
            finally
            {
                ImGui.SetCurrentContext(_context);
            }

            bool flipped = Flipped();
            if (flipped != _kbMeshFlipped)
            {
                _kbMeshFlipped = flipped;
                FillQuad(_kbMesh, flipped);
            }
            if (_kbMaterial.mainTexture != _kbRenderer.Target) _kbMaterial.mainTexture = _kbRenderer.Target;
        }

        private void DrawKeyboardPanel()
        {
            ImDrawListPtr draw = ImGui.GetBackgroundDrawList();
            ImGuiStylePtr style = ImGui.GetStyle();
            NVec4 wb = style.Colors[(int)ImGuiCol.WindowBg];
            NVec4 fb = style.Colors[(int)ImGuiCol.FrameBg];
            NVec4 tx = style.Colors[(int)ImGuiCol.Text];
            Color accent = ImGuiStyleBuilder.Accent(_config);
            Color back = new Color(wb.X, wb.Y, wb.Z, 0.97f);
            Color frame = Color.Lerp(back, new Color(fb.X, fb.Y, fb.Z, 1f), Mathf.Max(fb.W, 0.6f));
            frame.a = 1f;
            Color special = Color.Lerp(frame, Color.black, 0.18f);
            Color text = new Color(tx.X, tx.Y, tx.Z, 1f);
            Color dim = new Color(tx.X, tx.Y, tx.Z, 0.55f);
            // Dark letters on a light accent, light on a dark one.
            float lum = accent.r * 0.299f + accent.g * 0.587f + accent.b * 0.114f;
            Color onAccent = lum > 0.6f ? new Color(0.08f, 0.08f, 0.1f, 1f) : Color.white;

            draw.AddRectFilled(NVec2.Zero, new NVec2(KbWidth, KbHeight), ImGuiStyleBuilder.U32(back), 30f);
            draw.AddRect(new NVec2(1.5f, 1.5f), new NVec2(KbWidth - 1.5f, KbHeight - 1.5f),
                ImGuiStyleBuilder.U32(new Color(accent.r, accent.g, accent.b, 0.55f)), 30f, ImDrawFlags.None, 3f);

            ImFontPtr bold = KbBoldFont();
            ImFontPtr body = FontBody.NativePtrIsValid() ? FontBody : bold;

            // What you are typing.
            var barMin = new NVec2(KbPad, 18f);
            var barMax = new NVec2(KbWidth - KbPad, KbTop - 14f);
            draw.AddRectFilled(barMin, barMax, ImGuiStyleBuilder.U32(frame), 16f);
            float barH = barMax.Y - barMin.Y;
            string label = _view.KeyboardLabel + ":";
            float labelSize = 28f;
            float labelW = TextWidth(body, labelSize, label);
            draw.AddText(body, labelSize, new NVec2(barMin.X + 20f, barMin.Y + (barH - labelSize) * 0.5f), ImGuiStyleBuilder.U32(dim), label);
            float textSize = 34f;
            float textX = barMin.X + 20f + labelW + 14f;
            float room = barMax.X - 24f - textX;
            string typed = _view.KeyboardText ?? string.Empty;
            while (typed.Length > 0 && TextWidth(bold, textSize, typed) > room - 20f) typed = typed.Substring(1);
            draw.AddText(bold, textSize, new NVec2(textX, barMin.Y + (barH - textSize) * 0.5f), ImGuiStyleBuilder.U32(text), typed);
            if (Time.unscaledTime % 1f < 0.55f)
            {
                float cx = textX + TextWidth(bold, textSize, typed) + 3f;
                draw.AddRectFilled(new NVec2(cx, barMin.Y + barH * 0.22f), new NVec2(cx + 3f, barMax.Y - barH * 0.22f),
                    ImGuiStyleBuilder.U32(accent));
            }

            // Keys.
            bool shift = _view.KeyboardShift;
            for (int i = 0; i < _kbKeys.Count; i++)
            {
                KbKey key = _kbKeys[i];
                bool isEnter = key.Value == "Enter";
                bool lit = isEnter || (key.Value == "Shift" && shift);
                Color fill = lit ? accent : key.Special ? special : frame;
                bool hovered = _kbHands[0].Hover == i || _kbHands[1].Hover == i;
                if (hovered) fill = Color.Lerp(fill, Color.white, 0.16f);
                float flash = i < _kbFlash.Length ? _kbFlash[i] : 0f;
                if (flash > 0f) fill = Color.Lerp(fill, accent, flash * 0.85f);
                var min = new NVec2(key.Box.xMin, key.Box.yMin);
                var max = new NVec2(key.Box.xMax, key.Box.yMax);
                // Pressed keys sink a little.
                float sink = flash * 3f;
                min.Y += sink;
                max.Y += sink;
                draw.AddRectFilled(min, max, ImGuiStyleBuilder.U32(fill), 12f);
                if (hovered)
                {
                    draw.AddRect(min, max, ImGuiStyleBuilder.U32(new Color(accent.r, accent.g, accent.b, 0.95f)), 12f, ImDrawFlags.None, 3f);
                }

                string shown = key.Label;
                if (!key.Special && shift && char.IsLetter(shown[0])) shown = shown.ToUpperInvariant();
                ImFontPtr font = key.Special ? body : bold;
                float size = key.Special ? 28f : 38f;
                float w = TextWidth(font, size, shown);
                Color ink = lit || flash > 0.5f ? onAccent : key.Special ? dim : text;
                if (key.Special && !lit) ink = Color.Lerp(dim, text, 0.4f);
                draw.AddText(font, size, new NVec2((min.X + max.X - w) * 0.5f, (min.Y + max.Y - size) * 0.5f),
                    ImGuiStyleBuilder.U32(ink), shown);
            }

            // Where each hand points.
            for (int h = 0; h < _kbHands.Length; h++)
            {
                KbHand hand = _kbHands[h];
                if (!hand.Hit || hand.Grabbing) continue;
                var at = new NVec2(hand.Pixel.x, hand.Pixel.y);
                Color dot = hand.Left ? accent : Color.white;
                draw.AddCircleFilled(at, hand.Down ? 7f : 10f, ImGuiStyleBuilder.U32(new Color(dot.r, dot.g, dot.b, 0.9f)), 20);
                draw.AddCircle(at, hand.Down ? 9f : 12f, ImGuiStyleBuilder.U32(new Color(0f, 0f, 0f, 0.5f)), 20, 2f);
            }
        }

        private ImFontPtr KbBoldFont()
        {
            if (FontBold.NativePtrIsValid()) return FontBold;
            return ImGui.GetFont();
        }

        private static float TextWidth(ImFontPtr font, float size, string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            ImGui.PushFont(font);
            float width = ImGui.CalcTextSize(text).X * size / Mathf.Max(1f, ImGui.GetFontSize());
            ImGui.PopFont();
            return width;
        }

        // -----------------------------------------------------------------
        // Lasers
        // -----------------------------------------------------------------
        private void PaintLaser(ref LineRenderer laser, Vector3 from, Vector3 to, bool hit, bool pressed)
        {
            if (laser == null)
            {
                var go = new GameObject("NonsenseImGuiLaser");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                laser = go.AddComponent<LineRenderer>();
                laser.positionCount = 2;
                laser.useWorldSpace = true;
                laser.numCapVertices = 4;
                laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                laser.receiveShadows = false;
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                laser.sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            Color accent = ImGuiStyleBuilder.Accent(_config);
            Color start = hit ? accent : new Color(1f, 1f, 1f, 0.35f);
            if (pressed && hit) start = Color.white;
            laser.enabled = true;
            laser.SetPosition(0, from);
            laser.SetPosition(1, to);
            laser.startColor = start;
            laser.endColor = new Color(start.r, start.g, start.b, hit ? 0.9f : 0f);
            float width = 0.004f * PlayerScale;
            laser.startWidth = width;
            laser.endWidth = width * (hit ? 1.6f : 0.5f);
        }

        private void DestroyKeyboard()
        {
            for (int i = 0; i < _kbHands.Length; i++)
            {
                if (_kbHands[i].Laser != null) Destroy(_kbHands[i].Laser.gameObject);
            }
            if (_kbRenderer != null) _kbRenderer.Dispose();
            if (_kbQuad != null) Destroy(_kbQuad);
            if (_kbMaterial != null) Destroy(_kbMaterial);
            if (_kbMesh != null) Destroy(_kbMesh);
            if (_kbContext != IntPtr.Zero)
            {
                ImGui.DestroyContext(_kbContext);
                _kbContext = IntPtr.Zero;
            }
        }
    }
}
