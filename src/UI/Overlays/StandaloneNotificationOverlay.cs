using System.Collections.Generic;
using NonsenseMenu.Menu;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// Nonsense's one notification system, for every menu style. On a PC the
    /// cards are drawn straight on the screen (always visible, whatever camera
    /// the game shows). In VR they float in front of your eyes (drawn on top
    /// of walls, so they never hide inside one) or sit on your hand. Its look follows Settings → Notifications (shared
    /// with Dear ImGui and the macOS window): any of 9 spots, Card / Compact /
    /// Minimal / Glass, your colors, size, duration, icon, timer bar and
    /// slide / fade / pop animation.
    /// </summary>
    internal sealed class StandaloneNotificationOverlay : MonoBehaviour
    {
        private static StandaloneNotificationOverlay _instance;
        private readonly List<StandaloneNotificationCard> _cards = new List<StandaloneNotificationCard>();
        private RectTransform _canvasRect;
        private MenuConfig _config;
        private NonsenseTheme _theme;
        private int _lastPlace = -1;

        private const float CanvasWidth = 900f;
        private const float CanvasHeight = 520f;
        // In VR the side and corner spots sit closer to the middle of your view.
        private const float VrCanvasWidth = 620f;
        private const float VrCanvasHeight = 400f;
        private bool _vrLayout;
        private bool _screenMode;
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private static Material _onTopUi;
        private const float Margin = 14f;
        private const float Gap = 6f;

        internal void Initialize(MenuConfig config)
        {
            _instance = this;
            _config = config;
            if (NotifyStyle.Config == null) NotifyStyle.Config = config;

            // The menu owns the live theme instance. Sharing it means a toast
            // created after a live theme switch already has the new colors.
            _theme = NonsenseTheme.Active ?? NonsenseTheme.FromConfig(config);

            var canvasObject = new GameObject("NonsenseNotifications", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            DontDestroyOnLoad(canvasObject);
            _canvasRect = (RectTransform)canvasObject.transform;
            _canvasRect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
            _canvasRect.localScale = Vector3.one * 0.00072f;

            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 32000;
            _scaler = canvasObject.GetComponent<CanvasScaler>();
            _scaler.enabled = false;
            SetScreenMode(!NonsenseMenuBehaviour.IsVrActive());
        }

        /// <summary>PC: a screen overlay. VR: a world canvas placed each frame.</summary>
        private void SetScreenMode(bool screen)
        {
            if (_canvas == null) return;
            _screenMode = screen;
            if (screen)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
                _scaler.enabled = true;
                _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                _scaler.scaleFactor = ScreenScale;
                _canvasRect.localScale = Vector3.one;
                _handLayout = false;
            }
            else
            {
                _scaler.enabled = false;
                _canvas.renderMode = RenderMode.WorldSpace;
                _canvasRect.sizeDelta = new Vector2(VrCanvasWidth, VrCanvasHeight);
                _vrLayout = true;
            }
            _lastPlace = -1;
        }

        private static float ScreenScale
        {
            get { return Mathf.Clamp(Screen.height / 1080f, 0.6f, 3f) * 1.3f; }
        }

        /// <summary>UI material that draws over walls (for the VR cards).</summary>
        private static Material OnTopUi
        {
            get
            {
                if (_onTopUi != null) return _onTopUi;
                Shader shader = Shader.Find("UI/Default");
                if (shader == null) return null;
                _onTopUi = new Material(shader) { name = "NonsenseNotifyOnTop", renderQueue = 4020 };
                if (_onTopUi.HasProperty("unity_GUIZTestMode")) _onTopUi.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                return _onTopUi;
            }
        }

        private static void DrawOnTop(GameObject card)
        {
            Material ui = OnTopUi;
            foreach (Graphic g in card.GetComponentsInChildren<Graphic>(true))
            {
                var tmp = g as TMP_Text;
                if (tmp != null)
                {
                    Material m = tmp.fontMaterial;   // its own copy
                    if (m != null && m.HasProperty("unity_GUIZTestMode")) m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                    if (m != null) m.renderQueue = 4021;
                }
                else if (ui != null) g.material = ui;
            }
        }

        internal static void Notify(string title, string message)
        {
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(message)) return;
            // On a hand in VR: always the 3D cards, whatever the menu style.
            if (_instance != null && OnHand) { _instance.Show(title, message); return; }
            // Wave style: [TAG] TEXT pixel lines.
            if (NonsenseMenu.Menu.Skins.WaveNotify.Show(title, message)) return;
            // Settings → Dear ImGui → ImGui Notifications.
            if (NonsenseMenu.ImGuiMenu.ImGuiBridge.Notify(title, message)) return;
            if (_instance != null) _instance.Show(title, message);
        }

        /// <summary>VR with "On hand" set: cards stack above that hand.</summary>
        private static bool OnHand
        {
            get { return NotifyStyle.Hand != 0 && NonsenseMenuBehaviour.IsVrActive() && GorillaTagger.Instance != null; }
        }

        private bool _handLayout;
        private const float HandCanvasWidth = 470f;
        private const float HandCanvasHeight = 420f;

        private void LateUpdate()
        {
            if (_canvasRect == null) return;
            bool vrNow = NonsenseMenuBehaviour.IsVrActive();
            if (vrNow == _screenMode) SetScreenMode(!vrNow);
            if (_screenMode)
            {
                float sf = ScreenScale;
                if (!Mathf.Approximately(_scaler.scaleFactor, sf)) _scaler.scaleFactor = sf;
                if (NotifyStyle.Place != _lastPlace)
                {
                    _lastPlace = NotifyStyle.Place;
                    RefreshPositions();
                }
                if (NonsenseTheme.Active != null) _theme = NonsenseTheme.Active;
                return;
            }

            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null) return;
            if (_canvas != null) _canvas.worldCamera = camera;

            if (OnHand && PlaceOnHand(camera)) return;
            if (_handLayout)
            {
                _handLayout = false;
                _vrLayout = !NonsenseMenuBehaviour.IsVrActive(); // force the size below to reapply
                _lastPlace = -1;
            }

            // The whole canvas sits centered in your view; cards anchor to a spot on it.
            _canvasRect.position = camera.transform.position + camera.transform.forward * 0.8f;
            _canvasRect.rotation = Quaternion.LookRotation(camera.transform.forward, camera.transform.up);

            bool vr = NonsenseMenuBehaviour.IsVrActive();
            if (vr != _vrLayout)
            {
                _vrLayout = vr;
                _canvasRect.sizeDelta = vr ? new Vector2(VrCanvasWidth, VrCanvasHeight) : new Vector2(CanvasWidth, CanvasHeight);
                _lastPlace = -1;
            }
            // Small players: keep the notifications in front of the eyes, not inside a wall.
            float size = MenuAnchor.PlayerScale;
            _canvasRect.localScale = Vector3.one * (0.00072f * size);
            _canvasRect.position = camera.transform.position + camera.transform.forward * (0.8f * size);

            if (NotifyStyle.Place != _lastPlace)
            {
                _lastPlace = NotifyStyle.Place;
                RefreshPositions();
            }
            if (NonsenseTheme.Active != null) _theme = NonsenseTheme.Active;
        }

        private void Show(string title, string message)
        {
            if (_canvasRect == null) return;
            while (_cards.Count >= NotifyStyle.Max && _cards.Count > 0)
            {
                StandaloneNotificationCard oldest = _cards[0];
                _cards.RemoveAt(0);
                if (oldest != null) oldest.Dismiss();
            }

            int look = NotifyStyle.Look;
            float scale = NotifyStyle.Scale;
            bool compact = look == NotifyStyle.Compact;
            float width = (compact ? 380f : 440f) * scale;
            float height = (compact ? 38f : 64f) * scale;

            Color accent = NotifyStyle.Accent((Color)_theme.Accent);
            Color bg = NotifyStyle.Background((Color)_theme.ToastBg, accent);
            Color text = NotifyStyle.TextOn(bg, (Color)_theme.TextPrimary);
            Color dim = new Color(text.r, text.g, text.b, 0.72f);
            int radius = compact ? Mathf.RoundToInt(height * 0.5f) : 10;

            RectTransform card = NonsenseUI.Rect("Notification", _canvasRect);
            card.sizeDelta = new Vector2(width, height);
            CanvasGroup group = card.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            Image background = NonsenseUI.Panel(card, bg, radius);
            background.raycastTarget = false;
            if (look != NotifyStyle.Minimal)
            {
                RectTransform border = NonsenseUI.Rect("Border", card);
                NonsenseUI.Stretch(border);
                Color borderColor = look == NotifyStyle.Glass ? new Color(1f, 1f, 1f, 0.25f) : new Color(accent.r, accent.g, accent.b, 0.35f);
                NonsenseUI.Outline(border, borderColor, radius).raycastTarget = false;
            }
            else
            {
                RectTransform bar = NonsenseUI.Rect("AccentBar", card);
                bar.anchorMin = new Vector2(0f, 0f);
                bar.anchorMax = new Vector2(0f, 1f);
                bar.pivot = new Vector2(0f, 0.5f);
                bar.offsetMin = new Vector2(0f, 4f);
                bar.offsetMax = new Vector2(4f, -4f);
                NonsenseUI.Panel(bar, accent, 2).raycastTarget = false;
            }

            float textLeft = 14f * scale;
            if (NotifyStyle.Icon && look != NotifyStyle.Minimal)
            {
                float size = (compact ? 16f : 26f) * scale;
                RectTransform iconRect = NonsenseUI.Rect("Icon", card);
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
                iconRect.pivot = new Vector2(0f, 0.5f);
                iconRect.anchoredPosition = new Vector2(12f * scale, 0f);
                iconRect.sizeDelta = new Vector2(size, size);
                NonsenseUI.Image(iconRect, NonsenseSprites.Circle(), accent, Image.Type.Simple);
                if (!compact)
                {
                    RectTransform glyph = NonsenseUI.Center("Glyph", iconRect, 0f, 0f, 13f * scale, 13f * scale);
                    NonsenseUI.Image(glyph, NonsenseIcons.Get(NonsenseIcon.Check), Color.white, Image.Type.Simple);
                }
                textLeft = 12f * scale + size + 10f * scale;
            }

            if (compact)
            {
                RectTransform lineRect = NonsenseUI.Rect("Line", card);
                NonsenseUI.Stretch(lineRect, textLeft, 14f * scale, 0f, 0f);
                string line = "<b>" + title + "</b>" + (string.IsNullOrEmpty(message) ? string.Empty : "  <alpha=#B8>" + NonsenseUI.Truncate(message.Replace('\n', ' '), 60));
                NonsenseUI.Text(lineRect, line, 11.5f * scale, text, TextAlignmentOptions.Left);
            }
            else
            {
                RectTransform titleRect = LineRect("Title", card, textLeft, 16f, 8f * scale, 21f * scale);
                NonsenseUI.Text(titleRect, title, 12f * scale, text, TextAlignmentOptions.Left, true);
                RectTransform messageRect = LineRect("Message", card, textLeft, 16f, 28f * scale, 20f * scale);
                NonsenseUI.Text(messageRect, NonsenseUI.Truncate(message, 60), 10.5f * scale, dim, TextAlignmentOptions.Left);
            }

            RectTransform timer = null;
            if (NotifyStyle.Timer)
            {
                timer = NonsenseUI.Rect("Timer", card);
                timer.anchorMin = new Vector2(0f, 0f);
                timer.anchorMax = new Vector2(1f, 0f);
                timer.pivot = new Vector2(0f, 0f);
                float inset = compact ? height * 0.5f : 10f;
                timer.offsetMin = new Vector2(inset, 2f);
                timer.offsetMax = new Vector2(-inset, 4f);
                NonsenseUI.Panel(timer, new Color(accent.r, accent.g, accent.b, 0.9f), 1).raycastTarget = false;
            }

            DrawOnTop(card.gameObject);
            StandaloneNotificationCard view = card.gameObject.AddComponent<StandaloneNotificationCard>();
            view.Initialize(this, group, timer, NotifyStyle.Duration, NotifyStyle.Animation, NotifyStyle.SlideFrom);
            _cards.Add(view);
            RefreshPositions();
        }

        private static RectTransform LineRect(string name, Transform parent, float left, float right, float top, float height)
        {
            RectTransform rect = NonsenseUI.Rect(name, parent);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, -(top + height));
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        internal void Remove(StandaloneNotificationCard card)
        {
            _cards.Remove(card);
            RefreshPositions();
        }

        /// <summary>
        /// Holds the cards just above the back of a hand, turned to face you,
        /// like a smartwatch: the newest card at the bottom, older ones above.
        /// </summary>
        private bool PlaceOnHand(Camera camera)
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            Transform hand = NotifyStyle.HandIsLeft ? tagger.leftHandTransform : tagger.rightHandTransform;
            if (hand == null) return false;
            if (!_handLayout)
            {
                _handLayout = true;
                _canvasRect.sizeDelta = new Vector2(HandCanvasWidth, HandCanvasHeight);
                _lastPlace = -1;
            }
            float size = MenuAnchor.PlayerScale;
            Vector3 eye = camera.transform.position;
            Vector3 up = Vector3.up;
            // Bottom edge of the stack a little above the hand, nudged toward your eyes.
            Vector3 toEye = (eye - hand.position);
            Vector3 toward = toEye.sqrMagnitude > 1e-6f ? toEye.normalized : -camera.transform.forward;
            Vector3 bottom = hand.position + up * (0.07f * size) + toward * (0.04f * size);
            float scale = 0.00042f * size;
            _canvasRect.localScale = Vector3.one * scale;
            // The canvas pivot is its centre: lift by half its height so the bottom edge sits on the hand.
            _canvasRect.position = bottom + up * (HandCanvasHeight * 0.5f * scale);
            Vector3 look = _canvasRect.position - eye;
            if (look.sqrMagnitude < 1e-6f) look = camera.transform.forward;
            _canvasRect.rotation = Quaternion.LookRotation(look.normalized, up);
            if (_lastPlace != -2)
            {
                _lastPlace = -2;
                RefreshPositions();
            }
            if (NonsenseTheme.Active != null) _theme = NonsenseTheme.Active;
            return true;
        }

        /// <summary>Newest card at the chosen spot, older ones stacked away from the edge.</summary>
        private void RefreshPositions()
        {
            int column = _handLayout ? 1 : NotifyStyle.Column;
            int row = _handLayout ? 2 : NotifyStyle.Row;
            Vector2 anchor = _handLayout ? new Vector2(0.5f, 0f) : NotifyStyle.Anchor;
            var pivot = new Vector2(column * 0.5f, row == 2 ? 0f : 1f);
            float x = column == 0 ? Margin : column == 2 ? -Margin : 0f;
            float y = row == 0 ? -Margin : row == 2 ? Margin : 0f;
            for (int i = _cards.Count - 1; i >= 0; i--)
            {
                StandaloneNotificationCard card = _cards[i];
                if (card == null) continue;
                card.SetAnchor(anchor, pivot);
                card.SetPosition(new Vector2(x, y));
                float h = ((RectTransform)card.transform).sizeDelta.y;
                y += row == 2 ? h + Gap : -(h + Gap);
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }

    internal sealed class StandaloneNotificationCard : MonoBehaviour
    {
        private StandaloneNotificationOverlay _owner;
        private CanvasGroup _group;
        private RectTransform _rect;
        private RectTransform _timer;
        private Vector2 _target;
        private Vector2 _slideFrom;
        private float _life = 4.5f;
        private int _animation;
        private float _age;
        private bool _closing;

        internal void Initialize(StandaloneNotificationOverlay owner, CanvasGroup group, RectTransform timer,
            float life, int animation, Vector2 slideFrom)
        {
            _owner = owner;
            _group = group;
            _rect = (RectTransform)transform;
            _timer = timer;
            _life = life;
            _animation = animation;
            _slideFrom = slideFrom;
        }

        internal void SetAnchor(Vector2 anchor, Vector2 pivot)
        {
            if (_rect == null) return;
            _rect.anchorMin = anchor;
            _rect.anchorMax = anchor;
            _rect.pivot = pivot;
        }

        internal void SetPosition(Vector2 position)
        {
            _target = position;
            if (_rect != null && _age > 0.25f) _rect.anchoredPosition = position;
        }

        internal void Dismiss()
        {
            _closing = true;
        }

        private void Update()
        {
            if (_group == null) return;
            _age += Time.unscaledDeltaTime;
            if (!_closing && _age > _life) _closing = true;

            if (_timer != null)
            {
                Vector2 max = _timer.anchorMax;
                max.x = Mathf.Clamp01(1f - _age / Mathf.Max(0.1f, _life));
                _timer.anchorMax = max;
            }

            if (!_closing)
            {
                float t = Mathf.Clamp01(_age / 0.22f);
                float ease = 1f - (1f - t) * (1f - t);
                _group.alpha = t;
                Vector2 offset = Vector2.zero;
                float scale = 1f;
                if (_animation == 0) offset = new Vector2(_slideFrom.x * 60f, _slideFrom.y * 40f) * (1f - ease);
                else if (_animation == 2) scale = Mathf.Lerp(0.85f, 1f, ease);
                else scale = Mathf.Lerp(0.97f, 1f, ease);
                _rect.anchoredPosition = _target + offset;
                transform.localScale = Vector3.one * scale;
                return;
            }

            _group.alpha = Mathf.MoveTowards(_group.alpha, 0f, Time.unscaledDeltaTime * 3.4f);
            if (_group.alpha > 0f) return;
            _owner?.Remove(this);
            Destroy(gameObject);
        }
    }
}
