namespace NonsenseMenu.ImGuiMenu
{
    internal sealed partial class ImGuiSkin
    {
        /// <summary>Astral (kdt255/Astral-Remake): salmon gradient banner, slate panels, Inter.</summary>
        private static ImGuiSkin CreateAstral()
        {
            return new ImGuiSkin
            {
                Name = "Astral", Frame = SkinFrame.Astral, Panel = SkinPanel.Centered, Check = SkinCheck.BoxLight,
                Slider = SkinSlider.Gradient, Font = 3,
                HasAccent = true, Accent = Rgb(236, 104, 116), Accent2 = Rgb(244, 164, 96),
                Bg = Rgb(34, 37, 47), Bar = Rgb(41, 44, 56), Side = Rgb(41, 44, 56), Edge = Rgb(18, 19, 25),
                PanelBg = Rgb(40, 43, 55), PanelHead = Rgb(46, 49, 62),
                Text = Rgb(236, 237, 242), TextDim = Rgb(150, 153, 166), TextOn = Rgb(255, 255, 255),
                FrameBg = Rgb(31, 34, 44), FrameHover = Rgb(36, 39, 50), Button = Rgb(48, 51, 65), ButtonHover = Rgb(58, 61, 76),
                Border = Rgb(52, 55, 69), Popup = Rgb(36, 39, 50), Divider = Rgb(52, 55, 69),
                Round = 8f, PanelRound = 6f, FrameRound = 4f,
            };
        }
    }
}
