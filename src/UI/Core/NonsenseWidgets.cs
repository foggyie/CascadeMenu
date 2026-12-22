using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;

namespace NonsenseMenu.UI
{
    internal sealed class NonsenseButtonView
    {
        public RectTransform Root;
        public Image Background;
        public Image Hover;
        public TextMeshProUGUI Label;
    }

    internal sealed class NonsenseToggleView : MonoBehaviour
    {
        public Image Background;
        public RectTransform Knob;
        public Func<bool> Get;
        public bool On;

        public RectTransform Root
        {
            get { return (RectTransform)transform; }
        }

        private NonsenseTheme _theme;
        private float _value;
        private int _themeVersion = -1;

        public void Configure(NonsenseTheme theme, bool value)
        {
            _theme = theme;
            On = value;
            _value = value ? 1f : 0f;
            Apply();
        }

        public void Set(bool value, bool instant = false)
        {
            On = value;
            if (instant)
            {
                _value = value ? 1f : 0f;
                Apply();
            }
        }

        private void Update()
        {
            if (Get != null)
            {
                bool current = Get();
                if (current != On) On = current;
            }

            // A theme switch repaints the switch immediately, even while the
            // knob is sitting at rest.
            if (_theme != null && _themeVersion != _theme.Version)
            {
                _themeVersion = _theme.Version;
                Apply();
            }

            float target = On ? 1f : 0f;
            if (Mathf.Abs(_value - target) > 0.001f)
            {
                _value = Mathf.MoveTowards(_value, target, Time.unscaledDeltaTime * 7f);
                Apply();
            }
        }

        private void Apply()
        {
            if (_theme == null || Background == null || Knob == null) return;
            Background.color = Color.Lerp(_theme.ToggleOff, _theme.AccentSoft, _value);
            Knob.anchoredPosition = new Vector2(Mathf.Lerp(8f, 20f, _value), 0f);
        }
    }

    internal sealed class NonsenseSliderView : MonoBehaviour
    {
        public RectTransform Hit;
        public Image Fill;
        public RectTransform Thumb;
        public TMP_Text ValueLabel;

        private NonsenseTheme _theme;
        private float _min;
        private float _max;
        private Func<float> _get;
        private Action<float> _set;
        private Func<float, string> _format;
        private float _lastValue = float.NaN;
        private float _lastWidth = -1f;
        private float _thumbScale = 1f;

        public void Configure(
            NonsenseTheme theme,
            float min,
            float max,
            Func<float> get,
            Action<float> set,
            Func<float, string> format)
        {
            _theme = theme;
            _min = min;
            _max = Mathf.Max(min + 0.0001f, max);
            _get = get;
            _set = set;
            _format = format;
            Refresh(true);
        }

        public void DragToWorld(Vector3 worldPoint)
        {
            if (Hit == null) return;
            Rect rect = Hit.rect;
            if (rect.width <= 0.001f) return;
            Vector3 local = Hit.InverseTransformPoint(worldPoint);
            float t = Mathf.Clamp01((local.x - rect.xMin) / rect.width);
            float value = Mathf.Lerp(_min, _max, t);
            _set?.Invoke(value);
            Refresh(true);
        }

        public void Refresh(bool force = false)
        {
            if (Hit == null) return;
            float width = Hit.rect.width;
            float value = _get != null ? _get() : _min;
            if (!force && Mathf.Abs(value - _lastValue) < 0.0001f && Mathf.Abs(width - _lastWidth) < 0.1f) return;
            _lastValue = value;
            _lastWidth = width;

            float t = Mathf.InverseLerp(_min, _max, value);
            if (Fill != null)
            {
                var fillRect = Fill.rectTransform;
                Vector2 size = fillRect.sizeDelta;
                fillRect.sizeDelta = new Vector2(Mathf.Max(0f, t * width), size.y);
            }
            if (Thumb != null)
            {
                Thumb.anchoredPosition = new Vector2(Mathf.Lerp(7f, Mathf.Max(7f, width - 7f), t), 0f);
                Thumb.localScale = Vector3.one * Mathf.Lerp(Thumb.localScale.x, _thumbScale, 0.35f);
            }
            if (ValueLabel != null)
            {
                ValueLabel.text = _format != null ? _format(value) : value.ToString("0.##");
            }
        }

        public void SetHover(bool hovered)
        {
            _thumbScale = hovered ? 1.18f : 1f;
        }

        private void Update()
        {
            Refresh(false);
            if (Thumb != null && Mathf.Abs(Thumb.localScale.x - _thumbScale) > 0.01f)
            {
                Thumb.localScale = Vector3.one * Mathf.Lerp(Thumb.localScale.x, _thumbScale, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            }
        }
    }

    internal sealed class NonsenseStepperView : MonoBehaviour
    {
        public RectTransform Root;
        public TMP_Text ValueLabel;
        public int Min;
        public int Max;
        public Func<int> Get;
        public Action<int> Set;
        public Func<int, string> Format;

        public void Refresh()
        {
            int value = Mathf.Clamp(Get != null ? Get() : Min, Min, Max);
            if (ValueLabel != null) ValueLabel.text = Format != null ? Format(value) : value.ToString();
        }

        public void Step(int delta)
        {
            int value = Mathf.Clamp(Get != null ? Get() : Min, Min, Max);
            int next = Mathf.Clamp(value + delta, Min, Max);
            if (next == value) return;
            Set?.Invoke(next);
            Refresh();
        }
    }

    internal sealed class NonsenseRadioView : MonoBehaviour
    {
        public string[] Options;
        public Func<int> Get;
        public Action<int> Set;
        public Image[] Fills;
        public Image[] Rings;
        public Image[] Dots;
        public TMP_Text[] Labels;
        public NonsenseTheme Theme;

        private int _themeVersion = -1;

        public RectTransform Root
        {
            get { return (RectTransform)transform; }
        }

