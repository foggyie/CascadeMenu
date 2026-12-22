using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// Runtime state for one <see cref="NonsensePlayerRow"/>. Polling here (instead
    /// of rebuilding the page) keeps the list stable while players tap, get muted
    /// or become the selected target.
    /// </summary>
    internal sealed class NonsensePlayerView : MonoBehaviour
    {
        public Image Background;
        public Image SelectionBar;
        public Image Avatar;
        public GameObject TapBadge;
        public TMP_Text NameLabel;
        public TMP_Text MuteLabel;

        public Func<bool> IsSelected;
        public Func<bool> IsTapping;
        public Func<bool> IsMuted;
        public Func<Color> GetColor;

        private NonsenseTheme _theme;
        private bool _selected;
        private bool _tapping;
        private bool _muted;
        private Color _avatarColor = new Color(-1f, -1f, -1f, -1f);
        private float _nextPoll;
        private int _themeVersion = -1;

        public void Configure(
            NonsenseTheme theme,
            Func<bool> selected,
            Func<bool> tapping,
            Func<bool> muted)
        {
            _theme = theme;
            IsSelected = selected;
            IsTapping = tapping;
            IsMuted = muted;
            Apply(true);
        }

        /// <summary>The row's player; when they leave the row hides itself (no list refresh).</summary>
        public string UserId;
        private float _nextPresenceCheck;

        private void Update()
        {
            if (!string.IsNullOrEmpty(UserId) && Time.unscaledTime >= _nextPresenceCheck)
            {
                _nextPresenceCheck = Time.unscaledTime + 0.4f;
                if (!PlayerRoster.Contains(UserId))
                {
                    gameObject.SetActive(false); // the layout group closes the gap
                    return;
                }
            }

            if (_theme != null && _themeVersion != _theme.Version)
            {
                Apply(true);
                _nextPoll = Time.unscaledTime + 0.12f;
                return;
            }

            UpdatePlatformBadge();

            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.12f;
            Apply(false);
        }

        /// <summary>The player's name as listed (the badge is added after it).</summary>
        public string BaseName;
        private float _nextBadge;

        /// <summary>[QUEST] in green, [STEAM] in blue, [PC] in purple after the name (once their cosmetics load).</summary>
        private void UpdatePlatformBadge()
        {
            if (NameLabel == null || string.IsNullOrEmpty(UserId) || Time.unscaledTime < _nextBadge) return;
            _nextBadge = Time.unscaledTime + 1f;
            string badge = PlayerActions.PlatformBadge(PlayerActions.FindPlayer(UserId), null);
            string text = string.IsNullOrEmpty(badge) ? BaseName : BaseName + "  " + badge;
            if (text != null && NameLabel.text != text)
            {
                NameLabel.richText = true;
                NameLabel.text = text;
            }
        }

        private void Apply(bool force)
        {
            if (Avatar != null && GetColor != null)
            {
                Color color = GetColor();
                if (force || color != _avatarColor)
                {
                    _avatarColor = color;
                    Avatar.color = color;
                }
            }

            bool selected = IsSelected != null && IsSelected();
            bool tapping = IsTapping != null && IsTapping();
            bool muted = IsMuted != null && IsMuted();

            bool themeChanged = _theme != null && _themeVersion != _theme.Version;
            if (!force && !themeChanged && selected == _selected && tapping == _tapping && muted == _muted)
            {
                return;
            }

            if (_theme != null) _themeVersion = _theme.Version;
            _selected = selected;
            _tapping = tapping;
            _muted = muted;

            if (Background != null && _theme != null)
            {
                // Derived from the live theme so a preset switch repaints the
                // selected and idle player cards without rebuilding the page.
                Background.color = selected
                    ? _theme.Accent.WithAlpha(_theme.IsDark ? 0.22f : 0.16f)
                    : _theme.AvatarBg.WithAlpha(_theme.IsDark ? 0.035f : 0.025f);
            }

            if (SelectionBar != null)
            {
                SelectionBar.gameObject.SetActive(selected);
            }

            if (TapBadge != null)
            {
                TapBadge.SetActive(tapping);
            }

            if (NameLabel != null && _theme != null)
            {
                NonsenseTheme.SetGraphicColor(NameLabel, muted ? _theme.TextTertiary : _theme.TextPrimary);
            }

            if (MuteLabel != null)
            {
                MuteLabel.text = muted ? "Unmute" : "Mute";
            }
        }
    }
}
