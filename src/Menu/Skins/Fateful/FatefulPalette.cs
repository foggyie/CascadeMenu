using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Fateful's colour tokens, copied from the original IndigoDark theme
    /// (<c>Fateful/Core/UI/Kit/Palette.cs</c>). The menu is a grey glass
    /// surface with a single accent colour; every widget is derived from these
    /// values so the whole skin can be re-tinted by changing <see cref="Accent"/>.
    /// </summary>
    internal static class FatefulPalette
    {
        // MonoDark(0.075f, 0f): the IndigoDark theme.
        internal static readonly Color Panel = Grey(0.075f);
        internal static readonly Color Surface = Grey(0.125f);
        internal static readonly Color SurfaceHover = Grey(0.175f);
        internal static readonly Color SurfaceSunken = Grey(0.045f);
        internal static readonly Color Popover = Grey(0.105f);
        internal static readonly Color Track = Grey(0.225f);

        internal static readonly Color Border = Grey(0.15f);
        internal static readonly Color BorderStrong = Grey(0.235f);

        internal static readonly Color Text = Color.white;
        internal static readonly Color TextDim = Grey(0.71f);
        internal static readonly Color TextMuted = Grey(0.49f);

        internal static readonly Color Knob = Color.white;
        internal static readonly Color KnobOff = Grey(0.54f);
        internal static readonly Color Star = Hex("D7E46A");

        internal static readonly Color Danger = Hex("EF5B5B");
        internal static readonly Color Success = Hex("44D49A");
        internal static readonly Color Warning = Hex("F2B655");

        /// <summary>Fateful's eight accent presets, in the original order.</summary>
        internal static readonly Color[] Presets =
        {
            Hex("3B82F6"), // Blue
            Hex("6366F1"), // Indigo
            Hex("A855F7"), // Purple
            Hex("F43F5E"), // Rose
            Hex("F97316"), // Orange
            Hex("EAB308"), // Yellow
            Hex("22C55E"), // Green
            Hex("06B6D4")  // Cyan
        };

        internal static readonly string[] PresetNames =
        {
            "Blue", "Indigo", "Purple", "Rose", "Orange", "Yellow", "Green", "Cyan"
        };

        /// <summary>The live accent colour (also used for selected rows and switches).</summary>
        internal static Color Accent = Presets[0];

        internal static void SetAccent(int index)
        {
            Accent = Presets[Mathf.Clamp(index, 0, Presets.Length - 1)];
        }

        internal static string AccentName(int index)
        {
            return PresetNames[Mathf.Clamp(index, 0, PresetNames.Length - 1)];
        }

        internal static Color Alpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        internal static Color Grey(float value)
        {
            value = Mathf.Clamp01(value);
            return new Color(value, value, value, 1f);
        }

        internal static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }

        internal static string ToHex(Color color)
        {
            return "#" + ColorUtility.ToHtmlStringRGB(color);
        }
    }
}