        private void Update()
        {
            if (Theme == null || _themeVersion == Theme.Version) return;
            _themeVersion = Theme.Version;
            Refresh();
        }

        public void Refresh()
        {
            int selected = Mathf.Clamp(Get != null ? Get() : 0, 0, Mathf.Max(0, Options.Length - 1));
            for (int i = 0; i < Fills.Length; i++)
            {
                bool on = i == selected;
                Fills[i].color = on ? Theme.Accent : new Color(0f, 0f, 0f, 0f);
                Rings[i].color = on ? Theme.Accent : Theme.TextTertiary;
                Dots[i].gameObject.SetActive(on);
                Labels[i].color = on ? Theme.TextPrimary : Theme.TextSecondary;
            }
        }
    }

    /// <summary>
    /// Keeps a read-only value (a mod's Active flag, for example) in sync while
    /// the page is open, so a keybind or the gated button never forces a page
    /// rebuild or scroll jump.
    /// </summary>
    internal sealed class NonsenseLabelView : MonoBehaviour
    {
        public TMP_Text Label;
        public Func<string> GetValue;
        public Func<bool> IsHighlighted;
        public NonsenseTheme Theme;

        private string _value;
        private bool _highlighted;
        private int _themeVersion = -1;
        private float _nextPoll;

        private void Update()
        {
            if (Label == null || GetValue == null) return;

            bool themeChanged = Theme != null && _themeVersion != Theme.Version;
            if (!themeChanged && Time.unscaledTime < _nextPoll) return;

            _nextPoll = Time.unscaledTime + 0.2f;
            if (Theme != null) _themeVersion = Theme.Version;

            string value = GetValue() ?? string.Empty;
            bool highlighted = IsHighlighted != null && IsHighlighted();
            if (!themeChanged && value == _value && highlighted == _highlighted) return;

            _value = value;
            _highlighted = highlighted;
            Label.text = value;

            if (Theme != null)
            {
                NonsenseTheme.SetGraphicColor(Label, highlighted ? Theme.ActiveColor : Theme.TextSecondary);
            }
        }
    }

    /// <summary>
    /// Live right-side callout card in the Themes Custom Color editor.
    /// Shows a color swatch, role name, live #RRGGBB hex, and plain-English
    /// description of which UI elements the selected color role changes.
    /// </summary>
    internal sealed class NonsenseColorTargetInfoView : MonoBehaviour
    {
        private NonsenseMenuBehaviour _menu;
        private Image _swatch;
        private TMP_Text _title;
        private TMP_Text _hex;
        private TMP_Text _desc;

        private int _lastIndex = -1;
        private string _lastHex = string.Empty;
        private float _nextPoll;

        public void Configure(
            NonsenseMenuBehaviour menu,
            Image swatch,
            TMP_Text title,
            TMP_Text hex,
            TMP_Text desc)
        {
            _menu = menu;
            _swatch = swatch;
            _title = title;
            _hex = hex;
            _desc = desc;
            Refresh(true);
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.08f;
            Refresh(false);
        }

        private void Refresh(bool force)
        {
            if (_menu == null) return;
            int idx = Mathf.Clamp(_menu.CustomColorIndex, 0, NonsenseThemePalette.Count - 1);
            string hex = _menu.CustomHex(idx);
            if (!force && idx == _lastIndex && string.Equals(hex, _lastHex, StringComparison.Ordinal))
                return;

            _lastIndex = idx;
            _lastHex = hex;

            Color c = _menu.CustomColor(idx);
            c.a = 1f;

            if (_swatch != null) _swatch.color = c;
            if (_title != null) _title.text = "Editing: " + NonsenseThemePalette.Names[idx];
            if (_hex != null) _hex.text = hex;
            if (_desc != null) _desc.text = NonsenseThemePalette.Describe(idx);
        }
    }

    /// <summary>
    /// Interactive circular HSV/RGB color wheel + vertical brightness bar.
    /// Supports both PC mouse drag and VR laser drag through NonsenseInteractable.
    /// </summary>
    internal sealed class NonsenseColorWheelView : MonoBehaviour
    {
        private RectTransform _wheelRect;
        private RectTransform _wheelKnob;
        private Image _wheelKnobFill;
        private Image _wheelTint;

        private RectTransform _valueRect;
        private Image _valueBarImg;
        private RectTransform _valueKnob;

        private Image _previewSwatch;
        private TMP_Text _hexText;
        private TMP_Text _rgbText;
        private TMP_Text _hsvText;
        private TMP_Text _roleText;

        private Func<Color> _get;
        private Action<Color> _set;
        private Func<string> _getRole;

        private float _h;
        private float _s;
        private float _v = 1f;
        private Color _lastSynced = new Color(-1f, -1f, -1f, -1f);
        private string _lastRole = string.Empty;
        private float _nextPoll;

        public void Configure(
            RectTransform wheelRect,
            RectTransform wheelKnob,
            Image wheelKnobFill,
            Image wheelTint,
            RectTransform valueRect,
            Image valueBarImg,
            RectTransform valueKnob,
            Image previewSwatch,
            TMP_Text hexText,
            TMP_Text rgbText,
            TMP_Text hsvText,
            TMP_Text roleText,
            Func<Color> get,
            Action<Color> set,
            Func<string> getRole)
        {
            _wheelRect = wheelRect;
            _wheelKnob = wheelKnob;
            _wheelKnobFill = wheelKnobFill;
            _wheelTint = wheelTint;
            _valueRect = valueRect;
            _valueBarImg = valueBarImg;
            _valueKnob = valueKnob;
            _previewSwatch = previewSwatch;
            _hexText = hexText;
            _rgbText = rgbText;
            _hsvText = hsvText;
            _roleText = roleText;
            _get = get;
            _set = set;
            _getRole = getRole;

            SyncFromExternal(true);
        }

