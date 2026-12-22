using System;
using System.Collections.Generic;
using System.Text;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NonsenseMenu.Mods.Fun
{
    /// <summary>
    /// Custom Board: recolours every board in the map and can swap what the
    /// Message of the Day and Welcome / Code of Conduct boards say for live
    /// stats, the players in your room or your own text. Only you see it.
    ///
    /// Every board: the boards are drawn in one piece with their frames, so
    /// BoardScreenTracer finds the exact screen area under each board's or
    /// sign's text (by the screen's colour in the shared texture) and lays a
    /// coloured copy of it a hair in front. A main board whose shape can't be
    /// read gets a flat panel behind its text instead. Frames keep their look;
    /// the computer is never touched.
    ///
    /// Colours fade smoothly to a new pick (rainbow flows), and come from a
    /// colour wheel or presets. Everything is put back when the mod turns off.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class CustomBoardMod : Mod
    {
        private static readonly string[] ColorNames =
        {
            "Game default", "Green", "Cyan", "Blue", "Purple", "Pink", "Red", "Orange", "Yellow", "White", "Black", "Rainbow", "Colour wheel"
        };
        private static readonly string[] ColorHex =
        {
            "", "#39FF14", "#22D3EE", "#3B82F6", "#A855F7", "#EC4899", "#FF3B3B", "#F59E0B", "#FDE047", "#FFFFFF", "#0B0B10", "", ""
        };
        private const int RainbowIndex = 11;
        private const int WheelIndex = 12;

        private static readonly string[] BoardNames = { "Message of the Day board", "Welcome / Code of Conduct board", "Both boards" };
        private static readonly string[] ContentNames = { "Game default", "Live stats", "Players in room", "Custom text" };

        private int _boardColor = WheelIndex;
        private Color _boardWheel = new Color(0.12f, 0.16f, 0.23f);
        private int _textColor = 9;
        private Color _textWheel = Color.white;
        private float _fade = 0.35f;
        private int _which = 2;
        private int _content = 1;
        private string _heading = "NONSENSE";
        private string _custom = "HELLO FROM NONSENSE";

        private static readonly AccessTools.FieldRef<PlayFabTitleDataTextDisplay, TextMeshPro> TextBoxRef =
            AccessTools.FieldRefAccess<PlayFabTitleDataTextDisplay, TextMeshPro>("textBox");
        private static readonly AccessTools.FieldRef<PlayFabTitleDataTextDisplay, string> KeyRef =
            AccessTools.FieldRefAccess<PlayFabTitleDataTextDisplay, string>("playfabKey");
        private static readonly AccessTools.FieldRef<GorillaScoreBoard, TextMeshPro> ScoreTextRef =
            AccessTools.FieldRefAccess<GorillaScoreBoard, TextMeshPro>("boardText");

        private sealed class SavedText
        {
            public string Text;
            public Color Color;
            public bool Gradient;
            public bool OverrideTags;
            public bool Rich;
            public Material Material;
            public Material Instance;   // our copy with a white face colour
        }

        // What we changed, so it can be put back.
        private readonly Dictionary<TMP_Text, SavedText> _savedText = new Dictionary<TMP_Text, SavedText>();
        private readonly List<GameObject> _panels = new List<GameObject>();
        private float _padding = 0.03f;
        private readonly List<KeyValuePair<TMP_Text, string>> _texts = new List<KeyValuePair<TMP_Text, string>>();    // text, key
        private readonly List<KeyValuePair<TMP_Text, string>> _headings = new List<KeyValuePair<TMP_Text, string>>(); // title, "MOTD" / "COC"
        private Material _flat;
        private float _nextScan;
        private float _nextText;
        private float _started;
        private string _found = "-";

        // Smooth colours: what is shown now, fading toward the pick.
        private Color _boardShown;
        private readonly Color _boardOriginal = new Color(0.08f, 0.36f, 0.1f);
        private bool _boardStarted;
        private Color _textShown = Color.white;
        private bool _textStarted;

        public CustomBoardMod()
        {
            Name = "Custom Board";
            isToggle = true;

            AddSetting(ModSetting.Dropdown("boardColor", "Board colour",
                "Colour of every board in the map (Game default leaves them alone)",
                ColorNames, () => _boardColor, v => _boardColor = v));
            AddSetting(ModSetting.Color("boardWheel", "Board colour wheel",
                "Pick any board colour (switches Board colour to Colour wheel)",
                () => _boardWheel, v => { _boardWheel = v; _boardColor = WheelIndex; }));
            AddSetting(ModSetting.Dropdown("which", "Board text to change",
                "Which board's text to replace (the colour still goes on every board)",
                BoardNames, () => _which, v => { RestoreText(); _which = v; _nextText = 0f; }));
            AddSetting(ModSetting.Dropdown("content", "Board shows",
                "Game default, live stats (room, players, ping, FPS...), the players in your room, or your own text",
                ContentNames, () => _content, v => { if (v == 0) RestoreText(); _content = v; _nextText = 0f; }));
            AddSetting(ModSetting.Text("heading", "Heading",
                "Replaces the board titles while the board shows something else",
                () => _heading, v => { _heading = v ?? string.Empty; _nextText = 0f; }));
            AddSetting(ModSetting.Text("custom", "Custom text",
                "Shown when Board shows is Custom text. Use \\n for a new line.",
                () => _custom, v => { _custom = v ?? string.Empty; _nextText = 0f; }));
            AddSetting(ModSetting.Dropdown("textColor", "Text colour", "Colour of the board text",
                ColorNames, () => _textColor, v => _textColor = v));
            AddSetting(ModSetting.Color("textWheel", "Text colour wheel",
                "Pick any text colour (switches Text colour to Colour wheel)",
                () => _textWheel, v => { _textWheel = v; _textColor = WheelIndex; }));
            AddSetting(ModSetting.Slider("fade", "Colour fade",
                "How long a colour change takes to blend in", 0f, 2f,
                () => _fade, v => _fade = v, v => v <= 0.01f ? "instant" : v.ToString("0.00") + " s"));
            AddSetting(ModSetting.Slider("padding", "Panel margin",
                "For boards whose shape can't be read: how far the colour reaches past the text", 0f, 0.15f,
                () => _padding, v => { _padding = v; _nextScan = 0f; }, v => Mathf.RoundToInt(v * 100f) + " cm"));
            AddSetting(ModSetting.Info("found", "Boards found", "Boards in the scene right now (only you see the changes)",
                () => _found));
        }

        public override void OnEnable()
        {
            _started = Time.unscaledTime;
            _nextScan = 0f;
            _nextText = 0f;
            _boardStarted = false;
            _textStarted = false;
            _signature = 0;
        }

        public override void OnDisable()
        {
            ClearPanels();
            RestoreText();
            _texts.Clear();
            _headings.Clear();
            BoardScreenTracer.ClearCache();
            if (_flat != null) UnityEngine.Object.Destroy(_flat);
            _flat = null;
        }

        public override void Update()
        {
            float now = Time.unscaledTime;
            try
            {
                if (now >= _nextScan)
                {
                    _nextScan = now + 4f;
                    Scan();
                }

                // Exponential fade: reaches the new colour in about "fade" seconds.
                float t = _fade <= 0.01f ? 1f : 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime / _fade);
                UpdateBoardColor(t);

                if (now >= _nextText)
                {
                    _nextText = now + 0.5f;
                    ApplyText();
                }
                UpdateTextColor(t);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Custom Board: " + exception.Message);
            }
        }

        // ------------------------------------------------------------------
        // Finding the boards
        // ------------------------------------------------------------------

        private void Scan()
        {
            _texts.Clear();
            var keys = new List<string>();
            foreach (PlayFabTitleDataTextDisplay display in UnityEngine.Object.FindObjectsByType<PlayFabTitleDataTextDisplay>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (display == null) continue;
                TextMeshPro box = TextBoxRef(display);
                string key = KeyRef(display) ?? string.Empty;
                if (box == null) continue;
                _texts.Add(new KeyValuePair<TMP_Text, string>(box, key));
                if (!keys.Contains(key)) keys.Add(key);
            }

            // The board titles are plain text: "MESSAGE OF THE DAY" and "WELCOME TO GORILLA TAG".
            _headings.Clear();
            // One search for every text, used for the titles and the signs below.
            TMP_Text[] allTexts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (TMP_Text text in allTexts)
            {
                if (text == null) continue;
                string current = _savedText.TryGetValue(text, out SavedText saved) ? saved.Text : text.text;
                if (string.IsNullOrEmpty(current) || current.Length > 80) continue;
                if (current.IndexOf("MESSAGE OF THE DAY", StringComparison.OrdinalIgnoreCase) >= 0)
                    _headings.Add(new KeyValuePair<TMP_Text, string>(text, "MOTD"));
                else if (current.IndexOf("WELCOME TO GORILLA TAG", StringComparison.OrdinalIgnoreCase) >= 0)
                    _headings.Add(new KeyValuePair<TMP_Text, string>(text, "COC"));
            }

            // The main boards: the two boards, the scoreboards and the level screens.
            var important = new List<Transform>();
            foreach (KeyValuePair<TMP_Text, string> t in _texts) if (t.Key != null) important.Add(t.Key.transform);
            foreach (KeyValuePair<TMP_Text, string> t in _headings) if (t.Key != null) important.Add(t.Key.transform);
            foreach (GorillaScoreBoard board in UnityEngine.Object.FindObjectsByType<GorillaScoreBoard>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                TextMeshPro text = board != null ? ScoreTextRef(board) : null;
                if (text != null) important.Add(text.transform);
            }
            foreach (GorillaLevelScreen screen in UnityEngine.Object.FindObjectsByType<GorillaLevelScreen>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (screen != null) important.Add(screen.transform);
            }

            // Every other text in the world marks a board or sign too (not players' name tags, not our menus).
            var signs = new List<Transform>();
            foreach (TMP_Text t in allTexts)
                if (t != null && t is TextMeshPro) signs.Add(t.transform);
            foreach (UnityEngine.UI.Text t in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t == null) continue;
                Canvas canvas = t.canvas;
                if (canvas != null && canvas.renderMode == RenderMode.WorldSpace) signs.Add(t.transform);
            }

            // Only rebuild when the set of boards changed (a new map loaded, a sign appeared).
            int signature = 17;
            foreach (Transform a in important) signature = signature * 31 + (a != null ? a.GetInstanceID() : 0);
            foreach (Transform a in signs) signature = signature * 31 + (a != null ? a.GetInstanceID() : 0);
            signature = signature * 31 + Mathf.RoundToInt(_padding * 1000f);
            if (signature != _signature || _panels.Exists(p => p == null))
            {
                _signature = signature;
                BuildPanels(important, signs);
            }
            else
            {
                // Nothing changed: look again less often (each scan searches the whole scene,
                // which shows as a small hitch in VR).
                _nextScan = Time.unscaledTime + 12f;
            }
            _found = _panels.Count + " boards · text: " + (keys.Count > 0 ? string.Join(", ", keys) : "none") +
                     " · " + _headings.Count + " titles";
        }

        private int _signature;

        private bool Wanted(string key)
        {
            bool motd = key.IndexOf("MOTD", StringComparison.OrdinalIgnoreCase) >= 0;
            bool coc = key.IndexOf("COC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       key.IndexOf("Conduct", StringComparison.OrdinalIgnoreCase) >= 0;
            switch (_which)
            {
                case 0: return motd;
                case 1: return coc;
                default: return motd || coc;
            }
        }

        // ------------------------------------------------------------------
        // Board colour (every board): a panel just behind each board's text
        // ------------------------------------------------------------------

        /// <summary>
        /// The boards are drawn as one piece with their frames (one shared
        /// texture), so recolouring the mesh would paint the frames too. Instead a
        /// flat panel the size of the board's text area sits a hair behind the text.
        /// </summary>
        private void BuildPanels(List<Transform> important, List<Transform> signs)
        {
            ClearPanels();
            if (important.Count == 0 && signs.Count == 0) return;

            Transform computerTransform = null;
            Renderer computerRenderer = null;
            try
            {
                GorillaNetworking.GorillaComputer c = GorillaNetworking.GorillaComputer.instance;
                if (c != null && c.computerScreenRenderer != null)
                {
                    computerRenderer = c.computerScreenRenderer;
                    computerTransform = computerRenderer.transform;
                }
            }
            catch { }

            // Trace the real screen shape under every text: it fits each board exactly.
            MeshRenderer[] renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var done = new HashSet<string>();
            var untraced = new List<Transform>();
            var all = new List<Transform>(important);
            foreach (Transform s in signs) if (!all.Contains(s)) all.Add(s);
            Material material = PanelMaterial();
            bool visible = _boardColor != 0 || _boardStarted;
            foreach (Transform anchor in all)
            {
                if (anchor == null) continue;
                if (Plugin.Root != null && anchor.IsChildOf(Plugin.Root.transform)) continue;
                if (anchor.GetComponentInParent<VRRig>() != null) continue;
                // The computer, its keyboard and buttons are never coloured.
                bool main = important.Contains(anchor);
                if (computerTransform != null && Vector3.Distance(anchor.position, computerTransform.position) < (main ? 0.6f : 1.6f)) continue;
                if (!main && IsButton(anchor)) continue;

                Vector3 point = anchor.position;
                var rect = anchor as RectTransform;
                if (rect != null) point = rect.TransformPoint(rect.rect.center);

                int before = _panels.Count;
                BoardScreenTracer.Result result = BoardScreenTracer.Trace(point, renderers, computerRenderer, done, material, _panels);
                for (int i = before; i < _panels.Count; i++) _panels[i].SetActive(visible);
                if (result == BoardScreenTracer.Result.Failed && main) untraced.Add(anchor);
            }
            if (untraced.Count > 0) BuildRectPanels(untraced, computerTransform);
        }

        /// <summary>A key or button label (anything a hand presses), checked a few parents up.</summary>
        private static bool IsButton(Transform t)
        {
            for (int depth = 0; t != null && depth < 4; depth++, t = t.parent)
            {
                foreach (MonoBehaviour b in t.GetComponents<MonoBehaviour>())
                {
                    if (b == null) continue;
                    for (Type type = b.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                    {
                        string name = type.Name;
                        if (name.IndexOf("Button", StringComparison.Ordinal) >= 0 ||
                            name.IndexOf("Key", StringComparison.Ordinal) >= 0 ||
                            name.IndexOf("Touch", StringComparison.Ordinal) >= 0) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Fallback for a main board whose shape can't be read: a flat panel the
        /// size of its text area just behind the text.
        /// </summary>
        private void BuildRectPanels(List<Transform> anchors, Transform computer)
        {
            // Every text on the map that could belong to a board (3D text and canvas text).
            var texts = new List<RectTransform>();
            foreach (TMP_Text t in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (t != null) texts.Add(t.rectTransform);
            foreach (UnityEngine.UI.Text t in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (t != null) texts.Add(t.rectTransform);

            var corners = new Vector3[4];
            var made = new List<KeyValuePair<Transform, Rect>>();
            foreach (Transform anchor in anchors)
            {
                if (anchor == null) continue;
                Vector3 origin = anchor.position, right = anchor.right, up = anchor.up, normal = anchor.forward;
                if (computer != null && Vector3.Distance(origin, computer.position) < 0.6f) continue;

                // Already covered by a panel on the same board.
                bool covered = false;
                foreach (KeyValuePair<Transform, Rect> m in made)
                {
                    if (Vector3.Dot(m.Key.forward, normal) < 0.97f) continue;
                    Vector3 d = origin - m.Key.position;
                    if (Mathf.Abs(Vector3.Dot(d, m.Key.forward)) > 0.06f) continue;
                    if (m.Value.Contains(new Vector2(Vector3.Dot(d, m.Key.right), Vector3.Dot(d, m.Key.up)))) { covered = true; break; }
                }
                if (covered) continue;

                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                foreach (RectTransform rt in texts)
                {
                    if (rt == null) continue;
                    Vector3 d = rt.position - origin;
                    if (d.sqrMagnitude > 0.85f * 0.85f) continue;
                    if (Mathf.Abs(Vector3.Dot(rt.forward, normal)) < 0.97f) continue;   // same facing
                    if (Mathf.Abs(Vector3.Dot(d, normal)) > 0.06f) continue;           // same plane
                    if (computer != null && Vector3.Distance(rt.position, computer.position) < 0.6f) continue;
                    rt.GetWorldCorners(corners);
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 p = corners[c] - origin;
                        float x = Vector3.Dot(p, right), y = Vector3.Dot(p, up);
                        minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                        minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                    }
                }
                if (minX > maxX) continue;
                float pad = _padding;
                minX -= pad; minY -= pad; maxX += pad; maxY += pad;
                float w = maxX - minX, h = maxY - minY;
                if (w < 0.05f || h < 0.05f || w > 3.5f || h > 3.5f) continue;

                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "NonsenseBoardPanel";
                UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
                quad.transform.rotation = anchor.rotation;
                // Text is read from its -Z side, so "behind the text" is +Z.
                quad.transform.position = origin + right * ((minX + maxX) * 0.5f) + up * ((minY + maxY) * 0.5f) + normal * 0.0012f;
                quad.transform.localScale = new Vector3(w, h, 1f);
                var renderer = quad.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sharedMaterial = PanelMaterial();
                quad.SetActive(_boardColor != 0 || _boardStarted);
                _panels.Add(quad);
                made.Add(new KeyValuePair<Transform, Rect>(anchor, Rect.MinMaxRect(minX, minY, maxX, maxY)));
            }
        }

        private Material PanelMaterial()
        {
            if (_flat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                _flat = new Material(shader) { name = "Nonsense Board" };
                SetFlat(_boardShown);
            }
            return _flat;
        }

        private void SetFlat(Color color)
        {
            if (_flat == null) return;
            if (_flat.HasProperty("_BaseColor")) _flat.SetColor("_BaseColor", color);
            if (_flat.HasProperty("_Color")) _flat.SetColor("_Color", color);
        }

        private void ClearPanels()
        {
            foreach (GameObject panel in _panels)
            {
                if (panel == null) continue;
                // Traced screens own their mesh; the fallback quads share Unity's built-in one.
                MeshFilter filter = panel.GetComponent<MeshFilter>();
                if (panel.name == "NonsenseBoardScreen" && filter != null && filter.sharedMesh != null)
                    UnityEngine.Object.Destroy(filter.sharedMesh);
                UnityEngine.Object.Destroy(panel);
            }
            _panels.Clear();
        }

        private void UpdateBoardColor(float t)
        {
            bool want = _boardColor != 0;
            if (!want && !_boardStarted) { ShowPanels(false); return; }

            if (!_boardStarted)
            {
                // Fade in from the boards' green.
                _boardShown = _boardOriginal;
                _boardStarted = true;
            }
            Color target = want ? PickColor(_boardColor, _boardWheel) : _boardOriginal;
            _boardShown = Color.Lerp(_boardShown, target, t);
            PanelMaterial();
            SetFlat(_boardShown);
            ShowPanels(true);

            // Faded back to the game's look: take the panels away.
            if (!want && Close(_boardShown, _boardOriginal))
            {
                _boardStarted = false;
                ShowPanels(false);
            }
        }

        private void ShowPanels(bool show)
        {
            foreach (GameObject panel in _panels)
                if (panel != null && panel.activeSelf != show) panel.SetActive(show);
        }

        private static bool Close(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;
        }

        // ------------------------------------------------------------------
        // Text (only the two boards)
        // ------------------------------------------------------------------

        private void ApplyText()
        {
            if (_content == 0)
            {
                RestoreText();
                return;
            }
            string body = BuildBody();
            for (int i = 0; i < _texts.Count; i++)
            {
                TMP_Text text = _texts[i].Key;
                if (text == null || !Wanted(_texts[i].Value)) continue;
                Set(text, body);
            }
            if (!string.IsNullOrEmpty(_heading))
            {
                string heading = _heading.Replace("\\n", "\n");
                for (int i = 0; i < _headings.Count; i++)
                {
                    TMP_Text text = _headings[i].Key;
                    if (text != null && Wanted(_headings[i].Value)) Set(text, heading);
                }
            }
        }

        private void UpdateTextColor(float t)
        {
            if (_savedText.Count == 0) { _textStarted = false; return; }
            Color target = PickColor(_textColor == 0 ? 9 : _textColor, _textWheel);
            if (!_textStarted)
            {
                _textShown = target;
                _textStarted = true;
            }
            _textShown = Color.Lerp(_textShown, target, t);
            foreach (KeyValuePair<TMP_Text, SavedText> pair in _savedText)
            {
                if (pair.Key != null && pair.Key.color != _textShown) pair.Key.color = _textShown;
            }
        }

        /// <summary>
        /// Sets a board text. Its colour goes on the text itself (with a white copy
        /// of its font material), because some boards ignore colour tags.
        /// </summary>
        private void Set(TMP_Text text, string value)
        {
            SavedText saved;
            if (!_savedText.TryGetValue(text, out saved))
            {
                saved = new SavedText
                {
                    Text = text.text,
                    Color = text.color,
                    Gradient = text.enableVertexGradient,
                    OverrideTags = text.overrideColorTags,
                    Rich = text.richText,
                    Material = text.fontSharedMaterial
                };
                _savedText[text] = saved;
            }
            else if (text.text != value && text.text != saved.Text)
            {
                saved.Text = text.text; // the game updated it meanwhile
            }

            if (saved.Instance == null && saved.Material != null)
            {
                saved.Instance = new Material(saved.Material) { name = "Nonsense Board Text" };
                if (saved.Instance.HasProperty(ShaderUtilities.ID_FaceColor)) saved.Instance.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
            }
            if (saved.Instance != null && text.fontSharedMaterial != saved.Instance) text.fontSharedMaterial = saved.Instance;
            if (text.enableVertexGradient) text.enableVertexGradient = false;
            if (text.overrideColorTags) text.overrideColorTags = false;
            if (!text.richText) text.richText = true;   // the player list colours each name
            if (text.text != value) text.text = value;
        }

        private void RestoreText()
        {
            foreach (KeyValuePair<TMP_Text, SavedText> pair in _savedText)
            {
                TMP_Text text = pair.Key;
                SavedText saved = pair.Value;
                if (text != null)
                {
                    if (saved.Material != null) text.fontSharedMaterial = saved.Material;
                    text.enableVertexGradient = saved.Gradient;
                    text.overrideColorTags = saved.OverrideTags;
                    text.richText = saved.Rich;
                    text.color = saved.Color;
                    text.text = saved.Text;
                }
                if (saved.Instance != null) UnityEngine.Object.Destroy(saved.Instance);
            }
            _savedText.Clear();
        }

        private string BuildBody()
        {
            switch (_content)
            {
                case 2: return PlayersText();
                case 3: return (_custom ?? string.Empty).Replace("\\n", "\n");
                default: return StatsText();
            }
        }

        private string StatsText()
        {
            var sb = new StringBuilder(256);
            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            sb.Append("ROOM: ").Append(inRoom ? (net.RoomName ?? "?") : "NOT IN A ROOM").Append('\n');
            if (inRoom)
            {
                int players = PlayerActions.GetRemoteRigs().Count + 1;
                sb.Append("PLAYERS: ").Append(players).Append('\n');
                sb.Append("PING: ").Append(PlayerActions.LocalPing()).Append(" MS\n");
            }
            sb.Append("FPS: ").Append(Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.smoothDeltaTime))).Append('\n');
            sb.Append("MODS ON: ").Append(ModRegistry.ActiveCount).Append('\n');
            float session = Time.unscaledTime - _started;
            sb.Append("BOARD ON FOR: ").Append(Mathf.FloorToInt(session / 60f)).Append("M ").Append(Mathf.FloorToInt(session % 60f)).Append("S\n");
            sb.Append("TIME: ").Append(DateTime.Now.ToString("HH:mm"));
            return sb.ToString();
        }

        private static string PlayersText()
        {
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return "NOT IN A ROOM";
            var sb = new StringBuilder(256);
            sb.Append("PLAYERS IN ").Append(net.RoomName ?? "ROOM").Append('\n');
            NetPlayer local = PlayerActions.LocalPlayer();
            if (local != null) sb.Append(PlayerActions.SafeName(local)).Append(" (YOU)\n");
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            for (int i = 0; i < rigs.Count && i < 12; i++)
            {
                VRRig rig = rigs[i];
                if (rig == null) continue;
                NetPlayer player = NonsenseMenu.Mods.Tools.GunLibController.GetPlayerFromRig(rig);
                string name = player != null ? PlayerActions.SafeName(player) : rig.playerNameVisible;
                string hex = ColorUtility.ToHtmlStringRGB(PlayerActions.GetRigColor(rig));
                sb.Append("<color=#").Append(hex).Append(">#</color> ").Append(name ?? "PLAYER").Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        // ------------------------------------------------------------------

        private static Color PickColor(int index, Color wheel)
        {
            if (index == RainbowIndex) return Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.12f, 1f), 0.8f, 1f);
            if (index == WheelIndex) return wheel;
            string hex = index > 0 && index < ColorHex.Length ? ColorHex[index] : "#FFFFFF";
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }
    }
}
