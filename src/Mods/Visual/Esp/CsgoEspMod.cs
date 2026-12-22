using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// CS:GO ESP: the old-school flat box around every other player (a thin
    /// colored line with a black outline), their name above it and how far
    /// away they are below it. No health bar. Shows through walls. Only you
    /// see it.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class CsgoEspMod : Mod
    {
        private static readonly string[] ColorModes = { "Tag status (it = red)", "Player color", "White" };

        private int _colorMode;
        private float _thickness = 1f;
        private float _maxDistance = 200f;
        private bool _names = true;
        private bool _distance = true;
        private bool _outline = true;

        private sealed class Box
        {
            public GameObject Root;
            public LineRenderer Back, Line;
            public TextMeshPro Name, Distance;
        }

        private readonly Dictionary<VRRig, Box> _boxes = new Dictionary<VRRig, Box>();
        private readonly HashSet<VRRig> _seen = new HashSet<VRRig>();
        private readonly List<VRRig> _gone = new List<VRRig>();
        private readonly Vector3[] _points = new Vector3[8];
        private readonly Vector3[] _corners = new Vector3[4];
        private GameObject _root;
        private Material _material;

        public CsgoEspMod()
        {
            Name = "CS:GO ESP";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("color", "Box color", "Red for whoever is it, or each player's own color, or plain white",
                ColorModes, () => _colorMode, v => _colorMode = v));
            AddSetting(ModSetting.Slider("thickness", "Line thickness", "How thick the box lines are",
                0.5f, 3f, () => _thickness, v => _thickness = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("outline", "Black outline", "The black edge around the box, like the old CS:GO look",
                () => _outline, v => _outline = v));
            AddSetting(ModSetting.Toggle("names", "Names", "Show each player's name above their box",
                () => _names, v => _names = v));
            AddSetting(ModSetting.Toggle("distance", "Distance", "Show how far away each player is under their box",
                () => _distance, v => _distance = v));
            AddSetting(ModSetting.Slider("maxDistance", "Max distance", "Players farther than this get no box",
                10f, 500f, () => _maxDistance, v => _maxDistance = v, v => Mathf.RoundToInt(v) + " m"));
        }

        public override void OnEnable()
        {
            if (_root == null)
            {
                _root = new GameObject("NonsenseCsgoEsp");
                Object.DontDestroyOnLoad(_root);
            }
        }

        public override void OnDisable()
        {
            foreach (Box box in _boxes.Values) Destroy(box);
            _boxes.Clear();
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        public override void Update()
        {
            Camera camera = ModKit.ViewCamera;
            if (camera == null || _root == null) return;
            Transform view = camera.transform;
            Vector3 eye = view.position;
            Vector3 right = view.right;
            // Upright boxes: up is world up flattened against the view, like a flat screen box.
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, view.forward);
            if (up.sqrMagnitude < 0.0001f) up = view.up;
            up.Normalize();

            _seen.Clear();
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            for (int i = 0; i < rigs.Count; i++)
            {
                VRRig rig = rigs[i];
                if (rig == null || rig.isOfflineVRRig || !rig.gameObject.activeInHierarchy) continue;
                Vector3 body = rig.transform.position;
                float distance = Vector3.Distance(eye, body);
                if (distance > _maxDistance) continue;
                if (Vector3.Dot(body - eye, view.forward) < 0.1f) continue;   // behind you

                _seen.Add(rig);
                if (!_boxes.TryGetValue(rig, out Box box))
                {
                    box = Create();
                    if (box == null) continue;
                    _boxes[rig] = box;
                }
                Draw(rig, box, eye, right, up, distance);
            }

            _gone.Clear();
            foreach (KeyValuePair<VRRig, Box> pair in _boxes)
                if (!_seen.Contains(pair.Key)) _gone.Add(pair.Key);
            for (int i = 0; i < _gone.Count; i++)
            {
                VRRig rig = _gone[i];
                if (rig != null && _boxes[rig].Root != null)
                {
                    _boxes[rig].Root.SetActive(false);   // out of range: hide, keep for reuse
                    continue;
                }
                Destroy(_boxes[rig]);
                _boxes.Remove(rig);
            }
        }

        private void Draw(VRRig rig, Box box, Vector3 eye, Vector3 right, Vector3 up, float distance)
        {
            if (!box.Root.activeSelf) box.Root.SetActive(true);
            float scale = 1f;
            try { scale = Mathf.Max(0.05f, rig.scaleFactor); } catch { }

            // Points that make up the monkey: head, hands, body, feet.
            Vector3 body = rig.transform.position;
            Vector3 head = rig.headConstraint != null ? rig.headConstraint.position : body + Vector3.up * 0.25f * scale;
            int n = 0;
            _points[n++] = head + Vector3.up * 0.18f * scale;
            _points[n++] = body;
            _points[n++] = body - Vector3.up * 0.55f * scale;
            if (rig.leftHandTransform != null) _points[n++] = rig.leftHandTransform.position;
            if (rig.rightHandTransform != null) _points[n++] = rig.rightHandTransform.position;

            Vector3 center = body;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = _points[i] - center;
                float x = Vector3.Dot(d, right), y = Vector3.Dot(d, up);
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            // Never thinner than a normal standing monkey.
            float halfWidth = 0.28f * scale;
            float mid = (minX + maxX) * 0.5f;
            minX = Mathf.Min(minX, mid - halfWidth) - 0.06f * scale;
            maxX = Mathf.Max(maxX, mid + halfWidth) + 0.06f * scale;
            minY -= 0.04f * scale;
            maxY += 0.04f * scale;

            _corners[0] = center + right * minX + up * maxY;
            _corners[1] = center + right * maxX + up * maxY;
            _corners[2] = center + right * maxX + up * minY;
            _corners[3] = center + right * minX + up * minY;

            // The same thickness on screen at any distance.
            float width = 0.0016f * _thickness * Mathf.Max(1f, distance);
            Color color = ColorFor(rig);
            box.Line.SetPositions(_corners);
            box.Line.startWidth = box.Line.endWidth = width;
            box.Line.startColor = box.Line.endColor = color;
            box.Back.enabled = _outline;
            if (_outline)
            {
                box.Back.SetPositions(_corners);
                box.Back.startWidth = box.Back.endWidth = width * 3f;
            }

            float textScale = 0.0016f * Mathf.Max(1f, distance);
            Quaternion facing = Quaternion.LookRotation(center - eye, up);
            if (box.Name != null)
            {
                box.Name.gameObject.SetActive(_names);
                if (_names)
                {
                    box.Name.transform.SetPositionAndRotation(center + up * maxY + up * 0.01f * distance, facing);
                    box.Name.transform.localScale = Vector3.one * textScale;
                    string name = NameOf(rig);
                    if (!string.Equals(box.Name.text, name, System.StringComparison.Ordinal)) box.Name.text = name;
                    box.Name.color = color;
                }
            }
            if (box.Distance != null)
            {
                box.Distance.gameObject.SetActive(_distance);
                if (_distance)
                {
                    box.Distance.transform.SetPositionAndRotation(center + up * minY - up * 0.01f * distance, facing);
                    box.Distance.transform.localScale = Vector3.one * textScale;
                    string text = Mathf.RoundToInt(distance) + "m";
                    if (!string.Equals(box.Distance.text, text, System.StringComparison.Ordinal)) box.Distance.text = text;
                }
            }
        }

        private Color ColorFor(VRRig rig)
        {
            switch (_colorMode)
            {
                case 0:
                    return PlayerActions.IsInfected(rig) ? new Color(1f, 0.22f, 0.22f) : Color.white;
                case 1:
                    try
                    {
                        Color c = rig.playerColor;
                        c.a = 1f;
                        return c;
                    }
                    catch { return Color.white; }
                default:
                    return Color.white;
            }
        }

        private static string NameOf(VRRig rig)
        {
            NetPlayer player = GunLibController.GetPlayerFromRig(rig);
            if (player != null) return PlayerActions.SafeName(player);
            return !string.IsNullOrEmpty(rig.playerNameVisible) ? rig.playerNameVisible : "Player";
        }

        // ------------------------------------------------------------------

        private Box Create()
        {
            if (_material == null)
            {
                Shader shader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default");
                if (shader == null) return null;
                _material = new Material(shader);
                VisualsController.MakeMaterialThroughWalls(_material);
            }

            var box = new Box { Root = new GameObject("Box") };
            box.Root.transform.SetParent(_root.transform, false);
            box.Back = Line(box.Root, "Outline", 300);
            box.Back.startColor = box.Back.endColor = new Color(0f, 0f, 0f, 0.9f);
            box.Line = Line(box.Root, "Line", 301);
            box.Name = Text(box.Root, "Name", TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
            box.Distance = Text(box.Root, "Distance", TextAlignmentOptions.Top, new Vector2(0.5f, 1f));
            if (box.Distance != null) box.Distance.color = new Color(0.85f, 0.85f, 0.85f);
            return box;
        }

        private LineRenderer Line(GameObject parent, string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _material;
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = 4;
            line.numCornerVertices = 0;
            line.numCapVertices = 0;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sortingOrder = order;
            return line;
        }

        private static TextMeshPro Text(GameObject parent, string name, TextAlignmentOptions align, Vector2 pivot)
        {
            try
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent.transform, false);
                TextMeshPro text = go.AddComponent<TextMeshPro>();
                if (NonsenseFonts.Visual != null) text.font = NonsenseFonts.Visual;
                text.fontSize = 18f;
                text.alignment = align;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.outlineWidth = 0.25f;
                text.outlineColor = new Color32(0, 0, 0, 230);
                text.rectTransform.pivot = pivot;
                text.rectTransform.sizeDelta = new Vector2(60f, 10f);
                VisualsController.MakeTextThroughWalls(text);
                return text;
            }
            catch (System.Exception e)
            {
                Plugin.Log?.LogWarning("CS:GO ESP text failed: " + e.Message);
                return null;
            }
        }

        private static void Destroy(Box box)
        {
            if (box != null && box.Root != null) Object.Destroy(box.Root);
        }
    }
}
