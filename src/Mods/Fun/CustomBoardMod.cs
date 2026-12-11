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
    /// Custom Board: recolours the stump's wall boards and can swap what the
    /// "Welcome to Gorilla Tag" board (and the Code of Conduct board) says for
    /// live stats, the players in your room or your own text. The computer is
    /// left alone. Only you see any of it.
    ///
    /// Boards are found by component: GorillaLevelScreen is the coloured board
    /// face (the game swaps its good/bad material), PlayFabTitleDataTextDisplay
    /// is the text the game downloads (key "MOTD" for the welcome board).
    /// Everything is re-applied twice a second, because the game rewrites the
    /// boards itself, and put back exactly as it was when the mod turns off.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class CustomBoardMod : Mod
    {
        private static readonly string[] ColorNames =
        {
            "Game default", "Green", "Cyan", "Blue", "Purple", "Pink", "Red", "Orange", "Yellow", "White", "Black", "Rainbow", "Custom hex"
        };
        private static readonly string[] ColorHex =
        {
            "", "#39FF14", "#22D3EE", "#3B82F6", "#A855F7", "#EC4899", "#FF3B3B", "#F59E0B", "#FDE047", "#FFFFFF", "#0B0B10", "", ""
        };
        private const int RainbowIndex = 11;
        private const int CustomIndex = 12;

        private static readonly string[] BoardNames = { "Message of the Day board", "Welcome / Code of Conduct board", "Both boards" };
        private static readonly string[] ContentNames = { "Game default", "Live stats", "Players in room", "Custom text" };

        private int _boardColor = 3;
        private string _boardHex = "#1E293B";
        private int _textColor = 9;
        private string _textHex = "#FFFFFF";
        private int _which;
        private int _content = 1;
        private string _heading = "CASCADE";
        private string _custom = "HELLO FROM CASCADE";

        private static readonly AccessTools.FieldRef<PlayFabTitleDataTextDisplay, TextMeshPro> TextBoxRef =
            AccessTools.FieldRefAccess<PlayFabTitleDataTextDisplay, TextMeshPro>("textBox");
        private static readonly AccessTools.FieldRef<PlayFabTitleDataTextDisplay, string> KeyRef =
            AccessTools.FieldRefAccess<PlayFabTitleDataTextDisplay, string>("playfabKey");

        // What we changed, so it can be put back.
        private readonly Dictionary<Renderer, Material[]> _savedMaterials = new Dictionary<Renderer, Material[]>();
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

        private readonly Dictionary<TMP_Text, SavedText> _savedText = new Dictionary<TMP_Text, SavedText>();
        private readonly List<Renderer> _boards = new List<Renderer>();
        private readonly List<KeyValuePair<TMP_Text, string>> _texts = new List<KeyValuePair<TMP_Text, string>>(); // text, key
        private readonly List<KeyValuePair<TMP_Text, string>> _headings = new List<KeyValuePair<TMP_Text, string>>(); // title, "MOTD" / "COC"
        private Material _flat;
        private float _nextScan;
        private float _nextApply;
        private float _started;
        private string _found = "-";

        public CustomBoardMod()
        {
            Name = "Custom Board";
            isToggle = true;

            AddSetting(ModSetting.Dropdown("boardColor", "Board colour",
                "Colour of the stump wall boards (Game default leaves them alone)",
                ColorNames, () => _boardColor, v => { _boardColor = v; _nextApply = 0f; }));
            AddSetting(ModSetting.Text("boardHex", "Board custom hex", "#RRGGBB, used when Board colour is Custom hex",
                () => _boardHex, v => { _boardHex = Normalize(v); _nextApply = 0f; }));
            AddSetting(ModSetting.Dropdown("which", "Board to change",
                "Which board's text to replace",
                BoardNames, () => _which, v => { RestoreText(); _which = v; _nextApply = 0f; }));
            AddSetting(ModSetting.Dropdown("content", "Board shows",
                "Game default, live stats (room, players, ping, FPS...), the players in your room, or your own text",
                ContentNames, () => _content, v => { if (v == 0) RestoreText(); _content = v; _nextApply = 0f; }));
            AddSetting(ModSetting.Text("heading", "Heading",
                "Replaces the \"Welcome to Gorilla Tag\" title while the board shows something else",
                () => _heading, v => { _heading = v ?? string.Empty; _nextApply = 0f; }));
            AddSetting(ModSetting.Text("custom", "Custom text",
                "Shown when Board shows is Custom text. Use \\n for a new line.",
                () => _custom, v => { _custom = v ?? string.Empty; _nextApply = 0f; }));
            AddSetting(ModSetting.Dropdown("textColor", "Text colour", "Colour of the board text",
                ColorNames, () => _textColor, v => { _textColor = v; _nextApply = 0f; }));
            AddSetting(ModSetting.Text("textHex", "Text custom hex", "#RRGGBB, used when Text colour is Custom hex",
                () => _textHex, v => { _textHex = Normalize(v); _nextApply = 0f; }));
            AddSetting(ModSetting.Info("found", "Boards found", "Boards in the scene right now (only you see the changes)",
                () => _found));
        }

        public override void OnEnable()
        {
            _started = Time.unscaledTime;
            _nextScan = 0f;
            _nextApply = 0f;
        }

        public override void OnDisable()
        {
            RestoreColors();
            RestoreText();
            _boards.Clear();
            _texts.Clear();
            _headings.Clear();
            if (_flat != null) UnityEngine.Object.Destroy(_flat);
            _flat = null;
        }

        public override void Update()
        {
            float now = Time.unscaledTime;
            if (now >= _nextScan)
            {
                _nextScan = now + 3f;
                Scan();
            }
            bool rainbow = _boardColor == RainbowIndex || _textColor == RainbowIndex;
            if (now < _nextApply) return;
            _nextApply = now + (rainbow ? 0.1f : 0.5f);
            try
            {
                ApplyColors();
                ApplyText();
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

            // Board faces: the surface right behind each board's text (never the computer).
            _boards.Clear();
            foreach (GorillaLevelScreen screen in UnityEngine.Object.FindObjectsByType<GorillaLevelScreen>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                Renderer r = screen != null ? screen.GetComponent<Renderer>() : null;
                if (r != null && !_boards.Contains(r)) _boards.Add(r);
            }
            var anchors = new List<Vector3>();
            foreach (KeyValuePair<TMP_Text, string> t in _texts) if (t.Key != null) anchors.Add(t.Key.transform.position);
            foreach (KeyValuePair<TMP_Text, string> t in _headings) if (t.Key != null) anchors.Add(t.Key.transform.position);
            if (anchors.Count > 0) FindFaces(anchors);

            _found = _boards.Count + " board faces · text: " + (keys.Count > 0 ? string.Join(", ", keys) : "none") +
                     " · " + _headings.Count + " titles";
        }

        private void FindFaces(List<Vector3> anchors)
        {
            Renderer computerScreen = null;
            try
            {
                GorillaNetworking.GorillaComputer computer = GorillaNetworking.GorillaComputer.instance;
                if (computer != null) computerScreen = computer.computerScreenRenderer;
            }
            catch { }

            var best = new Renderer[anchors.Count];
            var bestSize = new float[anchors.Count];
            for (int a = 0; a < anchors.Count; a++) bestSize[a] = float.MaxValue;

            foreach (MeshRenderer r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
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
            for (int a = 0; a < best.Length; a++)
            {
                if (best[a] != null && !_boards.Contains(best[a])) _boards.Add(best[a]);
            }
        }

        private bool Wanted(string key)
        {
            bool welcome = key.IndexOf("MOTD", StringComparison.OrdinalIgnoreCase) >= 0;
            bool coc = key.IndexOf("COC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       key.IndexOf("Conduct", StringComparison.OrdinalIgnoreCase) >= 0;
            switch (_which)
            {
                case 0: return welcome;
                case 1: return coc;
                default: return welcome || coc;
            }
        }

        // ------------------------------------------------------------------
        // Colour
        // ------------------------------------------------------------------

        private void ApplyColors()
        {
            if (_boardColor == 0)
            {
                RestoreColors();
                return;
            }
            if (_flat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (shader == null) return;
                _flat = new Material(shader) { name = "Cascade Board" };
            }
            Color color = PickColor(_boardColor, _boardHex);
            if (_flat.HasProperty("_BaseColor")) _flat.SetColor("_BaseColor", color);
            if (_flat.HasProperty("_Color")) _flat.SetColor("_Color", color);

            for (int i = 0; i < _boards.Count; i++)
            {
                Renderer r = _boards[i];
                if (r == null) continue;
                Material[] current = r.sharedMaterials;
                bool allOurs = current.Length > 0;
                foreach (Material m in current) allOurs &= m == _flat;
                if (allOurs) continue;
                // The game swaps the material itself (good / bad): remember its latest one.
                _savedMaterials[r] = current;
                var flat = new Material[Mathf.Max(1, current.Length)];
                for (int m = 0; m < flat.Length; m++) flat[m] = _flat;
                r.sharedMaterials = flat;
            }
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
        // Text
        // ------------------------------------------------------------------

        private void ApplyText()
        {
            if (_content == 0)
            {
                RestoreText();
                return;
            }
            Color color = PickColor(_textColor == 0 ? 9 : _textColor, _textHex);
            string body = BuildBody();
            for (int i = 0; i < _texts.Count; i++)
            {
                TMP_Text text = _texts[i].Key;
                if (text == null || !Wanted(_texts[i].Value)) continue;
                Set(text, body, color);
            }
            if (!string.IsNullOrEmpty(_heading))
            {
                string heading = _heading.Replace("\\n", "\n");
                for (int i = 0; i < _headings.Count; i++)
                {
                    TMP_Text text = _headings[i].Key;
                    if (text != null && Wanted(_headings[i].Value)) Set(text, heading, color);
                }
            }
        }

        /// <summary>
        /// Sets a board text and its colour. The colour goes on the text itself (and
        /// a white copy of its font material), because some boards ignore colour tags.
        /// </summary>
        private void Set(TMP_Text text, string value, Color color)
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
            if (text.color != color) text.color = color;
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

        private static Color PickColor(int index, string customHex)
        {
            if (index == RainbowIndex) return Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.15f, 1f), 0.8f, 1f);
            string hex = index == CustomIndex ? customHex : (index > 0 && index < ColorHex.Length ? ColorHex[index] : "#FFFFFF");
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        private static string Normalize(string value)
        {
            value = (value ?? string.Empty).Trim();
            if (value.Length == 0) return "#FFFFFF";
            if (!value.StartsWith("#")) value = "#" + value;
            return ColorUtility.TryParseHtmlString(value, out _) ? value.ToUpperInvariant() : "#FFFFFF";
        }
    }
}