        public void DragWheelWorld(Vector3 worldPoint)
        {
            if (_wheelRect == null) return;
            Rect rect = _wheelRect.rect;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (radius <= 0.01f) return;

            Vector3 local = _wheelRect.InverseTransformPoint(worldPoint);
            Vector2 center = rect.center;
            float dx = local.x - center.x;
            float dy = local.y - center.y;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);

            float sat = Mathf.Clamp01(dist / radius);
            float angle = Mathf.Atan2(dy, dx);
            if (angle < 0f) angle += Mathf.PI * 2f;
            float hue = angle / (Mathf.PI * 2f);

            _h = hue;
            _s = sat;
            // If brightness was 0 (pure black), lift it slightly so picking on the wheel is immediately visible
            if (_v < 0.05f) _v = 1f;

            EmitColor();
        }

        public void DragValueWorld(Vector3 worldPoint)
        {
            if (_valueRect == null) return;
            Rect rect = _valueRect.rect;
            if (rect.height <= 0.01f) return;

            Vector3 local = _valueRect.InverseTransformPoint(worldPoint);
            _v = Mathf.Clamp01((local.y - rect.yMin) / rect.height);
            EmitColor();
        }

        private void EmitColor()
        {
            Color rgb = Color.HSVToRGB(_h, _s, _v);
            rgb.a = 1f;
            _lastSynced = rgb;
            _set?.Invoke(rgb);
            UpdateVisuals(rgb);
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.07f;
            SyncFromExternal(false);
        }

        private void SyncFromExternal(bool force)
        {
            string role = _getRole != null ? (_getRole() ?? string.Empty) : string.Empty;
            if (_roleText != null && (force || !string.Equals(role, _lastRole, StringComparison.Ordinal)))
            {
                _lastRole = role;
                _roleText.text = role;
            }

            if (_get == null) return;
            Color current = _get();
            current.a = 1f;

            if (!force &&
                Mathf.Abs(current.r - _lastSynced.r) < 0.002f &&
                Mathf.Abs(current.g - _lastSynced.g) < 0.002f &&
                Mathf.Abs(current.b - _lastSynced.b) < 0.002f)
            {
                return;
            }

            _lastSynced = current;
            float h, s, v;
            Color.RGBToHSV(current, out h, out s, out v);
            // Keep prior hue when saturation or value hits 0 so the wheel doesn't jump to 0°
            if (s > 0.005f && v > 0.005f) _h = h;
            if (v > 0.005f) _s = s;
            _v = v;

            UpdateVisuals(current);
        }

        private void UpdateVisuals(Color rgb)
        {
            if (_wheelRect != null && _wheelKnob != null)
            {
                float radius = Mathf.Min(_wheelRect.rect.width, _wheelRect.rect.height) * 0.5f;
                if (radius < 1f) radius = 64f;
                float angle = _h * Mathf.PI * 2f;
                float r = Mathf.Clamp01(_s) * (radius - 2f);
                _wheelKnob.anchoredPosition = new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r);
            }

            if (_wheelKnobFill != null) _wheelKnobFill.color = rgb;
            if (_wheelTint != null)
            {
                // Dim the wheel slightly as brightness lowers so the wheel reflects live value
                float visV = Mathf.Lerp(0.28f, 1f, _v);
                _wheelTint.color = new Color(visV, visV, visV, 1f);
            }

            if (_valueBarImg != null)
            {
                _valueBarImg.color = Color.HSVToRGB(_h, _s, 1f);
            }

            if (_valueRect != null && _valueKnob != null)
            {
                float h = _valueRect.rect.height;
                if (h < 1f) h = 128f;
                float y = Mathf.Lerp(5f, Mathf.Max(5f, h - 5f), Mathf.Clamp01(_v));
                _valueKnob.anchoredPosition = new Vector2(0f, y);
            }

            if (_previewSwatch != null) _previewSwatch.color = rgb;

