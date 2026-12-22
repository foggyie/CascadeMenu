using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// Tooltips for the macOS window: hover a button, switch or slider for a
    /// moment and a small card shows its name and what it does. Every control
    /// a row registers picks up that row's title and description, so all
    /// rows get one with no extra code. Shares Settings → Tooltips.
    /// </summary>
    internal sealed partial class NonsenseWindow
    {
        private const float TipDelay = 0.35f;
        private const float TipWidth = 250f;

        // Set while a row is being built; Register copies them onto its controls.
        private string _rowTipTitle;
        private string _rowTip;

        private RectTransform _tipRect;
        private TextMeshProUGUI _tipTitleText;
        private TextMeshProUGUI _tipBodyText;
        private CanvasGroup _tipGroup;
        private NonsenseInteractable _tipFor;
        private float _tipSince;

        private void BuildRow(RectTransform card, NonsenseRow row, bool last)
        {
            _rowTipTitle = row.Title;
            _rowTip = row.Subtitle;
            try
            {
                BuildRowCore(card, row, last);
            }
            finally
            {
                _rowTipTitle = null;
                _rowTip = null;
            }
        }

        /// <summary>Called every frame by the menu with what the pointer is over.</summary>
        internal void UpdateTooltip(NonsenseInteractable hovered, Vector3 worldPoint)
        {
            bool enabled = _config == null || _config.ImGuiTooltips.Value;
            bool has = hovered != null && hovered.IsAlive &&
                       (!string.IsNullOrEmpty(hovered.Tip) || !string.IsNullOrEmpty(hovered.TipTitle));
            if (!enabled || !has || _root == null)
            {
                _tipFor = null;
                if (_tipRect != null && _tipRect.gameObject.activeSelf) _tipRect.gameObject.SetActive(false);
                return;
            }

            EnsureTooltip();
            if (hovered != _tipFor)
            {
                _tipFor = hovered;
                _tipSince = Time.unscaledTime;
                bool title = !string.IsNullOrEmpty(hovered.TipTitle);
                bool body = !string.IsNullOrEmpty(hovered.Tip) && hovered.Tip != hovered.TipTitle;
                _tipTitleText.text = title ? hovered.TipTitle : hovered.Tip;
                _tipBodyText.text = title && body ? hovered.Tip : string.Empty;
                _tipBodyText.gameObject.SetActive(title && body);

                // Height from the wrapped description.
                float titleH = 18f;
                float bodyH = title && body ? _tipBodyText.GetPreferredValues(_tipBodyText.text, TipWidth - 24f, 0f).y : 0f;
                _tipRect.sizeDelta = new Vector2(TipWidth, 16f + titleH + (bodyH > 0f ? bodyH + 4f : 0f));
                RectTransform bodyRect = _tipBodyText.rectTransform;
                bodyRect.offsetMin = new Vector2(12f, 8f);
                bodyRect.offsetMax = new Vector2(-12f, -(8f + titleH + 4f));
            }

            if (!_tipRect.gameObject.activeSelf) _tipRect.gameObject.SetActive(true);
            if (_tipRect.GetSiblingIndex() != _root.childCount - 1) _tipRect.SetAsLastSibling();
            _tipGroup.alpha = Mathf.Clamp01((Time.unscaledTime - _tipSince - TipDelay) * 8f);

            // Below and right of the pointer, kept inside the window.
            Vector3 local = _root.InverseTransformPoint(worldPoint);
            Rect bounds = _root.rect;
            Vector2 size = _tipRect.sizeDelta;
            float x = local.x + 14f;
            float y = local.y - 20f;
            if (x + size.x > bounds.xMax - 6f) x = local.x - 14f - size.x;
            if (y - size.y < bounds.yMin + 6f) y = local.y + 20f + size.y;
            x = Mathf.Clamp(x, bounds.xMin + 6f, bounds.xMax - 6f - size.x);
            y = Mathf.Clamp(y, bounds.yMin + 6f + size.y, bounds.yMax - 6f);
            _tipRect.anchoredPosition = new Vector2(x, y);
        }

        private void EnsureTooltip()
        {
            if (_tipRect != null) return;
            _tipRect = NonsenseUI.Rect("Tooltip", _root);
            _tipRect.anchorMin = _tipRect.anchorMax = new Vector2(0.5f, 0.5f);
            _tipRect.pivot = new Vector2(0f, 1f);
            _tipGroup = _tipRect.gameObject.AddComponent<CanvasGroup>();
            _tipGroup.blocksRaycasts = false;
            _tipGroup.interactable = false;

            Image bg = NonsenseUI.Panel(_tipRect, Theme.ToastBg, 8);
            bg.raycastTarget = false;
            RectTransform border = NonsenseUI.Rect("Border", _tipRect);
            NonsenseUI.Stretch(border);
            Image outline = NonsenseUI.Outline(border, Theme.ToastBorder, 8);
            outline.raycastTarget = false;

            RectTransform titleRect = NonsenseUI.Rect("Title", _tipRect);
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.offsetMin = new Vector2(12f, -26f);
            titleRect.offsetMax = new Vector2(-12f, -8f);
            _tipTitleText = NonsenseUI.Text(titleRect, string.Empty, 11.5f, Theme.TextPrimary, TextAlignmentOptions.Left, true);

            RectTransform bodyRect = NonsenseUI.Rect("Body", _tipRect);
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            _tipBodyText = NonsenseUI.Text(bodyRect, string.Empty, 10.5f, Theme.TextSecondary, TextAlignmentOptions.TopLeft, false, true);
            _tipRect.gameObject.SetActive(false);
        }
    }
}
