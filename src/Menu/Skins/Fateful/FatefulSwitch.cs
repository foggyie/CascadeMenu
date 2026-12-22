using System;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Keeps one Fateful row switch in sync with its live state. The real
    /// switch springs between two stops: the track fades from grey to the
    /// accent colour and the white knob slides across, both damped so a
    /// change never snaps.
    /// </summary>
    internal sealed class FatefulSwitch : MonoBehaviour
    {
        private const float Inset = 2.5f;

        private Image _track;
        private RectTransform _knob;
        private Image _knobImage;
        private Func<bool> _isOn;
        private bool _known;
        private float _t;
        private Color _accent;

        internal void Bind(Image track, RectTransform knob, Func<bool> isOn)
        {
            _track = track;
            _knob = knob;
            _knobImage = knob != null ? knob.GetComponent<Image>() : null;
            _isOn = isOn;
            _known = false;
            _t = Read() ? 1f : 0f;
            _accent = FatefulPalette.Accent;
            Apply();
        }

        private bool Read()
        {
            try
            {
                return _isOn != null && _isOn();
            }
            catch
            {
                return false;
            }
        }

        private void LateUpdate()
        {
            bool on = Read();
            bool accent = FatefulPalette.Accent != _accent;
            if (_known && !on && _t <= 0.0001f && !accent) return;
            if (_known && on && _t >= 0.9999f && !accent) return;
            _known = true;
            _accent = FatefulPalette.Accent;
            _t = Mathf.Lerp(_t, on ? 1f : 0f, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            if (on && _t > 0.995f) _t = 1f;
            if (!on && _t < 0.005f) _t = 0f;
            Apply();
        }

        private void Apply()
        {
            if (_track != null)
                _track.color = Color.Lerp(FatefulPalette.Track, FatefulPalette.Accent, _t);
            if (_knobImage != null)
                _knobImage.color = Color.Lerp(FatefulPalette.KnobOff, FatefulPalette.Knob, _t);

            if (_knob == null) return;
            var parent = _knob.parent as RectTransform;
            if (parent == null) return;
            float width = parent.rect.width;
            float height = parent.rect.height;
            float diameter = Mathf.Max(6f, height - Inset * 2f);
            _knob.sizeDelta = new Vector2(diameter, diameter);
            float off = Inset;
            float on = width - Inset - diameter;
            _knob.anchoredPosition = new Vector2(Mathf.Lerp(off, on, _t), 0f);
        }
    }
}