            Color32 c32 = rgb;
            if (_hexText != null) _hexText.text = "#" + c32.r.ToString("X2") + c32.g.ToString("X2") + c32.b.ToString("X2");
            if (_rgbText != null) _rgbText.text = "R " + c32.r + "  ·  G " + c32.g + "  ·  B " + c32.b;
            if (_hsvText != null)
                _hsvText.text = "H " + Mathf.RoundToInt(_h * 360f) + "°  ·  S " + Mathf.RoundToInt(_s * 100f) + "%  ·  V " + Mathf.RoundToInt(_v * 100f) + "%";
        }
    }

    internal sealed class NonsenseDropdownView
    {
        public RectTransform Root;
        public TMP_Text Label;
        public Image Hover;
        public string[] Options;
        public Func<int> Get;
        public Action<int> Set;
        public NonsenseTheme Theme;

        public void Refresh()
        {
            int index = Mathf.Clamp(Get != null ? Get() : 0, 0, Mathf.Max(0, Options.Length - 1));
            if (Label != null) Label.text = Options.Length > 0 ? Options[index] : string.Empty;
        }
    }

    internal sealed class NonsenseSearchField
    {
        public RectTransform Root;
        public RectTransform TextRect;
        public TMP_Text Text;
        public TMP_Text Placeholder;
        public RectTransform ClearRoot;
        public Image Background;
        public Image Border;
        public NonsenseInteractable Interactable;
        public NonsenseInteractable ClearInteractable;
        public string Query = string.Empty;
        public bool Focused;

        private NonsenseTheme _theme;
        private Action<string> _changed;

        public void Configure(NonsenseTheme theme, Action<string> changed)
        {
            _theme = theme;
            _changed = changed;
        }

        public void SetFocused(bool focused)
        {
            Focused = focused;
            RefreshTheme();
        }

        /// <summary>Repaints the field after a live theme change.</summary>
        public void RefreshTheme()
        {
            if (_theme == null) return;
            if (Border != null) Border.color = Focused ? _theme.FieldFocus : _theme.FieldBorder;
            if (Background != null)
            {
                Color baseColor = _theme.FieldBg;
                if (Focused) baseColor = Color.Lerp(baseColor, _theme.Accent, 0.08f);
                Background.color = baseColor;
            }
        }

        public void SetQuery(string query, bool notify = true)
        {
            Query = query ?? string.Empty;
            if (Text != null) Text.text = Query;
            if (Placeholder != null) Placeholder.gameObject.SetActive(Query.Length == 0);
            if (ClearRoot != null) ClearRoot.gameObject.SetActive(Query.Length > 0);
            if (notify) _changed?.Invoke(Query);
        }

        public void Append(char character)
        {
            if (character < 32 || character == 127) return;
            if (Query.Length >= 32) return;
            SetQuery(Query + character);
        }

        public void Backspace()
        {
            if (Query.Length == 0) return;
            SetQuery(Query.Substring(0, Query.Length - 1));
        }
    }

    /// <summary>
    /// A small editable text field used by the theme hex box and by mod
    /// settings. It shares the menu's one text-input route with the search box,
    /// so only the focused field receives characters and the mod keybinds stay
    /// paused while it is active.
    /// </summary>
    internal sealed class NonsenseTextField
    {
        public RectTransform Root;
        public TMP_Text Text;
        public TMP_Text Placeholder;
        public Image Background;
        public Image Border;
        public NonsenseInteractable Interactable;
        public bool Focused;

        public Func<string> Get;
        public Action<string> Changed;
        public int MaxLength = 12;

        private NonsenseTheme _theme;
        private string _draft = string.Empty;

        public void Configure(NonsenseTheme theme, Func<string> get, Action<string> changed)
        {
            _theme = theme;
            Get = get;
            Changed = changed;
            Refresh();
        }

        public void Refresh()
        {
            if (Focused) return;
            _draft = Get != null ? (Get() ?? string.Empty) : string.Empty;
            if (Text != null) Text.text = _draft;
            if (Placeholder != null) Placeholder.gameObject.SetActive(_draft.Length == 0);
        }

        public void RefreshTheme()
        {
            if (_theme == null) return;
            if (Border != null) Border.color = Focused ? _theme.FieldFocus : _theme.FieldBorder;
            if (Background != null)
            {
                Color baseColor = _theme.FieldBg;
                if (Focused) baseColor = Color.Lerp(baseColor, _theme.Accent, 0.08f);
                Background.color = baseColor;
            }
            if (Text != null) Text.color = _theme.TextPrimary;
            if (Placeholder != null) Placeholder.color = _theme.TextTertiary;
        }

        public void SetFocused(bool focused)
        {
            Focused = focused;
            if (focused)
            {
                _draft = Get != null ? (Get() ?? string.Empty) : string.Empty;
                if (Text != null) Text.text = _draft;
                if (Placeholder != null) Placeholder.gameObject.SetActive(false);
            }
            RefreshTheme();
        }

        public void Append(char character)
        {
            if (character < 32 || character == 127) return;
            if (_draft.Length >= MaxLength) return;
            _draft += character;
            if (Text != null) Text.text = _draft;
            if (Placeholder != null) Placeholder.gameObject.SetActive(false);
            Changed?.Invoke(_draft);
        }

        public void Backspace()
        {
            if (_draft.Length == 0) return;
            _draft = _draft.Substring(0, _draft.Length - 1);
            if (Text != null) Text.text = _draft;
            if (Placeholder != null) Placeholder.gameObject.SetActive(_draft.Length == 0);
            Changed?.Invoke(_draft);
        }

        /// <summary>Applies the draft one last time and leaves edit mode.</summary>
        public void Commit()
        {
            if (Focused) Changed?.Invoke(_draft);
            SetFocused(false);
            Refresh();
        }
    }

    internal sealed class NonsensePresetView : MonoBehaviour
    {
        public TMP_Text Title;
        public TMP_Text Subtitle;
        public string BaseSubtitle;
        public Func<bool> IsSelected;
        public NonsenseTheme Theme;

        private int _themeVersion = -1;
        private bool _selected;

        private void Update()
        {
            bool selected = IsSelected != null && IsSelected();
            if (_themeVersion == Theme.Version && selected == _selected) return;

            _themeVersion = Theme.Version;
            _selected = selected;

            if (Title != null)
                NonsenseTheme.SetGraphicColor(Title, selected ? Theme.Accent : Theme.TextPrimary);
            if (Subtitle != null)
            {
                Subtitle.text = selected ? "Selected - " + BaseSubtitle : BaseSubtitle;
                NonsenseTheme.SetGraphicColor(Subtitle, selected ? Theme.AccentSoft : Theme.TextSecondary);
            }
        }
    }

    internal static class NonsenseWidgets
    {
        public static NonsenseButtonView Button(
            NonsenseWindow window,
            RectTransform parent,
            string text,
            bool primary,
            Action click,
            NonsenseLayerGroup group = NonsenseLayerGroup.Content)
        {
            NonsenseTheme theme = window.Theme;
            RectTransform root = NonsenseUI.Rect("Button", parent);
            var view = new NonsenseButtonView { Root = root };

            if (primary)
            {
                RectTransform shadow = NonsenseUI.Rect("Shadow", root);
                NonsenseUI.Stretch(shadow, 0f, 0f, 1f, -1f);
                NonsenseUI.Image(shadow, NonsenseSprites.Rounded(6), theme.ShadowColor, Image.Type.Sliced);
            }

            RectTransform background = NonsenseUI.Rect("Background", root);
            NonsenseUI.Stretch(background);
            view.Background = NonsenseUI.Image(background, NonsenseSprites.Rounded(6), Color.white, Image.Type.Sliced);
            var gradient = background.gameObject.AddComponent<NonsenseGradient>();
            if (primary)
            {
                gradient.Top = theme.ButtonPrimaryTop;
                gradient.Bottom = theme.ButtonPrimaryBottom;
            }
            else
            {
                gradient.Top = theme.ButtonSecondaryTop;
                gradient.Bottom = theme.ButtonSecondaryBottom;
                RectTransform border = NonsenseUI.Rect("Border", background);
                NonsenseUI.Stretch(border);
                NonsenseUI.Outline(border, theme.FieldBorder, 6);
            }

            RectTransform hover = NonsenseUI.Rect("Hover", root);
            NonsenseUI.Stretch(hover);
            NonsenseColor hoverTint = primary ? theme.PrimaryHoverTint : theme.HoverTint;
            view.Hover = NonsenseUI.Image(hover, NonsenseSprites.Rounded(6), hoverTint, Image.Type.Sliced);
            view.Hover.gameObject.SetActive(false);

            RectTransform labelRect = NonsenseUI.Rect("Label", root);
            NonsenseUI.Stretch(labelRect, 6f, 6f, 1f, 1f);
            view.Label = NonsenseUI.Text(
                labelRect,
                text,
                12f,
                primary ? theme.ButtonText : theme.ButtonSecondaryText,
                TextAlignmentOptions.Center,
                true);

            NonsenseInteractable interactable = window.Register(
                root,
                group,
                click,
                press: () => { if (root != null) root.localScale = new Vector3(0.98f, 0.98f, 1f); },
                release: () => { if (root != null) root.localScale = Vector3.one; },
                hover: hovered => { if (view.Hover != null) view.Hover.gameObject.SetActive(hovered); });
            view.Root = root;
            return view;
        }

        public static NonsenseToggleView Toggle(NonsenseTheme theme, RectTransform parent, bool value)
        {
            RectTransform root = NonsenseUI.Rect("Toggle", parent);
            root.sizeDelta = new Vector2(28f, 16f);
            var view = root.gameObject.AddComponent<NonsenseToggleView>();

            RectTransform switchRect = NonsenseUI.Rect("Switch", root);
            NonsenseUI.Stretch(switchRect);
            view.Background = NonsenseUI.Image(switchRect, NonsenseSprites.Pill(), theme.ToggleOff, Image.Type.Simple);

            RectTransform knob = NonsenseUI.Rect("Knob", root);
            knob.anchorMin = knob.anchorMax = new Vector2(0f, 0.5f);
            knob.pivot = new Vector2(0.5f, 0.5f);
            knob.anchoredPosition = new Vector2(8f, 0f);
            knob.sizeDelta = new Vector2(14f, 14f);

            RectTransform knobShadow = NonsenseUI.Rect("KnobShadow", knob);
            NonsenseUI.Stretch(knobShadow, -1f, -1f, -1f, -1f);
            NonsenseUI.Image(knobShadow, NonsenseSprites.Circle(), theme.KnobShadow, Image.Type.Simple);

            RectTransform knobFace = NonsenseUI.Rect("KnobFace", knob);
            NonsenseUI.Stretch(knobFace);
            NonsenseUI.Image(knobFace, NonsenseSprites.Circle(), theme.ToggleKnob, Image.Type.Simple);

            view.Knob = knob;
            view.Configure(theme, value);
            return view;
        }

        public static NonsenseSliderView Slider(
            NonsenseWindow window,
            NonsenseTheme theme,
            RectTransform parent,
            float min,
            float max,
            Func<float> get,
            Action<float> set,
            Func<float, string> format,
            out TMP_Text valueLabel,
            bool bigSlider = true)
        {
            RectTransform hit = NonsenseUI.Rect("Slider", parent);
            var view = hit.gameObject.AddComponent<NonsenseSliderView>();
            view.Hit = hit;

            float trackHalf = bigSlider ? 4f : 2f;
            float thumbSize = bigSlider ? 19f : 14f;
            int trackRadius = bigSlider ? 4 : 2;

            RectTransform track = NonsenseUI.Rect("Track", hit);
            track.anchorMin = new Vector2(0f, 0.5f);
            track.anchorMax = new Vector2(1f, 0.5f);
            track.pivot = new Vector2(0.5f, 0.5f);
            track.offsetMin = new Vector2(0f, -trackHalf);
            track.offsetMax = new Vector2(0f, trackHalf);
            NonsenseUI.Image(track, NonsenseSprites.Rounded(trackRadius), theme.SliderTrack, Image.Type.Sliced);

            RectTransform fill = NonsenseUI.Rect("Fill", hit);
            fill.anchorMin = fill.anchorMax = new Vector2(0f, 0.5f);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchoredPosition = new Vector2(0f, 0f);
            fill.sizeDelta = new Vector2(0f, trackHalf * 2f);
            view.Fill = NonsenseUI.Image(fill, NonsenseSprites.Rounded(trackRadius), theme.SliderFill, Image.Type.Sliced);

            RectTransform thumb = NonsenseUI.Rect("Thumb", hit);
            thumb.anchorMin = thumb.anchorMax = new Vector2(0f, 0.5f);
            thumb.pivot = new Vector2(0.5f, 0.5f);
            thumb.sizeDelta = new Vector2(thumbSize, thumbSize);
            view.Thumb = thumb;

            RectTransform thumbShadow = NonsenseUI.Rect("Shadow", thumb);
            NonsenseUI.Stretch(thumbShadow, -1.5f, -1.5f, -1.5f, -1.5f);
            NonsenseUI.Image(thumbShadow, NonsenseSprites.Circle(), theme.ThumbShadow, Image.Type.Simple);

            RectTransform thumbFace = NonsenseUI.Rect("Face", thumb);
            NonsenseUI.Stretch(thumbFace);
            NonsenseUI.Image(thumbFace, NonsenseSprites.Circle(), theme.SliderThumb, Image.Type.Simple);

            RectTransform thumbRing = NonsenseUI.Rect("Ring", thumb);
            NonsenseUI.Stretch(thumbRing);
            NonsenseUI.Image(thumbRing, NonsenseSprites.CircleRing(bigSlider ? 4f : 5f), theme.SliderThumbBorder, Image.Type.Simple);

            RectTransform valueRect = NonsenseUI.Rect("Value", parent);
            valueRect.anchorMin = valueRect.anchorMax = new Vector2(1f, 1f);
            valueRect.pivot = new Vector2(1f, 1f);
            valueRect.anchoredPosition = new Vector2(-12f, -7f);
            valueRect.sizeDelta = new Vector2(118f, 20f);
            valueLabel = NonsenseUI.Text(valueRect, string.Empty, bigSlider ? 11.5f : 11f, theme.TextPrimary, TextAlignmentOptions.Right, bigSlider);

            view.ValueLabel = valueLabel;
            view.Configure(theme, min, max, get, set, format);

            window.Register(
                hit,
                NonsenseLayerGroup.Content,
                dragWorld: world => view.DragToWorld(world),
                hover: hovered => view.SetHover(hovered),
                slider: true);

            return view;
        }

        public static NonsenseStepperView Stepper(
            NonsenseWindow window,
            NonsenseTheme theme,
            RectTransform parent,
            int min,
            int max,
            Func<int> get,
            Action<int> set,
            Func<int, string> format)
        {
            RectTransform root = NonsenseUI.Rect("Stepper", parent);
            root.sizeDelta = new Vector2(88f, 26f);
            var view = root.gameObject.AddComponent<NonsenseStepperView>();
            view.Root = root;
            view.Min = min;
            view.Max = max;
            view.Get = get;
            view.Set = set;
            view.Format = format;

            RectTransform background = NonsenseUI.Rect("Background", root);
            NonsenseUI.Stretch(background);
            NonsenseUI.Image(background, NonsenseSprites.Rounded(6), theme.ButtonSecondaryBottom, Image.Type.Sliced);
            RectTransform border = NonsenseUI.Rect("Border", background);
            NonsenseUI.Stretch(border);
            NonsenseUI.Outline(border, theme.FieldBorder, 6);

            RectTransform minus = NonsenseUI.Rect("Minus", root);
            minus.anchorMin = minus.anchorMax = new Vector2(0f, 0.5f);
            minus.pivot = new Vector2(0f, 0.5f);
            minus.anchoredPosition = new Vector2(0f, 0f);
            minus.sizeDelta = new Vector2(26f, 26f);
            RectTransform minusIcon = NonsenseUI.Center("Icon", minus, 0f, 0f, 10f, 10f);
            NonsenseUI.Image(minusIcon, NonsenseIcons.Get(NonsenseIcon.Minus), theme.TextSecondary, Image.Type.Simple);
            Image minusHover = HoverOverlay(minus, 6, theme);

            RectTransform plus = NonsenseUI.Rect("Plus", root);
            plus.anchorMin = plus.anchorMax = new Vector2(1f, 0.5f);
            plus.pivot = new Vector2(1f, 0.5f);
            plus.anchoredPosition = new Vector2(0f, 0f);
            plus.sizeDelta = new Vector2(26f, 26f);
            RectTransform plusIcon = NonsenseUI.Center("Icon", plus, 0f, 0f, 10f, 10f);
            NonsenseUI.Image(plusIcon, NonsenseIcons.Get(NonsenseIcon.Plus), theme.TextSecondary, Image.Type.Simple);
            Image plusHover = HoverOverlay(plus, 6, theme);

            RectTransform valueRect = NonsenseUI.Rect("Value", root);
            NonsenseUI.Stretch(valueRect, 26f, 26f, 0f, 0f);
            view.ValueLabel = NonsenseUI.Text(valueRect, string.Empty, 11f, theme.TextPrimary, TextAlignmentOptions.Center);

            RectTransform sepLeft = NonsenseUI.Rect("SeparatorLeft", root);
            sepLeft.anchorMin = sepLeft.anchorMax = new Vector2(0f, 0.5f);
            sepLeft.pivot = new Vector2(0f, 0.5f);
            sepLeft.anchoredPosition = new Vector2(26f, 0f);
            sepLeft.sizeDelta = new Vector2(1f, 14f);
            NonsenseUI.Solid(sepLeft, theme.Separator);

            RectTransform sepRight = NonsenseUI.Rect("SeparatorRight", root);
            sepRight.anchorMin = sepRight.anchorMax = new Vector2(1f, 0.5f);
            sepRight.pivot = new Vector2(1f, 0.5f);
            sepRight.anchoredPosition = new Vector2(-26f, 0f);
            sepRight.sizeDelta = new Vector2(1f, 14f);
            NonsenseUI.Solid(sepRight, theme.Separator);

            window.Register(minus, NonsenseLayerGroup.Content, () => view.Step(-1), hover: h => minusHover.gameObject.SetActive(h));
            window.Register(plus, NonsenseLayerGroup.Content, () => view.Step(1), hover: h => plusHover.gameObject.SetActive(h));
            view.Refresh();
            return view;
        }

        public static NonsenseRadioView Radio(
            NonsenseWindow window,
            NonsenseTheme theme,
            RectTransform parent,
            string[] options,
            Func<int> get,
            Action<int> set)
        {
            int count = options.Length;
            RectTransform root = NonsenseUI.Rect("Radio", parent);
            root.sizeDelta = new Vector2(count * 88f + Mathf.Max(0, count - 1) * 6f, 24f);
            var view = root.gameObject.AddComponent<NonsenseRadioView>();
            view.Options = options;
            view.Get = get;
            view.Set = set;
            view.Theme = theme;
            view.Fills = new Image[count];
            view.Rings = new Image[count];
            view.Dots = new Image[count];
            view.Labels = new TMP_Text[count];

            for (int i = 0; i < count; i++)
            {
                int index = i;
                RectTransform option = NonsenseUI.Rect("Option" + i, root);
                option.anchorMin = option.anchorMax = new Vector2(0f, 0.5f);
                option.pivot = new Vector2(0f, 0.5f);
                option.anchoredPosition = new Vector2(i * 94f, 0f);
                option.sizeDelta = new Vector2(88f, 24f);

                RectTransform fillRect = NonsenseUI.Rect("Fill", option);
                fillRect.anchorMin = fillRect.anchorMax = new Vector2(0f, 0.5f);
                fillRect.pivot = new Vector2(0.5f, 0.5f);
                fillRect.anchoredPosition = new Vector2(6f, 0f);
                fillRect.sizeDelta = new Vector2(12f, 12f);
                NonsenseUI.Image(fillRect, NonsenseSprites.Circle(), Color.clear, Image.Type.Simple);
                view.Fills[i] = fillRect.GetComponent<Image>();

                RectTransform ringRect = NonsenseUI.Rect("Ring", option);
                ringRect.anchorMin = ringRect.anchorMax = new Vector2(0f, 0.5f);
                ringRect.pivot = new Vector2(0.5f, 0.5f);
                ringRect.anchoredPosition = new Vector2(6f, 0f);
                ringRect.sizeDelta = new Vector2(12f, 12f);
                NonsenseUI.Image(ringRect, NonsenseSprites.CircleRing(5f), theme.TextTertiary, Image.Type.Simple);
                view.Rings[i] = ringRect.GetComponent<Image>();

                RectTransform dotRect = NonsenseUI.Rect("Dot", option);
                dotRect.anchorMin = dotRect.anchorMax = new Vector2(0f, 0.5f);
                dotRect.pivot = new Vector2(0.5f, 0.5f);
                dotRect.anchoredPosition = new Vector2(6f, 0f);
                dotRect.sizeDelta = new Vector2(5f, 5f);
                NonsenseUI.Image(dotRect, NonsenseSprites.Circle(), theme.SelectionText, Image.Type.Simple);
                view.Dots[i] = dotRect.GetComponent<Image>();

                RectTransform labelRect = NonsenseUI.Rect("Label", option);
                labelRect.anchorMin = new Vector2(0f, 0f);
                labelRect.anchorMax = new Vector2(1f, 1f);
                labelRect.pivot = new Vector2(0.5f, 0.5f);
                labelRect.offsetMin = new Vector2(17f, 0f);
                labelRect.offsetMax = new Vector2(0f, 0f);
                view.Labels[i] = NonsenseUI.Text(labelRect, options[i], 11.5f, theme.TextSecondary, TextAlignmentOptions.Left);

                RectTransform hover = NonsenseUI.Rect("Hover", option);
                NonsenseUI.Stretch(hover, 0f, 0f, 1f, 1f);
                Image hoverImage = NonsenseUI.Image(hover, NonsenseSprites.Rounded(5), theme.RowHover, Image.Type.Sliced);
                hoverImage.transform.SetAsFirstSibling();
                hoverImage.gameObject.SetActive(false);

                window.Register(
                    option,
                    NonsenseLayerGroup.Content,
                    () =>
                    {
                        view.Set?.Invoke(index);
                        view.Refresh();
                    },
                    hover: h =>
                    {
                        hoverImage.gameObject.SetActive(h);
                        view.Labels[index].color = h || index == view.Get() ? theme.TextPrimary : theme.TextSecondary;
                    });
            }

            view.Refresh();
            return view;
        }

        public static NonsenseDropdownView Dropdown(
            NonsenseWindow window,
            NonsenseTheme theme,
            RectTransform parent,
            string[] options,
            Func<int> get,
            Action<int> set)
        {
            RectTransform root = NonsenseUI.Rect("Dropdown", parent);
            root.sizeDelta = new Vector2(140f, 26f);
            var view = new NonsenseDropdownView
            {
                Root = root,
                Options = options,
                Get = get,
                Set = set,
                Theme = theme
            };

            RectTransform background = NonsenseUI.Rect("Background", root);
            NonsenseUI.Stretch(background);
            NonsenseUI.Image(background, NonsenseSprites.Rounded(6), theme.FieldBg, Image.Type.Sliced);
            RectTransform border = NonsenseUI.Rect("Border", background);
            NonsenseUI.Stretch(border);
            NonsenseUI.Outline(border, theme.FieldBorder, 6);

            RectTransform hover = NonsenseUI.Rect("Hover", root);
            NonsenseUI.Stretch(hover);
            view.Hover = NonsenseUI.Image(hover, NonsenseSprites.Rounded(6), theme.RowHover, Image.Type.Sliced);
            view.Hover.gameObject.SetActive(false);

            RectTransform labelRect = NonsenseUI.Rect("Label", root);
            NonsenseUI.Stretch(labelRect, 10f, 22f, 0f, 0f);
            view.Label = NonsenseUI.Text(labelRect, string.Empty, 11.5f, theme.TextPrimary, TextAlignmentOptions.Left);

            RectTransform chevron = NonsenseUI.Rect("Chevron", root);
            chevron.anchorMin = chevron.anchorMax = new Vector2(1f, 0.5f);
            chevron.pivot = new Vector2(1f, 0.5f);
            chevron.anchoredPosition = new Vector2(-8f, 0f);
            chevron.sizeDelta = new Vector2(9f, 9f);
            NonsenseUI.Image(chevron, NonsenseIcons.Get(NonsenseIcon.ChevronDown), theme.TextSecondary, Image.Type.Simple);

            window.Register(
                root,
                NonsenseLayerGroup.Content,
                () => window.OpenDropdown(view),
                hover: h => view.Hover.gameObject.SetActive(h));

            view.Refresh();
            return view;
        }

        public static NonsenseSearchField Search(
            NonsenseWindow window,
            RectTransform parent,
            NonsenseTheme theme,
            Action<string> changed)
        {
            RectTransform root = NonsenseUI.Rect("Search", parent);
            root.sizeDelta = new Vector2(140f, 28f);
            var field = new NonsenseSearchField { Root = root };
            field.Configure(theme, changed);

            RectTransform background = NonsenseUI.Rect("Background", root);
            NonsenseUI.Stretch(background);
            field.Background = NonsenseUI.Image(background, NonsenseSprites.Rounded(6), theme.FieldBg, Image.Type.Sliced);

            RectTransform border = NonsenseUI.Rect("Border", root);
            NonsenseUI.Stretch(border);
            field.Border = NonsenseUI.Outline(border, theme.FieldBorder, 6);

            RectTransform icon = NonsenseUI.Rect("Icon", root);
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.anchoredPosition = new Vector2(9f, 0f);
            icon.sizeDelta = new Vector2(12f, 12f);
            NonsenseUI.Image(icon, NonsenseIcons.Get(NonsenseIcon.Search), theme.TextSecondary, Image.Type.Simple);

            RectTransform textRect = NonsenseUI.Rect("Text", root);
            textRect.anchorMin = new Vector2(0f, 0f);
            textRect.anchorMax = new Vector2(1f, 1f);
            textRect.pivot = new Vector2(0.5f, 0.5f);
            textRect.offsetMin = new Vector2(26f, 1f);
            textRect.offsetMax = new Vector2(-24f, -1f);
            field.TextRect = textRect;
            field.Text = NonsenseUI.Text(textRect, string.Empty, 11.5f, theme.TextPrimary, TextAlignmentOptions.Left);
            field.Text.richText = false;

            RectTransform placeholder = NonsenseUI.Rect("Placeholder", root);
            placeholder.anchorMin = new Vector2(0f, 0f);
            placeholder.anchorMax = new Vector2(1f, 1f);
            placeholder.pivot = new Vector2(0.5f, 0.5f);
            placeholder.offsetMin = new Vector2(26f, 1f);
            placeholder.offsetMax = new Vector2(-24f, -1f);
            field.Placeholder = NonsenseUI.Text(placeholder, "Search", 11.5f, theme.TextTertiary, TextAlignmentOptions.Left);
            field.Placeholder.richText = false;

            RectTransform clear = NonsenseUI.Rect("Clear", root);
            clear.anchorMin = clear.anchorMax = new Vector2(1f, 0.5f);
            clear.pivot = new Vector2(1f, 0.5f);
            clear.anchoredPosition = new Vector2(-6f, 0f);
            clear.sizeDelta = new Vector2(18f, 18f);
            field.ClearRoot = clear;
            RectTransform clearIcon = NonsenseUI.Center("Icon", clear, 0f, 0f, 8f, 8f);
            NonsenseUI.Image(clearIcon, NonsenseIcons.Get(NonsenseIcon.Close), theme.TextSecondary, Image.Type.Simple);
            Image clearHover = HoverOverlay(clear, 5, theme);

            field.Interactable = window.Register(
                root,
                NonsenseLayerGroup.Chrome,
                () => window.FocusSearch(field),
                hover: h =>
                {
                    if (!field.Focused && field.Border != null)
                        field.Border.color = h ? theme.TextSecondary : theme.FieldBorder;
                });
            field.ClearInteractable = window.Register(
                clear,
                NonsenseLayerGroup.Chrome,
                () => field.SetQuery(string.Empty),
                hover: h => clearHover.gameObject.SetActive(h));

            field.SetQuery(string.Empty, false);
            field.SetFocused(false);
            return field;
        }

        public static NonsenseTextField TextField(
            NonsenseWindow window,
            RectTransform parent,
            NonsenseTheme theme,
            string placeholder,
            int maxLength,
            Func<string> get,
            Action<string> changed)
        {
            RectTransform root = NonsenseUI.Rect("TextField", parent);
            root.sizeDelta = new Vector2(140f, 26f);
            var field = new NonsenseTextField { Root = root, MaxLength = maxLength };

            RectTransform background = NonsenseUI.Rect("Background", root);
            NonsenseUI.Stretch(background);
            field.Background = NonsenseUI.Image(background, NonsenseSprites.Rounded(6), theme.FieldBg, Image.Type.Sliced);

            RectTransform border = NonsenseUI.Rect("Border", root);
            NonsenseUI.Stretch(border);
            field.Border = NonsenseUI.Outline(border, theme.FieldBorder, 6);

            RectTransform textRect = NonsenseUI.Rect("Text", root);
            NonsenseUI.Stretch(textRect, 9f, 9f, 1f, 1f);
            field.Text = NonsenseUI.Text(textRect, string.Empty, 11.5f, theme.TextPrimary, TextAlignmentOptions.Left);
            field.Text.richText = false;

            RectTransform placeholderRect = NonsenseUI.Rect("Placeholder", root);
            NonsenseUI.Stretch(placeholderRect, 9f, 9f, 1f, 1f);
            field.Placeholder = NonsenseUI.Text(
                placeholderRect, placeholder, 11.5f, theme.TextTertiary, TextAlignmentOptions.Left);
            field.Placeholder.richText = false;

            field.Configure(theme, get, changed);
            field.Interactable = window.Register(
                root,
                NonsenseLayerGroup.Content,
                () => window.FocusTextField(field),
                hover: h =>
                {
                    if (!field.Focused && field.Border != null)
                        field.Border.color = h ? theme.TextSecondary : theme.FieldBorder;
                });

            return field;
        }

        private static Image HoverOverlay(RectTransform parent, int radius, NonsenseTheme theme)
        {
            RectTransform hover = NonsenseUI.Rect("Hover", parent);
            NonsenseUI.Stretch(hover);
            Image image = NonsenseUI.Image(hover, NonsenseSprites.Rounded(radius), theme.HoverTint, Image.Type.Sliced);
            image.gameObject.SetActive(false);
            return image;
        }
    }
}
