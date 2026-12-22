using NonsenseMenu.Menu;
using UnityEngine;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>How the window around the pages is laid out.</summary>
    internal enum SkinFrame
    {
        /// <summary>Top bar, sidebar sub-tabs, icon tabs along the bottom.</summary>
        Primordial,
        /// <summary>Gradient banner with stars and icon tabs, sub-tab dropdown, footer with you + search.</summary>
        Astral,
        /// <summary>Left sidebar with brand + pages + you, top bar with sub-tab pills and search.</summary>
        Neverlose,
        /// <summary>Big title, text tabs with an underline, a smaller sub-tab row, translucent body.</summary>
        Panorama,
        /// <summary>Olive GoldSrc window: title + icon tabs, sub-tab row, inset content.</summary>
        Vgui,
        /// <summary>Skeet / gamesense: rainbow line, icon tab column on the left, dark textured body.</summary>
        Skeet,
    }

    /// <summary>How a part (group of rows) is boxed.</summary>
    internal enum SkinPanel
    {
        /// <summary>Rounded box with a header strip and an accent line (primordial).</summary>
        Strip,
        /// <summary>Box with a centered bold title strip (astral).</summary>
        Centered,
        /// <summary>Small uppercase label above a rounded card (neverlose).</summary>
        LabelAbove,
        /// <summary>No box: a big section title and rows with dividers (panorama).</summary>
        Bare,
        /// <summary>Thin group box with the title cut into the top border (vgui).</summary>
        GroupBox,
        /// <summary>Dark inset box, title cut into the top border (skeet).</summary>
        Skeet,
    }

    /// <summary>The look of an on/off switch.</summary>
    internal enum SkinCheck
    {
        /// <summary>Rounded box that fills with the accent, dark check mark.</summary>
        Box,
        /// <summary>Rounded box that fills with the accent, white check mark.</summary>
        BoxLight,
        /// <summary>Pill switch with a sliding knob.</summary>
        Pill,
        /// <summary>White filled box with a dark check (panorama).</summary>
        WhiteBox,
        /// <summary>Small square with a light tick, no fill (vgui).</summary>
        Tick,
        /// <summary>Tiny grey gradient square that fills with an accent gradient (skeet).</summary>
        Skeet,
    }

    /// <summary>The look of a slider.</summary>
    internal enum SkinSlider
    {
        Thin,
        Gradient,
        Track,
        Rail,
        Ticks,
        Skeet,
    }

    /// <summary>
    /// One menu skin: palette, shapes and which layout pieces it uses.
    /// All skins share the same pages, rows and mods; only drawing differs.
    /// </summary>
    internal sealed partial class ImGuiSkin
    {
        public string Name;
        public SkinFrame Frame;
        public SkinPanel Panel;
        public SkinCheck Check;
        public SkinSlider Slider;
        /// <summary>Label left, control on the right (else check box first, label after).</summary>
        public bool ControlRight;
        /// <summary>Thin lines between rows inside a panel.</summary>
        public bool RowDividers;
        /// <summary>The skin's own accent (used unless Colors = Custom accent).</summary>
        public bool HasAccent;
        public Color Accent;
        /// <summary>Second gradient color (banner, slider fill).</summary>
        public Color Accent2;
        /// <summary>0 pixel, 1 Segoe UI, 2 Consolas, 3 Inter, 4 Bahnschrift, 5 Tahoma, 6 Verdana.</summary>
        public int Font;

        public Color Bg, Bar, Side, Edge, PanelBg, PanelHead, Text, TextDim, TextOn;
        public Color FrameBg, FrameHover, Button, ButtonHover, Border, Popup, Divider;
        public float Round, PanelRound, FrameRound;
        /// <summary>Opacity of the window body (panorama is see-through).</summary>
        public float BodyAlpha = 1f;

        private static Color Rgb(int r, int g, int b, int a = 255)
        {
            return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
        }

        public static readonly string[] Names = { "Nonsense", "Primordial", "Astral", "Neverlose", "Panorama", "VGUI", "Skeet" };

        /// <summary>Every skin, by its Settings index. Each one is defined in its own folder (Skins/&lt;Name&gt;/).</summary>
        private static readonly ImGuiSkin[] All =
        {
            null, // 0 = Nonsense (the regular layout, not a skin)
            CreatePrimordial(),
            CreateAstral(),
            CreateNeverlose(),
            CreatePanorama(),
            CreateVgui(),
            CreateSkeet(),
        };
        /// <summary>A skin by its Settings index (null for 0, the regular layout).</summary>
        internal static ImGuiSkin At(int index) { return index > 0 && index < All.Length ? All[index] : null; }

        /// <summary>Used if skin code runs without a picked skin (never null).</summary>
        internal static ImGuiSkin Fallback
        {
            get { return All[1]; }
        }

        /// <summary>Label color of a check-first row when it is off.</summary>
        public Color LabelOff
        {
            get { return Frame == SkinFrame.Vgui || Frame == SkinFrame.Skeet ? Text : Frame == SkinFrame.Primordial ? new Color(140f / 255f, 140f / 255f, 140f / 255f, 1f) : TextDim; }
        }

        /// <summary>The skin picked in settings, or null for the regular Nonsense layout / Simple mode.</summary>
        internal static ImGuiSkin For(MenuConfig config)
        {
            if (config == null || config.ImGuiSimple.Value) return null;
            int id = config.ImGuiSkin.Value;
            return id > 0 && id < All.Length ? All[id] : null;
        }

        /// <summary>The accent this skin wants, unless the player picked a custom accent.</summary>
        internal static bool TryAccent(MenuConfig config, out Color accent)
        {
            ImGuiSkin skin = For(config);
            if (skin != null && skin.HasAccent && config.ImGuiColorMode.Value != 1)
            {
                accent = skin.Accent;
                return true;
            }
            accent = default(Color);
            return false;
        }
    }
}
