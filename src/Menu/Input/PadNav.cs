using System.Collections.Generic;
using NonsenseMenu.UI;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu
{
    /// <summary>A menu skin that can tell the controller where its buttons are.</summary>
    internal interface IPadNavSource
    {
        /// <summary>Open on the PC screen and taking mouse input.</summary>
        bool PadNavOpen { get; }

        /// <summary>Adds every clickable thing that's visible, as screen rects (pixels, bottom-left origin).</summary>
        void PadNavTargets(List<Rect> screenRects);
    }

    /// <summary>
    /// Console-style menu control (like Roblox on a console): the D-pad or
    /// left stick moves a highlight box from button to button, and the
    /// confirm button presses the highlighted one. Skins tell it where their
    /// buttons are; the mouse pointer is parked on the highlighted button so
    /// each skin's own hover and click code just works. Dear ImGui skins use
    /// ImGui's own gamepad navigation instead (<see cref="ImGuiGamepad"/>).
    /// </summary>
    internal static class PadNav
    {
        private static readonly List<IPadNavSource> Sources = new List<IPadNavSource>();
        private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>Set by Controller Play: Dear ImGui should read the gamepad and navigate itself.</summary>
        internal static bool ImGuiGamepad;
        /// <summary>Set by the Dear ImGui host each frame: its menu window is open.</summary>
        internal static bool ImGuiOpen;

        internal static void Register(IPadNavSource source)
        {
            if (source != null && !Sources.Contains(source)) Sources.Add(source);
        }

        internal static void Unregister(IPadNavSource source)
        {
            Sources.Remove(source);
        }

        /// <summary>The open skin that knows its buttons, if any.</summary>
        internal static IPadNavSource Active
        {
            get
            {
                for (int i = Sources.Count - 1; i >= 0; i--)
                {
                    IPadNavSource s = Sources[i];
                    if (s == null || (s is Object o && o == null)) { Sources.RemoveAt(i); continue; }
                    try { if (s.PadNavOpen) return s; } catch { }
                }
                return null;
            }
        }

        /// <summary>A RectTransform's box on the screen (pixels, bottom-left origin).</summary>
        internal static Rect ScreenRect(RectTransform rect, Canvas canvas)
        {
            rect.GetWorldCorners(Corners);
            Camera cam = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                cam = canvas.worldCamera != null ? canvas.worldCamera : NonsenseMenuBehaviour.ResolveViewCamera();
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, Corners[i]);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>A point in a panel's local space, on the screen.</summary>
        internal static Vector2 ScreenPoint(RectTransform panel, Canvas canvas, Vector2 local)
        {
            Vector3 world = panel.TransformPoint(new Vector3(local.x, local.y, 0f));
            Camera cam = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                cam = canvas.worldCamera != null ? canvas.worldCamera : NonsenseMenuBehaviour.ResolveViewCamera();
            return RectTransformUtility.WorldToScreenPoint(cam, world);
        }
    }

    /// <summary>
    /// Moves and draws the highlight. One instance, made on first use.
    /// </summary>
    internal sealed class PadNavigator : MonoBehaviour
    {
        private static PadNavigator _instance;

        private Canvas _canvas;
        private RectTransform _box, _glow;
        private Image _boxImg, _glowImg;
        private readonly List<Rect> _targets = new List<Rect>();
        private Rect _sel;
        private bool _hasSel;
        private Rect _shown;
        private float _repeatAt;
        private Vector2 _heldDir;
        private Vector2 _retryDir;
        private float _retryAt = -1f;
        private Vector2 _lastWarp = new Vector2(-1f, -1f);
        private bool _cursorHidden;

        internal static bool Exists { get { return _instance != null; } }

        /// <summary>Puts the pointer back on the highlighted button (after a slider drag).</summary>
        internal void Rewarp() { _lastWarp = new Vector2(-1f, -1f); }

        internal static PadNavigator Get()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("NonsensePadNav");
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            _instance = go.AddComponent<PadNavigator>();
            _instance.Build();
            return _instance;
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32000;   // above every menu
            _glow = NonsenseUI.Rect("Glow", transform);
            _glow.anchorMin = _glow.anchorMax = _glow.pivot = Vector2.zero;
            _glowImg = NonsenseUI.Image(_glow, NonsenseSprites.Outline(14, 7), new Color(0f, 0f, 0f, 0.45f));
            _box = NonsenseUI.Rect("Box", transform);
            _box.anchorMin = _box.anchorMax = _box.pivot = Vector2.zero;
            _boxImg = NonsenseUI.Image(_box, NonsenseSprites.Outline(12, 3), Color.white);
            gameObject.SetActive(false);
        }

        /// <summary>
        /// One frame of console-style control. Returns false when the skin has
        /// nothing to highlight (the caller falls back to the free cursor).
        /// </summary>
        internal bool Drive(IPadNavSource source, Vector2 stick, bool up, bool down, bool left, bool right)
        {
            _targets.Clear();
            try { source.PadNavTargets(_targets); } catch { }
            float minX = 2f, minY = 2f, maxX = Screen.width - 2f, maxY = Screen.height - 2f;
            for (int i = _targets.Count - 1; i >= 0; i--)
            {
                Rect r = _targets[i];
                if (r.width < 4f || r.height < 4f || r.xMax < minX || r.yMax < minY || r.xMin > maxX || r.yMin > maxY)
                    _targets.RemoveAt(i);
            }
            if (_targets.Count == 0)
            {
                Hide();
                return false;
            }

            // Keep the highlight on the same button when the layout moves.
            if (_hasSel)
            {
                int near = Nearest(_sel.center, -1);
                if (near >= 0) _sel = _targets[near];
            }
            else
            {
                Mouse.Pointer(out Vector2 at);
                int near = Nearest(at, -1);
                _sel = _targets[near >= 0 ? near : 0];
                _hasSel = true;
                _shown = _sel;
            }

            // Direction: D-pad presses, or the stick with a repeat while held.
            Vector2 dir = Vector2.zero;
            if (up) dir = Vector2.up;
            else if (down) dir = Vector2.down;
            else if (left) dir = Vector2.left;
            else if (right) dir = Vector2.right;
            float now = Time.unscaledTime;
            if (dir == Vector2.zero && stick.magnitude > 0.55f)
            {
                Vector2 s = Mathf.Abs(stick.x) > Mathf.Abs(stick.y) ? new Vector2(Mathf.Sign(stick.x), 0f) : new Vector2(0f, Mathf.Sign(stick.y));
                if (s != _heldDir) { _heldDir = s; dir = s; _repeatAt = now + 0.38f; }
                else if (now >= _repeatAt) { dir = s; _repeatAt = now + 0.12f; }
            }
            else if (stick.magnitude < 0.35f)
            {
                _heldDir = Vector2.zero;
            }

            if (dir != Vector2.zero)
            {
                if (!Move(dir) && dir.y != 0f)
                {
                    // Nothing further that way: scroll the list and try again.
                    NonsenseMenu.Mods.Movement.GamepadInput.Scroll(dir.y > 0f ? 1f : -1f);
                    _retryDir = dir;
                    _retryAt = now + 0.09f;
                }
            }
            else if (_retryAt > 0f && now >= _retryAt)
            {
                _retryAt = -1f;
                Move(_retryDir);
            }

            // Park the pointer on the highlighted button (hover + click land there).
            Vector2 c = _sel.center;
            if ((c - _lastWarp).sqrMagnitude > 1f)
            {
                NonsenseMenu.Mods.Movement.GamepadInput.WarpTo(c);
                _lastWarp = c;
            }
            if (!_cursorHidden) { _cursorHidden = true; Cursor.visible = false; }

            Draw();
            return true;
        }

        private bool Move(Vector2 dir)
        {
            Vector2 from = _sel.center;
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < _targets.Count; i++)
            {
                Rect r = _targets[i];
                Vector2 d = r.center - from;
                float along = Vector2.Dot(d, dir);
                if (along < 4f) continue;
                // Sideways distance, zero when the boxes overlap across the move.
                float perp;
                if (dir.x != 0f)
                    perp = Mathf.Max(0f, Mathf.Max(r.yMin - _sel.yMax, _sel.yMin - r.yMax));
                else
                    perp = Mathf.Max(0f, Mathf.Max(r.xMin - _sel.xMax, _sel.xMin - r.xMax));
                float score = along + perp * 2.5f + Mathf.Abs(dir.x != 0f ? d.y : d.x) * 0.15f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) return false;
            _sel = _targets[best];
            NonsenseMenu.Mods.Movement.GamepadInput.Buzz(0.02f, 0.06f, 0.02f);
            return true;
        }

        private int Nearest(Vector2 p, int skip)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < _targets.Count; i++)
            {
                if (i == skip) continue;
                float d = (_targets[i].center - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private void Draw()
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            float k = 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime);
            _shown = new Rect(Vector2.Lerp(_shown.position, _sel.position, k), Vector2.Lerp(_shown.size, _sel.size, k));
            float pad = 4f;
            _box.anchoredPosition = _shown.position - new Vector2(pad, pad);
            _box.sizeDelta = _shown.size + new Vector2(pad * 2f, pad * 2f);
            _glow.anchoredPosition = _shown.position - new Vector2(pad + 3f, pad + 3f);
            _glow.sizeDelta = _shown.size + new Vector2((pad + 3f) * 2f, (pad + 3f) * 2f);
            // A gentle pulse, like a console selection box.
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
            _boxImg.color = new Color(1f, 1f, 1f, pulse);
        }

        internal void Hide()
        {
            _hasSel = false;
            _retryAt = -1f;
            _heldDir = Vector2.zero;
            _lastWarp = new Vector2(-1f, -1f);
            if (_cursorHidden) { _cursorHidden = false; Cursor.visible = true; }
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        /// <summary>Tiny wrapper so the Input System's mouse can be optional.</summary>
        private static class Mouse
        {
            internal static void Pointer(out Vector2 at)
            {
                var m = UnityEngine.InputSystem.Mouse.current;
                at = m != null ? m.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            }
        }
    }
}
