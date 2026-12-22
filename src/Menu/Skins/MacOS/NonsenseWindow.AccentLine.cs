using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// The color line: a thin strip along one side of the window
    /// (Settings → Interface → Color line). Same options as the ImGui menu.
    /// </summary>
    internal sealed partial class NonsenseWindow
    {
        private RectTransform _accentLineRect;
        private Image _accentLine;

        private void UpdateAccentLine()
        {
            if (_root == null || _config == null) return;
            bool on = _config.AccentLine.Value;
            if (!on)
            {
                if (_accentLineRect != null && _accentLineRect.gameObject.activeSelf) _accentLineRect.gameObject.SetActive(false);
                return;
            }

            if (_accentLineRect == null)
            {
                _accentLineRect = NonsenseUI.Rect("ColorLine", _root);
                _accentLine = NonsenseUI.Image(_accentLineRect, null, Color.white, Image.Type.Simple);
            }
            if (!_accentLineRect.gameObject.activeSelf) _accentLineRect.gameObject.SetActive(true);
            if (_accentLineRect.GetSiblingIndex() != _root.childCount - 1) _accentLineRect.SetAsLastSibling(); // on top

            int side = Mathf.Clamp(_config.AccentLineSide.Value, 0, 3);
            float thick = Mathf.Clamp(_config.AccentLineThickness.Value, 1f, 8f);
            // Off: stop short of the rounded corners. On: run edge to edge.
            float inset = _config.AccentLineEdge.Value ? 0f : 16f;
            bool horizontal = side <= 1;

            if (horizontal)
            {
                float y = side == 0 ? 1f : 0f;
                _accentLineRect.anchorMin = new Vector2(0f, y);
                _accentLineRect.anchorMax = new Vector2(1f, y);
                _accentLineRect.pivot = new Vector2(0.5f, y);
                _accentLineRect.offsetMin = new Vector2(inset, side == 0 ? -thick : 0f);
                _accentLineRect.offsetMax = new Vector2(-inset, side == 0 ? 0f : thick);
            }
            else
            {
                float x = side == 2 ? 0f : 1f;
                _accentLineRect.anchorMin = new Vector2(x, 0f);
                _accentLineRect.anchorMax = new Vector2(x, 1f);
                _accentLineRect.pivot = new Vector2(x, 0.5f);
                _accentLineRect.offsetMin = new Vector2(side == 2 ? 0f : -thick, inset);
                _accentLineRect.offsetMax = new Vector2(side == 2 ? thick : 0f, -inset);
            }

            Color fallback = Theme != null ? (Color)Theme.Accent : new Color(0.2f, 0.6f, 1f, 1f);
            Color c = _config.AccentLineColorNow(fallback);
            c.a = 1f;
            if (_accentLine.color != c) _accentLine.color = c;
        }
    }
}
