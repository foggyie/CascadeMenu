using System;
using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Flight;
using NonsenseMenu.Patches;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// What the ArrayList and watermark show: the mods that are on (longest name
    /// first, like a classic array list) with their category, and a watermark
    /// line. Shared by the uGUI overlay (macOS window / Glass Handheld), the
    /// Dear ImGui overlay and the Enabled Mods tab.
    /// </summary>
    internal static class ArrayListData
    {
        internal struct Entry
        {
            public string Name;
            public string Category;
        }

        private static readonly List<Entry> Entries = new List<Entry>();
        private static float _next;
        private static int _version;
        private static float _fps;
        private static float _fpsTime;
        private static int _fpsFrames;

        /// <summary>Goes up every time the set of enabled mods changes.</summary>
        internal static int Version
        {
            get
            {
                Refresh();
                return _version;
            }
        }

        internal static IReadOnlyList<Entry> Active
        {
            get
            {
                Refresh();
                return Entries;
            }
        }

        /// <summary>Call once per frame (cheap) so the FPS reading stays right.</summary>
        internal static void TickFps()
        {
            _fpsFrames++;
            _fpsTime += Time.unscaledDeltaTime;
            if (_fpsTime < 0.5f) return;
            _fps = _fpsFrames / _fpsTime;
            _fpsFrames = 0;
            _fpsTime = 0f;
        }

        internal static string Watermark()
        {
            int ping = NonsenseMenu.Mods.Player.PlayerActions.LocalPing();
            return PluginInfo.DisplayVersion + "  ·  " + Mathf.RoundToInt(_fps) + " fps" +
                   (ping >= 0 ? "  ·  " + ping + " ms" : string.Empty) +
                   "  ·  " + DateTime.Now.ToString("h:mm tt");
        }

        /// <summary>Short category name for a mod ("Movement", "Visual", ...).</summary>
        internal static string CategoryOf(Mod mod)
        {
            string category = ModRegistry.CategoryOf(mod);
            return string.IsNullOrEmpty(category) ? "Mods" : category;
        }

        private static void Refresh()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.25f;

            var fresh = new List<Entry>();
            MenuConfig config = NonsenseMenuBehaviour.Instance != null ? NonsenseMenuBehaviour.Instance.Config : null;
            if (HandLinkBlockPatch.Enabled) Add(fresh, "HandLink", "Player");
            if (JoystickFlyController.IsFlying) Add(fresh, "Fly", "Movement");
            if (config != null)
            {
                if (config.GunEnabled.Value) Add(fresh, "Gun", "Tools");
                if (config.EspEnabled.Value) Add(fresh, "ESP Box", "Visual");
                if (config.EspSkeleton.Value) Add(fresh, "Skeleton ESP", "Visual");
                if (config.EspNames.Value) Add(fresh, "Name ESP", "Visual");
                if (config.EspTracers.Value) Add(fresh, "Tracers", "Visual");
                if (config.EspChams.Value) Add(fresh, "Chams", "Visual");
                if (config.EspMarker.Value) Add(fresh, "Marker ESP", "Visual");
                if (config.EspCosmeticTags.Value) Add(fresh, "Cosmetic ESP", "Visual");
            }
            IReadOnlyList<Mod> mods = ModRegistry.DiscoveredMods;
            for (int i = 0; i < mods.Count; i++)
            {
                Mod mod = mods[i];
                if (mod == null || !mod.Enabled || !mod.IsActive || mod.Name == "GunLib") continue;
                Add(fresh, mod.Name, CategoryOf(mod));
            }
            // Longest first, then A-Z, so the list makes the classic staircase.
            fresh.Sort((a, b) => b.Name.Length != a.Name.Length ? b.Name.Length.CompareTo(a.Name.Length) : string.CompareOrdinal(a.Name, b.Name));

            bool same = fresh.Count == Entries.Count;
            for (int i = 0; same && i < fresh.Count; i++) same = fresh[i].Name == Entries[i].Name && fresh[i].Category == Entries[i].Category;
            if (same) return;
            Entries.Clear();
            Entries.AddRange(fresh);
            _version++;
        }

        private static void Add(List<Entry> list, string name, string category)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].Name == name) return;
            list.Add(new Entry { Name = name, Category = category });
        }

        internal static Color Rainbow(int index, float alpha = 1f)
        {
            Color c = Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.12f + index * 0.07f, 1f), 0.75f, 1f);
            c.a = alpha;
            return c;
        }
    }

    /// <summary>
    /// ArrayList + watermark for the macOS window and Glass Handheld styles
    /// (the Dear ImGui overlay draws its own when ImGui HUDs are on).
    /// - macOS window: dark rounded window pieces, traffic-light dots, accent bars.
    /// - Glass Handheld: frosted white glass with soft borders.
    /// - Dear ImGui style (without ImGui HUDs): flat ImGui-like boxes.
    /// On PC it is drawn on the screen itself (pinned to the corners, sharp
    /// text); in VR it floats in front of your view.
    /// </summary>
    internal sealed class ArrayListOverlay : MonoBehaviour
    {
        private const float WorldWidth = 1200f;
        private const float WorldHeight = 680f;
        private const float WorldScale = 0.0005f;
        private static readonly Vector3 CameraOffset = new Vector3(0f, 0.02f, 0.6f);

        private MenuConfig _config;
        private Canvas _canvas;
        private RectTransform _canvasRect;
        private Camera _camera;
        private bool _canvasVr;

        private RectTransform _watermark;
        private TMP_Text _watermarkText;
        private RectTransform _list;
        private readonly List<Image> _rowBars = new List<Image>();
        private int _builtVersion = -1;
        private string _builtKey;
        private float _nextText;

        internal void Initialize(MenuConfig config)
        {
            _config = config;
        }

        private int Style
        {
            get { return _config != null ? Mathf.Clamp(_config.MenuStyle.Value, 0, 3) : 0; }
        }

        /// <summary>Size setting, a bit bigger on a flat screen (pixels instead of a VR canvas).</summary>
        private float Scale
        {
            get
            {
                int size = _config != null ? Mathf.Clamp(_config.ArrayListSize.Value, 0, 2) : 1;
                float s = size == 0 ? 0.8f : size == 2 ? 1.25f : 1f;
                return _canvasVr ? s : s * 1.3f;
            }
        }

        private void LateUpdate()
        {
            if (_config == null) return;
            ArrayListData.TickFps();

            // Dear ImGui HUDs draw their own array list.
            bool want = (_config.ArrayListOn.Value || _config.WatermarkOn.Value) && !_config.UseImGuiHuds;
            if (!want)
            {
                if (_canvas != null && _canvas.gameObject.activeSelf) _canvas.gameObject.SetActive(false);
                return;
            }

            bool vr = NonsenseMenuBehaviour.IsVrActive();
            if (_canvas != null && _canvasVr != vr)
            {
                Destroy(_canvas.gameObject);
                _canvas = null;
                _builtKey = null;
            }
            if (_canvas == null && !CreateCanvas(vr)) return;
            if (!_canvas.gameObject.activeSelf) _canvas.gameObject.SetActive(true);
            if (vr) FollowCamera();

            IReadOnlyList<ArrayListData.Entry> entries = ArrayListData.Active;
            if (!_config.ArrayListOn.Value) entries = System.Array.Empty<ArrayListData.Entry>();
            string key = Style + "|" + _config.ArrayListOn.Value + "|" + _config.ArrayListSide.Value + "|" + _config.ArrayListSize.Value + "|" +
                         _config.WatermarkOn.Value + "|" + _config.ArrayListCategory.Value + "|" + Screen.width + "x" + Screen.height;
            if (_builtVersion != ArrayListData.Version || _builtKey != key)
            {
                _builtKey = key;
                Build(entries);
            }

            if (_watermarkText != null && OverlayText.Due(ref _nextText))
                _watermarkText.text = WatermarkText();

            Color accent = NonsenseTheme.Active != null ? (Color)NonsenseTheme.Active.Accent : new Color(0.49f, 0.36f, 1f);
            bool rainbow = _config.ArrayListRainbow.Value;
            for (int i = 0; i < _rowBars.Count; i++)
            {
                if (_rowBars[i] != null) _rowBars[i].color = rainbow ? ArrayListData.Rainbow(i) : accent;
            }
        }

        private bool CreateCanvas(bool vr)
        {
            _canvasVr = vr;
            if (vr)
            {
                Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
                if (camera == null) return false;
                _camera = camera;
                _canvas = OverlayCanvas.Create("NonsenseArrayList", camera, transform, 190,
                    new Vector2(WorldWidth, WorldHeight), WorldScale, CameraOffset, out _canvasRect, out _);
                return true;
            }

            // Flat screen: a real screen overlay, so the corners are the screen's corners.
            var go = new GameObject("NonsenseArrayList", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            DontDestroyOnLoad(go);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 190;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _canvasRect = (RectTransform)go.transform;
            return true;
        }

        private void FollowCamera()
        {
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null || camera == _camera) return;
            _camera = camera;
            _canvas.worldCamera = camera;
            _canvas.transform.SetParent(camera.transform, false);
            _canvasRect.localPosition = CameraOffset;
            _canvasRect.localRotation = Quaternion.identity;
        }

        private static string WatermarkText()
        {
            return "<b>Nonsense</b>  <alpha=#B0>" + ArrayListData.Watermark();
        }

        private void Build(IReadOnlyList<ArrayListData.Entry> entries)
        {
            _builtVersion = ArrayListData.Version;
            if (_watermark != null) Destroy(_watermark.gameObject);
            if (_list != null) Destroy(_list.gameObject);
            _watermark = null;
            _watermarkText = null;
            _rowBars.Clear();

            float s = Scale;
            float margin = (_canvasVr ? 16f : 18f);
            bool listRight = _config.ArrayListSide.Value == 0;
            NonsenseTheme theme = NonsenseTheme.Active;
            Color text = Style == 1 ? Color.white : theme != null ? (Color)theme.TextPrimary : Color.white;
            Color dim = new Color(text.r, text.g, text.b, 0.55f);
            string dimHex = ColorUtility.ToHtmlStringRGBA(dim);

            // ---- Watermark ---------------------------------------------------
            if (_config.WatermarkOn.Value)
            {
                _watermark = NonsenseUI.Rect("Watermark", _canvasRect);
                Vector2 corner = new Vector2(listRight ? 0f : 1f, 1f);
                _watermark.anchorMin = _watermark.anchorMax = corner;
                _watermark.pivot = corner;
                _watermark.anchoredPosition = new Vector2(listRight ? margin : -margin, -margin);
                float h = 34f * s;
                float left = 12f * s;

                // Soft shadow under the watermark.
                RectTransform shadow = NonsenseUI.Rect("Shadow", _watermark);
                NonsenseUI.Stretch(shadow, -10f, -10f, -6f, -14f);
                NonsenseUI.Image(shadow, NonsenseSprites.Shadow(10, 14), new Color(0f, 0f, 0f, 0.35f), Image.Type.Sliced).raycastTarget = false;

                RectTransform body = NonsenseUI.Rect("Body", _watermark);
                NonsenseUI.Stretch(body);
                Piece(body, true);
                if (Style == 0)
                {
                    // Traffic lights, like the macOS window.
                    Color[] dots = { new Color(1f, 0.37f, 0.34f), new Color(1f, 0.74f, 0.18f), new Color(0.16f, 0.78f, 0.25f) };
                    for (int d = 0; d < 3; d++)
                    {
                        RectTransform dot = NonsenseUI.Rect("Dot" + d, _watermark);
                        dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
                        dot.pivot = new Vector2(0f, 0.5f);
                        dot.anchoredPosition = new Vector2(left + d * 15f * s, 0f);
                        dot.sizeDelta = new Vector2(10f * s, 10f * s);
                        NonsenseUI.Image(dot, NonsenseSprites.Circle(), dots[d], Image.Type.Simple).raycastTarget = false;
                    }
                    left += 52f * s;
                }
                else
                {
                    // Accent dot (Glass) / accent strip on top (ImGui-like).
                    RectTransform mark = NonsenseUI.Rect("Accent", _watermark);
                    Image markImage;
                    if (Style == 1)
                    {
                        mark.anchorMin = mark.anchorMax = new Vector2(0f, 0.5f);
                        mark.pivot = new Vector2(0f, 0.5f);
                        mark.anchoredPosition = new Vector2(left, 0f);
                        mark.sizeDelta = new Vector2(10f * s, 10f * s);
                        markImage = NonsenseUI.Image(mark, NonsenseSprites.Circle(), Color.white, Image.Type.Simple);
                        left += 20f * s;
                    }
                    else
                    {
                        mark.anchorMin = new Vector2(0f, 1f);
                        mark.anchorMax = new Vector2(1f, 1f);
                        mark.pivot = new Vector2(0.5f, 1f);
                        mark.offsetMin = new Vector2(0f, -2f * s);
                        mark.offsetMax = Vector2.zero;
                        markImage = NonsenseUI.Image(mark, NonsenseSprites.White(), Color.white, Image.Type.Simple);
                    }
                    markImage.raycastTarget = false;
                    _rowBars.Add(markImage);
                }
                RectTransform label = NonsenseUI.Rect("Text", _watermark);
                NonsenseUI.Stretch(label, left, 12f * s, 0f, 0f);
                _watermarkText = NonsenseUI.Text(label, WatermarkText(), 13f * s, text, TextAlignmentOptions.Left);
                float width = left + _watermarkText.GetPreferredValues(_watermarkText.text, 1400f, h).x + 26f * s;
                _watermark.sizeDelta = new Vector2(Mathf.Clamp(width, 160f * s, 900f * s), h);
            }

            // ---- ArrayList ---------------------------------------------------
            _list = NonsenseUI.Rect("List", _canvasRect);
            Vector2 listCorner = new Vector2(listRight ? 1f : 0f, 1f);
            _list.anchorMin = _list.anchorMax = listCorner;
            _list.pivot = listCorner;
            _list.anchoredPosition = new Vector2(listRight ? -margin : margin, -margin);
            _list.sizeDelta = new Vector2(500f * s, 900f * s);

            bool showCategory = _config.ArrayListCategory.Value;
            float rowH = 24f * s;
            float gap = Style == 2 ? 0f : 3f * s;
            float y = 0f;
            for (int i = 0; i < entries.Count && i < 22; i++)
            {
                ArrayListData.Entry entry = entries[i];
                string content = showCategory
                    ? entry.Name + "  <size=78%><color=#" + dimHex + ">" + entry.Category + "</color></size>"
                    : entry.Name;

                RectTransform row = NonsenseUI.Rect("Row" + i, _list);
                row.anchorMin = row.anchorMax = listCorner;
                row.pivot = listCorner;
                Piece(row, false);
                RectTransform label = NonsenseUI.Rect("Text", row);
                NonsenseUI.Stretch(label, (listRight ? 10f : 13f) * s, (listRight ? 13f : 10f) * s, 0f, 0f);
                TMP_Text t = NonsenseUI.Text(label, content, 12f * s, text,
                    listRight ? TextAlignmentOptions.Right : TextAlignmentOptions.Left, Style != 1);
                float w = t.GetPreferredValues(content, 900f, rowH).x + 28f * s;
                row.sizeDelta = new Vector2(w, rowH);
                row.anchoredPosition = new Vector2(0f, -y);

                // Accent bar on the outer edge.
                RectTransform bar = NonsenseUI.Rect("Bar", row);
                bar.anchorMin = new Vector2(listRight ? 1f : 0f, 0f);
                bar.anchorMax = new Vector2(listRight ? 1f : 0f, 1f);
                bar.pivot = new Vector2(listRight ? 1f : 0f, 0.5f);
                bar.anchoredPosition = new Vector2(listRight ? -2f * s : 2f * s, 0f);
                bar.sizeDelta = new Vector2(3f * s, Style == 2 ? 0f : -8f * s);
                Image barImage = NonsenseUI.Image(bar, Style == 2 ? NonsenseSprites.White() : NonsenseSprites.Rounded(2),
                    Color.white, Style == 2 ? Image.Type.Simple : Image.Type.Sliced);
                barImage.raycastTarget = false;
                _rowBars.Add(barImage);
                y += rowH + gap;
            }
            if (entries.Count > 22)
            {
                RectTransform more = NonsenseUI.Rect("More", _list);
                more.anchorMin = more.anchorMax = listCorner;
                more.pivot = listCorner;
                more.sizeDelta = new Vector2(200f * s, rowH);
                more.anchoredPosition = new Vector2(0f, -y);
                NonsenseUI.Text(more, "+" + (entries.Count - 22) + " more", 11f * s, dim,
                    listRight ? TextAlignmentOptions.Right : TextAlignmentOptions.Left);
            }
        }

        /// <summary>The background of one piece, in the look of the current menu style.</summary>
        private void Piece(RectTransform rect, bool big)
        {
            switch (Style)
            {
                case 1: // Glass Handheld: frosted white glass
                {
                    NonsenseUI.Panel(rect, new Color(1f, 1f, 1f, 0.16f), big ? 12 : 8).raycastTarget = false;
                    RectTransform border = NonsenseUI.Rect("Border", rect);
                    NonsenseUI.Stretch(border);
                    NonsenseUI.Outline(border, new Color(1f, 1f, 1f, 0.35f), big ? 12 : 8).raycastTarget = false;
                    break;
                }
                case 2: // Dear ImGui look: flat dark box
                    NonsenseUI.Panel(rect, new Color(0.06f, 0.06f, 0.075f, 0.9f), 2).raycastTarget = false;
                    break;
                default: // macOS window: dark rounded window piece with a soft border
                {
                    NonsenseTheme theme = NonsenseTheme.Active;
                    Color window = theme != null ? (Color)theme.ToastBg : new Color(0.08f, 0.08f, 0.1f, 0.9f);
                    window.a = Mathf.Max(window.a, 0.88f);
                    NonsenseUI.Panel(rect, window, big ? 10 : 7).raycastTarget = false;
                    RectTransform border = NonsenseUI.Rect("Border", rect);
                    NonsenseUI.Stretch(border);
                    Color line = theme != null ? (Color)theme.ToastBorder : new Color(1f, 1f, 1f, 0.12f);
                    NonsenseUI.Outline(border, line, big ? 10 : 7).raycastTarget = false;
                    break;
                }
            }
        }
    }
}
