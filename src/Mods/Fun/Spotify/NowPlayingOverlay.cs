using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Overlays;
using UnityEngine;

namespace NonsenseMenu.Mods.Fun
{
    /// <summary>Shows the current song on the game HUD. Needs Spotify / Now Playing on.</summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class NowPlayingOverlay : OverlayMod
    {
        public NowPlayingOverlay()
        {
            Name = "Now Playing";
            DefaultAnchor = HudAnchor.BottomCenter;
            DefaultSlot = 0;
            Design = HudDesign.TerminalWindow;
            BadgeTitle = "NOW PLAYING";
            AccentColor = new Color(0.11f, 0.85f, 0.44f, 1f);
            CardWidth = 360f;
            CardHeight = 96f;
            FontSize = 18f;
            SortingOrder = 236;
            AutoSize = true;
            RefreshInterval = 0.5f;
        }

        protected override string Build()
        {
            if (SpotifyMod.Instance == null || !SpotifyMod.Instance.Enabled)
                return "<color=#647082>turn on Spotify / Now Playing (Fun tab)</color>";
            return SpotifyMod.NowPlaying;
        }
    }
}
