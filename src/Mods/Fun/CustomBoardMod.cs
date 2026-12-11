using System;
using System.Collections.Generic;
using System.Text;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Player;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace CascadeMenu.Mods.Fun
{
    /// <summary>
    /// Custom Board: recolours every board in the map and can swap what the
    /// Message of the Day and Welcome / Code of Conduct boards say for live
    /// stats, the players in your room or your own text. Only you see it.
    ///
    /// Every board: the faces behind those two boards' texts and the
    /// scoreboards are found first, then every other surface that uses the
    /// same screen material, so all the boards around the map change together.
    /// The computer screen is never touched.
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
        private string _heading = "CASCADE";
        private string _custom = "HELLO FROM CASCADE";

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
        private readonly Dictionary<Renderer, Material[]> _savedMaterials = new Dictionary<Renderer, Material[]>();
        private readonly Dictionary<TMP_Text, SavedText> _savedText = new Dictionary<TMP_Text, SavedText>();
        private readonly List<Renderer> _boards = new List<Renderer>();
        private readonly List<KeyValuePair<TMP_Text, string>> _texts = new List<KeyValuePair<TMP_Text, string>>();    // text, key
        private readonly List<KeyValuePair<TMP_Text, string>> _headings = new List<KeyValuePair<TMP_Text, string>>(); // title, "MOTD" / "COC"
        private readonly HashSet<string> _boardMaterials = new HashSet<string>();
        private Material _flat;
        private float _nextScan;
        private float _nextText;
        private float _started;
        private string _found = "-";

        // Smooth colours: what is shown now, fading toward the pick.
        private Color _boardShown;
        private Color _boardOriginal = new Color(0.1f, 0.45f, 0.1f);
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
        }

        public override void OnDisable()
        {
            RestoreColors();
            RestoreText();
            _boards.Clear();
            _texts.Clear();
            _headings.Clear();
            _boardMaterials.Clear();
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
            foreach (TMP_Text text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (text == null) continue;
                string current = _savedText.TryGetValue(text, out SavedText saved) ? saved.Text : text.text;
                if (string.IsNullOrEmpty(current) || current.Length > 80) continue;
                if (current.IndexOf("MESSAGE OF THE DAY", StringComparison.OrdinalIgnoreCase) >= 0)
                    _headings.Add(new KeyValuePair<TMP_Text, string>(text, "MOTD"));
                else if (current.IndexOf("WELCOME TO GORILLA TAG", StringComparison.OrdinalIgnoreCase) >= 0)
                    _headings.Add(new KeyValuePair<TMP_Text, string>(text, "COC"));
            }

            // Seeds: the faces behind those boards' texts, the scoreboards and level screens.
            var anchors = new List<Vector3>();
            foreach (KeyValuePair<TMP_Text, string> t in _texts) if (t.Key != null) anchors.Add(t.Key.transform.position);
            foreach (KeyValuePair<TMP_Text, string> t in _headings) if (t.Key != null) anchors.Add(t.Key.transform.position);
            foreach (GorillaScoreBoard board in UnityEngine.Object.FindObjectsByType<GorillaScoreBoard>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                TextMeshPro text = board != null ? ScoreTextRef(board) : null;
                if (text != null) anchors.Add(text.transform.position);
            }

            Renderer computerScreen = null;
            try
            {
                GorillaNetworking.GorillaComputer computer = GorillaNetworking.GorillaComputer.instance;
                if (computer != null) computerScreen = computer.computerScreenRenderer;
            }
            catch { }

            MeshRenderer[] all = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var seeds = new List<Renderer>();
            foreach (GorillaLevelScreen screen in UnityEngine.Object.FindObjectsByType<GorillaLevelScreen>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                Renderer r = screen != null ? screen.GetComponent<Renderer>() : null;
                if (r != null) seeds.Add(r);
            }
            FindFaces(all, anchors, computerScreen, seeds);

            // Every other board: anything board-sized using the same screen material.
            // Only single-material faces count, so a frame's wood or metal never spreads.
            _boardMaterials.Clear();
            foreach (Renderer seed in seeds)
            {
                Material[] mats = OriginalMaterials(seed);
                if (mats.Length == 1 && mats[0] != null) _boardMaterials.Add(BaseName(mats[0]));
            }
            _boards.Clear();
            int matched = 0;
            foreach (MeshRenderer r in all)
            {
                if (r == null || r == computerScreen || r.GetComponent<TMP_Text>() != null) continue;
                bool board = seeds.Contains(r);
                if (!board)
                {
                    float size = r.bounds.size.magnitude;
                    if (size < 0.2f || size > 8f) continue;
                    foreach (Material m in OriginalMaterials(r))
                    {
                        if (m != null && _boardMaterials.Contains(BaseName(m))) { board = true; break; }
                    }
                }
                if (board)
                {
                    _boards.Add(r);
                    if (!seeds.Contains(r)) matched++;
                }
            }
            if (matched > 80)
            {
                // The material is used all over the map, so it is not just boards: keep the seeds only.
                RestoreColors();
                _boards.Clear();
                _boards.AddRange(seeds);
            }

            _found = _boards.Count + " boards · text: " + (keys.Count > 0 ? string.Join(", ", keys) : "none") +
                     " · " + _headings.Count + " titles";
        }

        private Material[] OriginalMaterials(Renderer r)
        {
            Material[] saved;
            return _savedMaterials.TryGetValue(r, out saved) ? saved : r.sharedMaterials;
        }

        private static string BaseName(Material m)
        {
            return m.name.Replace(" (Instance)", string.Empty).Trim();
        }

        private static void FindFaces(MeshRenderer[] all, List<Vector3> anchors, Renderer computerScreen, List<Renderer> into)
        {
            var best = new Renderer[anchors.Count];
            var bestSize = new float[anchors.Count];
            for (int a = 0; a < anchors.Count; a++) bestSize[a] = float.MaxValue;

            foreach (MeshRenderer r in all)
            {
                if (r == null || r == computerScreen || r.GetComponent<TMP_Text>() != null) continue;
                Bounds bounds = r.bounds;
                float size = bounds.size.magnitude;
                if (size < 0.4f || size > 5f) continue;
                Bounds near = bounds;
                near.Expand(0.12f);
                for (int a = 0; a < anchors.Count; a++)
                {
                    // The smallest board-sized surface around the text is the screen face.
                    if (size < bestSize[a] && near.Contains(anchors[a]))
                    {
                        best[a] = r;
                        bestSize[a] = size;
                    }
                }
            }
            foreach (Renderer r in best)
            {
                if (r != null && !into.Contains(r)) into.Add(r);
            }
        }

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
        // Board colour (every board)
        // ------------------------------------------------------------------

        private void UpdateBoardColor(float t)
        {
            bool want = _boardColor != 0;
            if (!want && _savedMaterials.Count == 0) { _boardStarted = false; return; }

            if (!_boardStarted)
            {
                _boardOriginal = OriginalColor();
                _boardShown = _boardOriginal;
                _boardStarted = true;
            }
            Color target = want ? PickColor(_boardColor, _boardWheel) : _boardOriginal;
            _boardShown = Color.Lerp(_boardShown, target, t);

            // Faded back to the game's look: hand the real materials back.
            if (!want && Close(_boardShown, _boardOriginal))
            {
                RestoreColors();
                _boardStarted = false;
                return;
            }

            if (_flat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (shader == null) return;
                _flat = new Material(shader) { name = "Cascade Board" };
            }
            if (_flat.HasProperty("_BaseColor")) _flat.SetColor("_BaseColor", _boardShown);
            if (_flat.HasProperty("_Color")) _flat.SetColor("_Color", _boardShown);

            for (int i = 0; i < _boards.Count; i++)
            {
                Renderer r = _boards[i];
                if (r == null) continue;
                Material[] current = r.sharedMaterials;
                bool allOurs = current.Length > 0;
                foreach (Material m in current) allOurs &= m == _flat;
                if (allOurs) continue;
                // The game swaps some board materials itself: remember its latest ones.
                _savedMaterials[r] = current;
                var flat = new Material[Mathf.Max(1, current.Length)];
                for (int m = 0; m < flat.Length; m++) flat[m] = _flat;
                r.sharedMaterials = flat;
            }
        }

        /// <summary>The boards' own colour, so a fade starts from what you saw.</summary>
        private Color OriginalColor()
        {
            foreach (Renderer r in _boards)
            {
                if (r == null) continue;
                foreach (Material m in OriginalMaterials(r))
                {
                    if (m == null) continue;
                    if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
                    if (m.HasProperty("_Color")) return m.GetColor("_Color");
                }
            }
            return _boardOriginal;
        }

        private static bool Close(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;
        }

        private void RestoreColors()
        {
            foreach (KeyValuePair<Renderer, Material[]> pair in _savedMaterials)
            {
                if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
            }
            _savedMaterials.Clear();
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
                saved.Instance = new Material(saved.Material) { name = "Cascade Board Text" };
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
                NetPlayer player = CascadeMenu.Mods.Tools.GunLibController.GetPlayerFromRig(rig);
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
