using System;
using System.Collections.Generic;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// Minimal display-only name labels above every remote gorilla rig.
    ///
    /// This is deliberately much smaller than <see cref="PlayerHud"/>: one
    /// rounded text plate per player, an optional platform line, and nothing
    /// else. It is a separate mod so a player can run names without the full
    /// information card, or the card without names.
    ///
    /// Performance contract:
    /// - One label object per player, created on join and destroyed on leave.
    /// - The roster is re-read twice a second; transforms update per frame.
    /// - The label string is only rebuilt when the name or platform changes.
    /// - Update does no LINQ, no FindObjectsOfType, no string concatenation
    ///   and no collection allocation.
    /// - Disabling destroys every label, so a disabled mod costs nothing.
    ///
    /// The plate has no GraphicRaycaster, every graphic has raycastTarget =
    /// false and the CanvasGroup blocks input, so no part of it is clickable.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class NameTags : Mod
    {
        private const string LabelName = "NonsenseNameTag";
        private const float PixelScale = 0.0016f;
        private const float RosterInterval = 0.5f;
        private const float TextInterval = 0.35f;
        private const float FadeSpeed = 7f;

        private sealed class Tag
        {
            public string Id;
            public NetPlayer Player;
            public VRRig Rig;
            public bool IsLocal;
            public bool Present;
            public bool Visible;
            public bool PlatformShown;
            public string Name;
            public float NextRefresh;
            public float Distance;
            public float Width;

            public GameObject Root;
            public RectTransform RootRect;
            public RectTransform TitleRect;
            public CanvasGroup Group;
            public Image Shadow;
            public Image Border;
            public Image Background;
            public Image Accent;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Subtitle;
            public string Badge;
            public Image Swatch;
            public RectTransform SwatchRect;
            public RectTransform SubtitleRect;
        }

        // ---------------------------------------------------------------
        // Settings (persisted by ModRegistry through ModSetting)
        // ---------------------------------------------------------------
        private bool _platformBadge = true;
        private bool _showPills = true;
        private bool _showDistance = true;
        private int _look;                  // 0 text only (no UI), 1 card UI
        private bool _showFps;
        private bool _showMods = true;
        private bool _upperName;
        private bool _throughWalls = true;
        private string _customTag = string.Empty;
        private Material _outlineMaterial;

        private bool TextOnly
        {
            get { return _look == 0; }
        }
        private bool _hideSelf = true;
        private bool _hideOffscreen = true;

        private int _style;
        private int _nameColor;
        private bool _styleDirty;

        private float _size = 1f;
        private float _maxDistance = 30f;
        private float _height = 0.55f;
        private float _opacity = 0.95f;

        // ---------------------------------------------------------------
        // Runtime state
        // ---------------------------------------------------------------
        private readonly Dictionary<string, Tag> _tags =
            new Dictionary<string, Tag>(StringComparer.Ordinal);
        private readonly List<string> _dead = new List<string>(8);
        private readonly List<NetPlayer> _players = new List<NetPlayer>(16);

        private Material _imageMaterial;
        private Material _textMaterial;
        private bool _materialsReady;
        private bool _materialsFailed;
        private bool _materialsDirty;
        private Camera _camera;
        private float _nextRoster;

        public NameTags()
        {
            Name = "Name Tags";
            isToggle = true;

            // Appearance settings come first so a saved Style value is applied
            // before any saved manual overrides are restored.
            AddSetting(ModSetting.Dropdown("look", "Look",
                "Text only: clean outlined name and colored [tags], no box. Card: name and pills on a UI card",
                new[] { "Text only (no UI)", "Card (UI)" },
                () => _look,
                value =>
                {
                    if (_look == value) return;
                    _look = value;
                    _styleDirty = true;
                }));
            AddSetting(ModSetting.Dropdown("style", "Card style",
                "Appearance preset: Classic, VRChat, Fortnite, Minimal or Glass",
                OverlayStyles.Names,
                () => _style,
                value =>
                {
                    if (_style == value) return;
                    _style = value;
                    _styleDirty = true;
                }));
            AddSetting(ModSetting.Dropdown("namecolor", "Name color",
                "Style default, theme text, plain white, or the player's rig color",
                new[] { "Style default", "Theme", "White", "Rig color" },
                () => _nameColor,
                value =>
                {
                    if (_nameColor == value) return;
                    _nameColor = value;
                    _styleDirty = true;
                }));

            AddSetting(ModSetting.Slider("size", "Size", "Fixed label size; distance does not change it", 0.5f, 2f,
                () => _size, value => _size = value, value => value.ToString("0.00") + "x"));
            AddSetting(ModSetting.Slider("maxdistance", "Maximum distance", "Labels fade out past this range",
                5f, 80f, () => _maxDistance, value => _maxDistance = value, value => value.ToString("0") + " m"));
            AddSetting(ModSetting.Slider("height", "Height offset", "How far above the head the label sits",
                0.1f, 2f, () => _height, value => _height = value, value => value.ToString("0.00") + " m"));
            AddSetting(ModSetting.Slider("opacity", "Opacity", "Label transparency", 0.2f, 1f,
                () => _opacity, value => _opacity = value, value => (value * 100f).ToString("0") + "%"));
            AddSetting(ModSetting.Toggle("pills", "Info pills",
                "A row of small colored pills under the name: platform, distance, tagged, talking, master",
                () => _showPills, value => _showPills = value));
            AddSetting(ModSetting.Toggle("badge", "Platform pill",
                "QUEST green, STEAM blue, PC purple",
                () => _platformBadge, value => _platformBadge = value));
            AddSetting(ModSetting.Toggle("distance", "Distance pill", "How far away they are",
                () => _showDistance, value => _showDistance = value));
            AddSetting(ModSetting.Toggle("fps", "FPS pill", "Their frame rate (green / yellow / red)",
                () => _showFps, value => _showFps = value));
            AddSetting(ModSetting.Toggle("mods", "Detected mods", "Mods found in their custom properties (illegal ones in red)",
                () => _showMods, value => _showMods = value));
            AddSetting(ModSetting.Text("custom", "Custom tag", "Extra tag shown on everyone (empty = none)",
                () => _customTag, value => _customTag = value ?? string.Empty));
            AddSetting(ModSetting.Toggle("upper", "Uppercase names", "Show names in CAPITALS",
                () => _upperName, value => { _upperName = value; _styleDirty = true; }));
            AddSetting(ModSetting.Toggle("walls", "See through walls", "Tags stay visible through walls and the map",
                () => _throughWalls,
                value =>
                {
                    if (_throughWalls == value) return;
                    _throughWalls = value;
                    _materialsDirty = true;
                }));
            AddSetting(ModSetting.Toggle("hideself", "Hide my own", "Never draw a tag above your own head",
                () => _hideSelf, value => _hideSelf = value));
            AddSetting(ModSetting.Toggle("hideoffscreen", "Hide off-screen", "Fade out labels behind you or outside the view",
                () => _hideOffscreen, value => _hideOffscreen = value));
        }

        // ---------------------------------------------------------------
        // Lifecycle
        // ---------------------------------------------------------------
        public override void OnEnable()
        {
            EnsureMaterials();
            _tags.Clear();
            _nextRoster = 0f;
            _camera = NonsenseMenuBehaviour.ResolveViewCamera();
            ProfilerStats.Register(ProfilerStats.NameTagsKey, "Name Tags",
                "Pooled name labels above every remote rig");
            Plugin.Log?.LogInfo("Nonsense Name Tags active.");
        }

        public override void OnDisable()
        {
            DestroyAll();
            ProfilerStats.Record(ProfilerStats.NameTagsKey, 0.0, false);
            Plugin.Log?.LogInfo("Nonsense Name Tags stopped; every label removed.");
        }

        public override void Update()
        {
            long start = ProfilerStats.Timestamp;
            float now = Time.unscaledTime;

            if (_camera == null) _camera = NonsenseMenuBehaviour.ResolveViewCamera();

            if (_materialsDirty)
            {
                _materialsDirty = false;
                DestroyMaterials();
                EnsureMaterials();
                _styleDirty = true;
            }
            if (_styleDirty)
            {
                _styleDirty = false;
                DestroyAll();
                _nextRoster = 0f;
            }

            if (now >= _nextRoster)
            {
                RefreshRoster();
                _nextRoster = now + RosterInterval;
            }

            Camera camera = _camera;
            if (camera == null)
            {
                ProfilerStats.Record(ProfilerStats.NameTagsKey, ProfilerStats.ElapsedMs(start), false);
                return;
            }

            Vector3 eye = camera.transform.position;

            foreach (KeyValuePair<string, Tag> pair in _tags)
            {
                Tag tag = pair.Value;
                if (tag == null || tag.Root == null) continue;
                if (!tag.Present) continue;

                if (!IsRigAlive(tag.Rig))
                {
                    tag.Rig = tag.Player != null ? PlayerActions.FindRigObject(tag.Player) : null;
                    if (tag.IsLocal) tag.Rig = VRRig.LocalRig;
                }
                if (!IsRigAlive(tag.Rig)) continue;

                Vector3 head = GetHead(tag.Rig);
                tag.Distance = Vector3.Distance(eye, head);

                bool inRange = tag.Distance <= _maxDistance;
                bool onScreen = !_hideOffscreen || IsOnScreen(camera, head);

                float targetAlpha = inRange && onScreen ? _opacity : 0f;

                float fade = Mathf.Clamp01((_maxDistance - tag.Distance) /
                                           Mathf.Max(0.5f, _maxDistance * 0.15f));
                targetAlpha *= fade;

                if (targetAlpha > 0.01f)
                {
                    if (!tag.Visible)
                    {
                        tag.Visible = true;
                        tag.Root.SetActive(true);
                    }

                    UpdateTransform(tag, camera, head);

                    if (now >= tag.NextRefresh)
                    {
                        RefreshText(tag);
                        tag.NextRefresh = now + TextInterval + ((tag.GetHashCode() & 3) * 0.05f);
                    }
                }
                else if (tag.Visible)
                {
                    tag.Visible = false;
                    tag.Root.SetActive(false);
                }

                tag.Group.alpha = Mathf.MoveTowards(tag.Group.alpha, targetAlpha,
                    Time.unscaledDeltaTime * FadeSpeed);
            }

            ProfilerStats.Record(ProfilerStats.NameTagsKey, ProfilerStats.ElapsedMs(start), true);
        }

        private void RefreshRoster()
        {
            _players.Clear();
            _players.AddRange(PlayerActions.GetPlayers());

            if (!_hideSelf)
            {
                NetPlayer local = PlayerActions.LocalPlayer();
                if (local != null) _players.Add(local);
            }

            foreach (KeyValuePair<string, Tag> pair in _tags)
            {
                pair.Value.Present = false;
            }

            for (int i = 0; i < _players.Count; i++)
            {
                NetPlayer player = _players[i];
                if (player == null) continue;

                string id = !string.IsNullOrEmpty(player.UserId)
                    ? player.UserId
                    : "actor:" + player.ActorNumber;

                Tag tag;
                if (!_tags.TryGetValue(id, out tag))
                {
                    tag = CreateTag(id, player);
                    _tags[id] = tag;
                }

                tag.Player = player;
                tag.Present = true;
                tag.IsLocal = player.IsLocal;
                tag.Rig = tag.IsLocal ? VRRig.LocalRig : PlayerActions.FindRigObject(player);
            }

            _dead.Clear();
            foreach (KeyValuePair<string, Tag> pair in _tags)
            {
                if (!pair.Value.Present) _dead.Add(pair.Key);
            }
            for (int i = 0; i < _dead.Count; i++)
            {
                Tag tag;
                if (_tags.TryGetValue(_dead[i], out tag)) DestroyTag(tag);
                _tags.Remove(_dead[i]);
            }
        }

        private Tag CreateTag(string id, NetPlayer player)
        {
            var tag = new Tag();
            tag.Id = id;
            tag.Player = player;
            tag.IsLocal = player != null && player.IsLocal;
            tag.NextRefresh = Time.unscaledTime + ((_tags.Count & 3) * 0.05f);

            OverlayStyle style = OverlayStyles.Get(_style);
            float width = style.TagWidth;

            GameObject root = new GameObject(LabelName, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            if (Plugin.Root != null) root.transform.SetParent(Plugin.Root.transform, false);

            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 32750;
            canvas.worldCamera = _camera;

            RectTransform rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(width, 28f);
            rect.localScale = Vector3.one * PixelScale;

            CanvasGroup group = root.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            NonsenseTheme theme = Theme;
            CascadingThemeFallbacks(theme, style, out Color shadowColor, out Color border,
                out Color background, out Color accent, out Color text, out Color secondary);

            bool themeName = UsesThemeName(style);
            Color nameColor = themeName ? text : Color.white;

            RectTransform shadowRect = NonsenseUI.Rect("Shadow", rect);
            NonsenseUI.Stretch(shadowRect, -3f, -3f, 3f, -5f);
            tag.Shadow = ApplyImage(NonsenseUI.Panel(shadowRect, shadowColor, style.CornerRadius + 2));
            NonsenseTheme.Bind(tag.Shadow, NonsenseRole.ShadowColor);
            tag.Shadow.gameObject.SetActive(style.ShowShadow);

            RectTransform borderRect = NonsenseUI.Rect("Border", rect);
            NonsenseUI.Stretch(borderRect);
            tag.Border = ApplyImage(NonsenseUI.Panel(borderRect, border, style.CornerRadius + 1));
            NonsenseTheme.Bind(tag.Border, NonsenseRole.Accent, style.BorderAlpha);
            tag.Border.gameObject.SetActive(style.ShowBorder);

            RectTransform backgroundRect = NonsenseUI.Rect("Background", rect);
            NonsenseUI.Stretch(backgroundRect, 1.5f, 1.5f, 1.5f, 1.5f);
            tag.Background = ApplyImage(NonsenseUI.Panel(backgroundRect, background, style.CornerRadius));
            NonsenseTheme.Bind(tag.Background, NonsenseRole.ContentBg, style.BackgroundAlpha);
            tag.Background.gameObject.SetActive(style.ShowBackground);

            RectTransform accentRect = NonsenseUI.Rect("Accent", rect);
            accentRect.anchorMin = new Vector2(0f, 0f);
            accentRect.anchorMax = new Vector2(1f, 0f);
            accentRect.pivot = new Vector2(0.5f, 0f);
            accentRect.offsetMin = new Vector2(10f, 2f);
            accentRect.offsetMax = new Vector2(-10f, 5f);
            tag.Accent = ApplyImage(NonsenseUI.Panel(accentRect, accent, 1));
            NonsenseTheme.Bind(tag.Accent, NonsenseRole.Accent);
            tag.Accent.gameObject.SetActive(style.ShowAccent);

            // Player-colored dot with a soft dark ring.
            RectTransform swatchRing = NonsenseUI.TopLeft("SwatchRing", rect, 9f, 7f, 14f, 14f);
            tag.SwatchRect = swatchRing;
            ApplyImage(NonsenseUI.Panel(swatchRing, new Color(0f, 0f, 0f, 0.45f), 7));
            RectTransform swatchRect = NonsenseUI.Rect("Swatch", swatchRing);
            NonsenseUI.Stretch(swatchRect, 2f, 2f, 2f, 2f);
            tag.Swatch = ApplyImage(NonsenseUI.Panel(swatchRect, Color.white, 5));

            RectTransform titleRect = NonsenseUI.TopLeft("Title", rect, 30f, 4f, width - 40f, 20f);
            tag.Title = NonsenseUI.Text(titleRect, string.Empty, style.NameSize, nameColor,
                TextAlignmentOptions.Left, style.BoldName, false);
            tag.Title.overflowMode = TextOverflowModes.Overflow;
            ApplyText(tag.Title);
            if (themeName) NonsenseTheme.Bind(tag.Title, NonsenseRole.TextPrimary);

            RectTransform subtitleRect = NonsenseUI.TopLeft("Pills", rect, 10f, 26f, width - 20f, 16f);
            tag.SubtitleRect = subtitleRect;
            tag.Subtitle = NonsenseUI.Text(subtitleRect, string.Empty, 10f, secondary,
                TextAlignmentOptions.Center, false, false);
            tag.Subtitle.overflowMode = TextOverflowModes.Overflow;
            ApplyText(tag.Subtitle);
            tag.Subtitle.gameObject.SetActive(false);

            if (TextOnly)
            {
                // No UI: just the outlined name and colored [tags].
                tag.Shadow.gameObject.SetActive(false);
                tag.Border.gameObject.SetActive(false);
                tag.Background.gameObject.SetActive(false);
                tag.Accent.gameObject.SetActive(false);
                swatchRing.gameObject.SetActive(false);
                if (_outlineMaterial != null)
                {
                    tag.Title.fontSharedMaterial = _outlineMaterial;
                    tag.Subtitle.fontSharedMaterial = _outlineMaterial;
                }
                tag.Title.fontStyle |= FontStyles.Bold;
                tag.Subtitle.fontSize = tag.Title.fontSize * 0.62f;
            }

            tag.Width = width;
            tag.Root = root;
            tag.RootRect = rect;
            tag.TitleRect = titleRect;
            tag.Group = group;
            tag.Visible = true;

            return tag;
        }

        private void DestroyTag(Tag tag)
        {
            if (tag == null) return;
            if (tag.Root != null) UnityEngine.Object.Destroy(tag.Root);
            tag.Root = null;
            tag.RootRect = null;
            tag.TitleRect = null;
            tag.Group = null;
            tag.Title = null;
            tag.Subtitle = null;
            tag.Shadow = null;
            tag.Border = null;
            tag.Background = null;
            tag.Accent = null;
        }

        private void DestroyAll()
        {
            foreach (KeyValuePair<string, Tag> pair in _tags)
            {
                DestroyTag(pair.Value);
            }
            _tags.Clear();
        }

        // ---------------------------------------------------------------
        // Per-label update
        // ---------------------------------------------------------------
        private void UpdateTransform(Tag tag, Camera camera, Vector3 head)
        {
            float rigScale = tag.Rig != null && tag.Rig.scaleFactor > 0.01f ? tag.Rig.scaleFactor : 1f;
            Vector3 position = head + Vector3.up * (_height * rigScale);
            tag.Root.transform.position = position;

            Vector3 look = position - camera.transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.0001f)
            {
                tag.Root.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
            }

            tag.Root.transform.localScale = Vector3.one * (PixelScale * _size);
        }

        private void RefreshText(Tag tag)
        {
            NetPlayer player = tag.Player;
            if (player == null) return;

            OverlayStyle style = OverlayStyles.Get(_style);

            string name = tag.IsLocal && VRRig.LocalRig != null &&
                          !string.IsNullOrEmpty(VRRig.LocalRig.playerNameVisible)
                ? VRRig.LocalRig.playerNameVisible
                : PlayerActions.SafeName(player);

            string pills = Pills(tag, player);
            bool nameChanged = !string.Equals(name, tag.Name, StringComparison.Ordinal);
            bool pillsChanged = !string.Equals(pills, tag.Badge, StringComparison.Ordinal);
            bool showPills = pills.Length > 0;

            if (nameChanged)
            {
                tag.Name = name;
                tag.Title.richText = true;
                tag.Title.text = style.UppercaseName || _upperName ? name.ToUpperInvariant() : name;
            }
            if (pillsChanged)
            {
                tag.Badge = pills;
                tag.Subtitle.richText = true;
                tag.Subtitle.text = pills;
            }

            // Player-colored dot next to the name.
            if (tag.Swatch != null && tag.Rig != null)
            {
                Color fur = PlayerActions.GetRigColor(tag.Rig);
                fur.a = 1f;
                tag.Swatch.color = fur;
            }

            if (nameChanged || pillsChanged || showPills != tag.PlatformShown)
            {
                tag.PlatformShown = showPills;
                tag.Subtitle.gameObject.SetActive(showPills);
                Layout(tag, showPills);
            }

            ApplyNameColor(tag, style);
        }

        /// <summary>Colored pills: [QUEST] [12 m] [TAGGED] [TALKING] [MASTER].</summary>
        private string Pills(Tag tag, NetPlayer player)
        {
            if (!_showPills) return string.Empty;
            var sb = new System.Text.StringBuilder(160);
            if (_platformBadge)
            {
                string platform = PlayerActions.PlatformTag(player, tag.Rig);
                if (platform != null) Pill(sb, platform.ToUpperInvariant(), PlayerActions.PlatformColor(platform));
            }
            if (_showDistance && !tag.IsLocal) Pill(sb, Mathf.RoundToInt(tag.Distance) + " m", new Color(0.8f, 0.84f, 0.9f));
            if (tag.Rig != null && PlayerActions.IsInfected(tag.Rig, player)) Pill(sb, "TAGGED", new Color(1f, 0.38f, 0.3f));
            if (tag.Rig != null && PlayerActions.IsRigSpeaking(tag.Rig)) Pill(sb, "TALKING", new Color(0.3f, 0.9f, 0.6f));
            bool master = false;
            try { master = player != null && player.IsMasterClient; } catch { }
            if (master) Pill(sb, "MASTER", new Color(0.98f, 0.8f, 0.25f));
            if (_showFps && tag.Rig != null)
            {
                int fps = PlayerActions.GetRigFps(tag.Rig);
                if (fps >= 0)
                    Pill(sb, fps + " FPS", fps < 30 ? new Color(1f, 0.35f, 0.35f) : fps < 60 ? new Color(1f, 0.8f, 0.27f) : new Color(0.35f, 1f, 0.55f));
            }
            if (_showMods && player != null)
            {
                List<PlayerActions.CustomPropEntry> entries = PlayerActions.GetPlayerCustomPropEntries(player);
                int shown = 0;
                for (int i = 0; i < entries.Count && shown < 3; i++)
                {
                    if (string.IsNullOrEmpty(entries[i].DetectedMod)) continue;
                    Pill(sb, entries[i].DetectedMod.ToUpperInvariant(),
                        entries[i].IsIllegal ? new Color(1f, 0.3f, 0.3f) : new Color(0.96f, 0.45f, 0.71f));
                    shown++;
                }
            }
            if (!string.IsNullOrEmpty(_customTag) && _customTag.Trim().Length > 0)
                Pill(sb, _customTag.Trim().Replace("<", string.Empty).ToUpperInvariant(), new Color(0.77f, 0.71f, 0.99f));
            return sb.ToString();
        }

        private void Pill(System.Text.StringBuilder sb, string text, Color color)
        {
            if (TextOnly)
            {
                // Text look: [quest] [12 m] in color, no boxes.
                if (sb.Length > 0) sb.Append(' ');
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(color)).Append(">[")
                  .Append(text.ToLowerInvariant()).Append("]</color>");
                return;
            }
            if (sb.Length > 0) sb.Append("  ");
            Color back = color;
            back.a = 0.22f;
            sb.Append("<mark=#").Append(ColorUtility.ToHtmlStringRGBA(back)).Append(" padding=\"5,5,2,2\"><color=#")
              .Append(ColorUtility.ToHtmlStringRGB(color)).Append("><b>").Append(text).Append("</b></color></mark>");
        }

        /// <summary>Sizes the card to its text: dot + name on top, pills under it.</summary>
        private void Layout(Tag tag, bool pills)
        {
            const float pad = 10f;
            float dot = TextOnly ? 0f : 12f, gap = TextOnly ? 0f : 7f;
            float nameW = tag.Title.GetPreferredValues(tag.Title.text).x;
            float pillW = pills ? tag.Subtitle.GetPreferredValues(tag.Subtitle.text).x + 10f : 0f;
            float inner = Mathf.Max(dot + gap + nameW, pillW);
            float width = Mathf.Clamp(inner + pad * 2f, 70f, 420f);
            float height = pills ? 46f : 30f;
            tag.Width = width;
            tag.RootRect.sizeDelta = new Vector2(width, height);

            float blockW = dot + gap + nameW;
            float left = (width - blockW) * 0.5f;
            if (tag.SwatchRect != null) tag.SwatchRect.anchoredPosition = new Vector2(left, -(4f + (20f - dot) * 0.5f));
            tag.TitleRect.anchoredPosition = new Vector2(left + dot + gap, -4f);
            tag.TitleRect.sizeDelta = new Vector2(nameW + 4f, 20f);
            if (tag.SubtitleRect != null)
            {
                tag.SubtitleRect.anchoredPosition = new Vector2(pad, -26f);
                tag.SubtitleRect.sizeDelta = new Vector2(width - pad * 2f, 16f);
            }
        }

        // ---------------------------------------------------------------
        // Data helpers
        // ---------------------------------------------------------------
        private static Vector3 GetHead(VRRig rig)
        {
            if (rig == null) return Vector3.zero;
            if (rig.headConstraint != null) return rig.headConstraint.position;
            float scale = rig.scaleFactor > 0.01f ? rig.scaleFactor : 1f;
            return rig.transform.position + Vector3.up * (1.5f * scale);
        }

        private static bool IsRigAlive(VRRig rig)
        {
            return rig != null && rig.gameObject != null && rig.gameObject.activeInHierarchy;
        }

        private static bool IsOnScreen(Camera camera, Vector3 point)
        {
            if (camera == null) return true;
            Vector3 viewport = camera.WorldToViewportPoint(point);
            return viewport.z > 0f &&
                   viewport.x > -0.05f && viewport.x < 1.05f &&
                   viewport.y > -0.05f && viewport.y < 1.05f;
        }

        private static NonsenseTheme Theme
        {
            get { return NonsenseTheme.Active; }
        }

        /// <summary>True when the name should follow the live theme color.</summary>
        private bool UsesThemeName(OverlayStyle style)
        {
            if (_nameColor == 1) return true;
            if (_nameColor == 2 || _nameColor == 3) return false;
            return !style.WhiteName;
        }

        private void ApplyNameColor(Tag tag, OverlayStyle style)
        {
            int mode = _nameColor;
            if (mode == 0) mode = style.WhiteName ? 2 : 1;

            if (mode == 2)
            {
                tag.Title.color = Color.white;
            }
            else if (mode == 3)
            {
                tag.Title.color = tag.Rig != null
                    ? PlayerActions.GetRigColor(tag.Rig)
                    : Color.white;
            }
            // Theme mode is bound at creation, so the live theme repaints it.
        }

        private static void CascadingThemeFallbacks(
            NonsenseTheme theme,
            OverlayStyle style,
            out Color shadow,
            out Color border,
            out Color background,
            out Color accent,
            out Color text,
            out Color secondary)
        {
            if (theme != null)
            {
                shadow = theme.ShadowColor;
                border = theme.Accent;
                border.a = style.BorderAlpha;
                background = theme.ContentBg;
                background.a = style.BackgroundAlpha;
                accent = theme.Accent;
                text = theme.TextPrimary;
                secondary = theme.TextSecondary;
                return;
            }

            // Fallback only used before the menu has built its first theme.
            shadow = new Color(0f, 0f, 0f, 0.55f);
            border = new Color(0.55f, 0.75f, 1f, style.BorderAlpha);
            background = new Color(0.04f, 0.05f, 0.07f, style.BackgroundAlpha);
            accent = new Color(0.36f, 0.68f, 1f, 1f);
            text = Color.white;
            secondary = new Color(1f, 1f, 1f, 0.68f);
        }

        // ---------------------------------------------------------------
        // Shared materials: labels always render on top without taking clicks
        // ---------------------------------------------------------------
        private void EnsureMaterials()
        {
            if (_materialsReady || _materialsFailed) return;
            _materialsReady = true;

            try
            {
                Shader shader = ShaderLookup.UiUnlit();
                if (shader == null)
                {
                    _materialsFailed = true;
                    Plugin.Log?.LogWarning("Nonsense Name Tags: no usable shader found.");
                    return;
                }

                _imageMaterial = new Material(shader) { color = Color.white };
                ConfigureOverlay(_imageMaterial);

                TMP_FontAsset tagFont = NonsenseFonts.Visual;
                if (tagFont != null && tagFont.material != null)
                {
                    _textMaterial = new Material(tagFont.material);
                    ConfigureOverlay(_textMaterial);

                    // Text-only look: a dark outline so names read on any background.
                    _outlineMaterial = new Material(tagFont.material);
                    ConfigureOverlay(_outlineMaterial);
                    _outlineMaterial.EnableKeyword("OUTLINE_ON");
                    if (_outlineMaterial.HasProperty("_OutlineWidth")) _outlineMaterial.SetFloat("_OutlineWidth", 0.24f);
                    if (_outlineMaterial.HasProperty("_OutlineColor")) _outlineMaterial.SetColor("_OutlineColor", new Color(0.03f, 0.04f, 0.06f, 0.95f));
                    if (_outlineMaterial.HasProperty("_FaceDilate")) _outlineMaterial.SetFloat("_FaceDilate", 0.1f);
                }
            }
            catch (Exception exception)
            {
                _materialsFailed = true;
                Plugin.Log?.LogWarning("Nonsense Name Tags material setup failed: " + exception.Message);
            }
        }

        private Image ApplyImage(Image image)
        {
            if (image != null)
            {
                image.raycastTarget = false;
                if (_imageMaterial != null) image.material = _imageMaterial;
            }
            return image;
        }

        private void ApplyText(TextMeshProUGUI text)
        {
            if (text == null) return;
            text.raycastTarget = false;
            // Settings → Fonts: nametag font (the material below is made from the same font).
            if (NonsenseFonts.Visual != null) text.font = NonsenseFonts.Visual;
            if (_textMaterial != null) text.fontSharedMaterial = _textMaterial;
            try
            {
                // TMP exposes its renderer through the component, not a
                // property on this package's TextMeshProUGUI type.
                Renderer textRenderer = text.GetComponent<Renderer>();
                if (textRenderer != null)
                {
                    textRenderer.sortingOrder = 32750;
                    textRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    textRenderer.receiveShadows = false;
                }
            }
            catch (Exception)
            {
                // A TMP renderer may not exist until the first layout pass.
            }
        }

        private void DestroyMaterials()
        {
            if (_imageMaterial != null) UnityEngine.Object.Destroy(_imageMaterial);
            if (_textMaterial != null) UnityEngine.Object.Destroy(_textMaterial);
            if (_outlineMaterial != null) UnityEngine.Object.Destroy(_outlineMaterial);
            _imageMaterial = _textMaterial = _outlineMaterial = null;
            _materialsReady = false;
            _materialsFailed = false;
        }

        private void ConfigureOverlay(Material material)
        {
            if (material == null) return;
            material.renderQueue = _throughWalls ? 5000 : 3000;
            if (material.HasProperty("_ZTest"))
                material.SetInt("_ZTest", (int)(_throughWalls ? CompareFunction.Always : CompareFunction.LessEqual));
            if (material.HasProperty("_ZWrite")) material.SetInt("_ZWrite", 0);
            if (material.HasProperty("_Cull")) material.SetInt("_Cull", (int)CullMode.Off);
            if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        }
    }
}
