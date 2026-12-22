using UnityEngine;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// One look for every notification (Dear ImGui, the 3D card shown while the
    /// menu is closed, and the macOS window): where it spawns, its style,
    /// colors, size, how long it stays and how it animates.
    /// Settings live on the Notifications page.
    /// </summary>
    internal static class NotifyStyle
    {
        internal static MenuConfig Config;

        internal static readonly string[] Places =
        {
            "Top left", "Top", "Top right", "Left", "Center", "Right", "Bottom left", "Bottom", "Bottom right"
        };

        internal static readonly string[] Hands = { "Off (in front of you)", "Pointer hand", "Left hand", "Right hand" };

        /// <summary>VR: 0 off, 1 pointer hand, 2 left, 3 right.</summary>
        internal static int Hand { get { return Config != null ? Mathf.Clamp(Config.NotifyHand.Value, 0, 3) : 0; } }

        /// <summary>The hand notifications sit on (true = left), when Hand is on.</summary>
        internal static bool HandIsLeft
        {
            get
            {
                int h = Hand;
                if (h == 2) return true;
                if (h == 3) return false;
                // Pointer hand: the one that doesn't open the menu.
                return Config != null && Config.MenuHand.Value == 1;
            }
        }

        internal static readonly string[] Looks = { "Card", "Compact (one line)", "Minimal (accent bar)", "Glass" };
        internal static readonly string[] Sizes = { "Small", "Medium", "Large" };
        internal static readonly string[] Animations = { "Slide", "Fade", "Pop" };

        // Background presets: label + hex ("" = theme, "accent" = tinted by the accent).
        internal static readonly string[] BackgroundNames = { "Menu theme", "Dark", "Black", "Light", "Midnight", "Accent tint" };
        internal static readonly string[] BackgroundValues = { "", "#15161C", "#000000", "#F2F2F5", "#141A33", "accent" };

        internal const int Card = 0, Compact = 1, Minimal = 2, Glass = 3;

        internal static int Place { get { return Config != null ? Mathf.Clamp(Config.NotifyPlace.Value, 0, 8) : 8; } }
        internal static int Column { get { return Place % 3; } }   // 0 left, 1 middle, 2 right
        internal static int Row { get { return Place / 3; } }      // 0 top, 1 middle, 2 bottom
        internal static int Look { get { return Config != null ? Mathf.Clamp(Config.NotifyLook.Value, 0, 3) : Card; } }
        internal static float Opacity { get { return Config != null ? Mathf.Clamp(Config.NotifyOpacity.Value, 0.3f, 1f) : 0.94f; } }
        internal static float Duration { get { return Config != null ? Mathf.Clamp(Config.NotifyDuration.Value, 1.5f, 12f) : 4.5f; } }
        internal static int Max { get { return Config != null ? Mathf.Clamp(Config.NotifyMax.Value, 1, 8) : 4; } }
        internal static bool Icon { get { return Config == null || Config.NotifyIcon.Value; } }
        internal static bool Timer { get { return Config == null || Config.NotifyTimer.Value; } }
        internal static int Animation { get { return Config != null ? Mathf.Clamp(Config.NotifyAnimation.Value, 0, 2) : 0; } }

        internal static float Scale
        {
            get
            {
                int size = Config != null ? Mathf.Clamp(Config.NotifySize.Value, 0, 2) : 1;
                return size == 0 ? 0.85f : size == 2 ? 1.22f : 1f;
            }
        }

        /// <summary>UI anchor for the position (y = 1 is the top).</summary>
        internal static Vector2 Anchor
        {
            get { return new Vector2(Column * 0.5f, 1f - Row * 0.5f); }
        }

        internal static Color Accent(Color fallback)
        {
            Color parsed;
            string hex = Config != null ? Config.NotifyAccent.Value : null;
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out parsed)) return parsed;
            return fallback;
        }

        /// <summary>The card color with the chosen opacity (Glass is lighter and see-through).</summary>
        internal static Color Background(Color themeBackground, Color accent)
        {
            Color color = themeBackground;
            string value = Config != null ? Config.NotifyBackground.Value : null;
            Color parsed;
            if (value == "accent") color = Color.Lerp(new Color(0.08f, 0.08f, 0.1f, 1f), accent, 0.35f);
            else if (!string.IsNullOrEmpty(value) && ColorUtility.TryParseHtmlString(value, out parsed)) color = parsed;

            float alpha = Opacity;
            if (Look == Glass)
            {
                color = Color.Lerp(color, Color.white, 0.12f);
                alpha *= 0.6f;
            }
            else if (Look == Minimal)
            {
                alpha *= 0.55f;
            }
            color.a = alpha;
            return color;
        }

        /// <summary>Text color that reads on the chosen background.</summary>
        internal static Color TextOn(Color background, Color themeText)
        {
            string value = Config != null ? Config.NotifyBackground.Value : null;
            if (string.IsNullOrEmpty(value)) return themeText;
            float luminance = 0.2126f * background.r + 0.7152f * background.g + 0.0722f * background.b;
            return luminance > 0.6f ? new Color(0.1f, 0.1f, 0.12f, 1f) : new Color(0.95f, 0.95f, 0.97f, 1f);
        }

        internal static int BackgroundIndex()
        {
            string value = Config != null ? Config.NotifyBackground.Value ?? string.Empty : string.Empty;
            for (int i = 0; i < BackgroundValues.Length; i++)
            {
                if (string.Equals(BackgroundValues[i], value, System.StringComparison.OrdinalIgnoreCase)) return i;
            }
            return 0;
        }

        /// <summary>0..1 entry progress -> how far the card is pushed in from its edge (slide) or scaled (pop).</summary>
        internal static Vector2 SlideFrom
        {
            get
            {
                // Slide in from the nearest edge.
                if (Column == 0) return new Vector2(-1f, 0f);
                if (Column == 2) return new Vector2(1f, 0f);
                return Row == 2 ? new Vector2(0f, -1f) : new Vector2(0f, 1f);
            }
        }
    }
}
