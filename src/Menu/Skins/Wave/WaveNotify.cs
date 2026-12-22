using System;
using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Wave-style notifications (used while Menu style is Wave): pixel lines
    /// stacked at the side of your view, like
    ///
    ///   [JOIN] LUCAS
    ///   [LEAVE] TSMISERY
    ///
    /// The tag glows blue, the text is white, each line fades out after a few
    /// seconds. In VR it floats in front of you; on PC it is drawn on screen.
    /// </summary>
    internal sealed class WaveNotify : MonoBehaviour
    {
        private const int TexW = 1000;
        private const int TexH = 360;
        private const int Scale = 4;
        private const int Step = 44;
        private const int MaxLines = 7;
        private const float Life = 4.5f;
        private const float FadeTime = 0.6f;

        private static WaveNotify _instance;

        private static readonly Color32 Blue = new Color32(30, 96, 255, 255);
        private static readonly Color32 Cyan = new Color32(88, 214, 255, 255);
        private static readonly Color32 White = new Color32(240, 240, 240, 255);

        private sealed class Line
        {
            public string Tag;
            public string Text;
            public float Born;
        }

        private readonly List<Line> _lines = new List<Line>();
        private MenuConfig _config;
        private WavePixels _pixels;
        private GameObject _quad;
        private Material _material;
        private Mesh _mesh;
        private bool _dirty;
        private float _nextDraw;

        internal void Initialize(MenuConfig config)
        {
            _instance = this;
            _config = config;
        }

        private static bool Active
        {
            get { return _instance != null && _instance._config != null && _instance._config.MenuStyle.Value == 3; }
        }

        /// <summary>Shows a toast as Wave lines when Wave is the menu style. False otherwise.</summary>
        internal static bool Show(string title, string message)
        {
            if (!Active) return false;
            try
            {
                string tag = TagFor(title);
                string text = message ?? string.Empty;
                if (tag == "JOIN" || tag == "LEAVE")
                {
                    // "A, B and 2 more" → one line per name.
                    string[] names = text.Replace(" and ", ", ").Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string name in names) _instance.Add(tag, name);
                }
                else
                {
                    _instance.Add(tag, string.IsNullOrEmpty(text) ? title : text);
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Wave notify: " + exception.Message);
                return false;
            }
            return true;
        }

        private static string TagFor(string title)
        {
            string t = (title ?? string.Empty).Trim();
            string lower = t.ToLowerInvariant();
            if (lower.Contains("joined")) return "JOIN";
            if (lower.Contains("left")) return "LEAVE";
            if (lower.Contains("enabled") || lower.EndsWith(" on")) return "ON";
            if (lower.Contains("disabled") || lower.EndsWith(" off")) return "OFF";
            if (lower.Contains("master")) return "MASTER";
            if (lower.Contains("modder")) return "MODDER";
            if (t.Length == 0) return "WAVE";
            int space = t.IndexOf(' ');
            string word = space > 0 ? t.Substring(0, space) : t;
            return word.Length > 10 ? word.Substring(0, 10).ToUpperInvariant() : word.ToUpperInvariant();
        }

        private void Add(string tag, string text)
        {
            _lines.Add(new Line { Tag = tag, Text = (text ?? string.Empty).Trim().ToUpperInvariant(), Born = Time.unscaledTime });
            while (_lines.Count > MaxLines) _lines.RemoveAt(0);
            _dirty = true;
        }

        private void LateUpdate()
        {
            try
            {
                float now = Time.unscaledTime;
                bool fading = false;
                for (int i = _lines.Count - 1; i >= 0; i--)
                {
                    float age = now - _lines[i].Born;
                    if (age > Life)
                    {
                        _lines.RemoveAt(i);
                        _dirty = true;
                    }
                    else if (age > Life - FadeTime) fading = true;
                }
                bool vr = NonsenseMenuBehaviour.IsVrActive();
                if (_lines.Count == 0)
                {
                    if (_quad != null && _quad.activeSelf) _quad.SetActive(false);
                    return;
                }
                EnsureBuilt();
                if ((_dirty || fading) && now >= _nextDraw)
                {
                    _nextDraw = now + 1f / 30f;
                    _dirty = false;
                    Draw(now);
                }
                if (_quad.activeSelf != vr) _quad.SetActive(vr);
                if (vr) Place();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Wave notify: " + exception.Message);
            }
        }

        private void Place()
        {
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera == null) return;
            Transform c = camera.transform;
            float size = MenuAnchor.PlayerScale;
            float width = 0.34f * size;
            // Follows Settings -> Notifications -> Position, kept inside what a VR lens shows.
            int column = NotifyStyle.Column, row = NotifyStyle.Row;
            float x = (column - 1) * 0.13f;
            float y = (1 - row) * 0.1f;
            _quad.transform.SetPositionAndRotation(c.position + c.rotation * (new Vector3(x, y, 0.55f) * size), c.rotation);
            _quad.transform.localScale = new Vector3(width, width * TexH / TexW, 1f);
        }

        private void Draw(float now)
        {
            WavePixels px = _pixels;
            px.Clear();
            // Newest at the bottom, like a chat log.
            int y = TexH - 12 - Step * _lines.Count + (Step - 7 * Scale);
            for (int i = 0; i < _lines.Count; i++)
            {
                Line line = _lines[i];
                float age = now - line.Born;
                float alpha = Mathf.Clamp01((Life - age) / FadeTime) * Mathf.Clamp01(age / 0.12f);
                byte a = (byte)(255f * alpha);
                string tag = "[" + line.Tag + "]";
                int x = 12;
                int w = px.Text(tag, x, y, Scale, Fade(Blue, a), Fade(Cyan, a));
                x += w + 6 * Scale;
                px.Text(WavePixels.Fit(line.Text, Scale, TexW - x - 12), x, y, Scale, Fade(White, a));
                y += Step;
            }
            px.Upload();
        }

        private static Color32 Fade(Color32 c, byte a)
        {
            return new Color32(c.r, c.g, c.b, (byte)(c.a * a / 255));
        }

        private void OnGUI()
        {
            if (_pixels == null || _lines.Count == 0 || NonsenseMenuBehaviour.IsVrActive()) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            float w = Mathf.Min(Screen.width * 0.42f, 760f);
            float h = w * TexH / TexW;
            GUI.depth = -9100;
            GUI.DrawTexture(new Rect(Screen.width * 0.02f, Screen.height * 0.62f - h * 0.5f, w, h), _pixels.Texture, ScaleMode.StretchToFill, true);
        }

        private void EnsureBuilt()
        {
            if (_pixels != null) return;
            _pixels = new WavePixels(TexW, TexH);
            _quad = new GameObject("NonsenseWaveNotify");
            if (Plugin.Root != null) _quad.transform.SetParent(Plugin.Root.transform, false);
            _quad.AddComponent<MeshFilter>();
            var renderer = _quad.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _material = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3150 };
            _material.mainTexture = _pixels.Texture;
            renderer.sharedMaterial = _material;
            _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "Nonsense Wave Notify" };
            _mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            _mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _mesh.RecalculateBounds();
            _quad.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _quad.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_quad != null) Destroy(_quad);
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
            if (_pixels != null) Destroy(_pixels.Texture);
        }
    }
}
