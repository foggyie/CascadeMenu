using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// How and where the menu opens (Settings → Dear ImGui → Opening):
    /// the PC window's spot (where you left it, center, a side, top, bottom
    /// or under the mouse) and the open animation (instant, fade, slide up,
    /// slide down or pop). In VR the panel fades, and Pop grows it in.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private const float SlideDistance = 36f;

        private float _openedAt = -100f;
        private bool _placeOnOpen;
        private bool _openMoving;
        private NVec2 _openTarget;
        private NVec2 _openPivot;
        private NVec2 _lastWinPos;
        private bool _haveWinPos;

        /// <summary>Called by the host each time the menu opens.</summary>
        internal void OnOpened()
        {
            _openedAt = Time.unscaledTime;
            _placeOnOpen = true;
        }

        private int OpenAnim
        {
            get { return _config != null ? Mathf.Clamp(_config.ImGuiOpenAnim.Value, 0, 4) : 0; }
        }

        /// <summary>0 → 1 over the open animation (eased out).</summary>
        private float OpenEase
        {
            get
            {
                if (OpenAnim == 0) return 1f;
                float time = _config != null ? Mathf.Clamp(_config.ImGuiOpenTime.Value, 0.05f, 1f) : 0.22f;
                float t = Mathf.Clamp01((Time.unscaledTime - _openedAt) / time);
                float inv = 1f - t;
                return 1f - inv * inv * inv;
            }
        }

        private float OpenAlpha
        {
            get { return Mathf.Max(0.02f, OpenEase); }
        }

        /// <summary>Pop: the VR panel grows from 85% to full size.</summary>
        internal float OpenScale
        {
            get { return OpenAnim == 4 ? Mathf.Lerp(0.85f, 1f, OpenEase) : 1f; }
        }

        /// <summary>Puts the PC window at its open spot and slides it in.</summary>
        private void ApplyOpenPlacement(float width, float height)
        {
            int anim = OpenAnim;
            bool slide = anim == 2 || anim == 3;
            if (_placeOnOpen)
            {
                _placeOnOpen = false;
                int spot = _config != null ? _config.ImGuiOpenSpot.Value : 0;
                const float pad = 16f;
                _openMoving = true;
                switch (spot)
                {
                    case 1: _openTarget = new NVec2(width * 0.5f, height * 0.5f); _openPivot = new NVec2(0.5f, 0.5f); break;
                    case 2: _openTarget = new NVec2(pad, height * 0.5f); _openPivot = new NVec2(0f, 0.5f); break;
                    case 3: _openTarget = new NVec2(width - pad, height * 0.5f); _openPivot = new NVec2(1f, 0.5f); break;
                    case 4: _openTarget = new NVec2(width * 0.5f, pad); _openPivot = new NVec2(0.5f, 0f); break;
                    case 5: _openTarget = new NVec2(width * 0.5f, height - pad); _openPivot = new NVec2(0.5f, 1f); break;
                    case 6:
                        NVec2 mouse = ImGui.GetIO().MousePos;
                        if (mouse.X < 0f || mouse.Y < 0f) mouse = new NVec2(width * 0.5f, height * 0.5f);
                        _openTarget = new NVec2(Mathf.Clamp(mouse.X, 0f, width), Mathf.Clamp(mouse.Y, 0f, height));
                        _openPivot = new NVec2(0.5f, 0.1f);
                        break;
                    default:
                        // Where you left it: only moves while sliding in.
                        _openMoving = slide && _haveWinPos;
                        _openTarget = _lastWinPos;
                        _openPivot = NVec2.Zero;
                        break;
                }
            }
            if (!_openMoving) return;
            float ease = OpenEase;
            float offset = slide ? (anim == 2 ? 1f : -1f) * SlideDistance * (1f - ease) : 0f;
            ImGui.SetNextWindowPos(new NVec2(_openTarget.X, _openTarget.Y + offset), ImGuiCond.Always, _openPivot);
            if (ease >= 1f || !slide) _openMoving = false;
        }

        private void RememberOpenPos()
        {
            if (_openMoving) return;
            _lastWinPos = ImGui.GetWindowPos();
            _haveWinPos = true;
        }
    }
}
