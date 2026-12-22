namespace NonsenseMenu.ImGuiMenu
{
    internal sealed partial class ImGuiSkin
    {
        /// <summary>Panorama (kdt255/Panorama-UI): see-through CS settings panel, white accents, Bahnschrift.</summary>
        private static ImGuiSkin CreatePanorama()
        {
            return new ImGuiSkin
            {
                Name = "Panorama", Frame = SkinFrame.Panorama, Panel = SkinPanel.Bare, Check = SkinCheck.WhiteBox,
                Slider = SkinSlider.Rail, ControlRight = true, RowDividers = true, Font = 4,
                HasAccent = true, Accent = Rgb(244, 246, 248), Accent2 = Rgb(200, 204, 210),
                Bg = Rgb(52, 66, 86), Bar = Rgb(34, 44, 58), Side = Rgb(64, 56, 50), Edge = Rgb(20, 24, 30, 160),
                PanelBg = Rgb(0, 0, 0, 0), PanelHead = Rgb(0, 0, 0, 0),
                Text = Rgb(215, 216, 217), TextDim = Rgb(160, 164, 170), TextOn = Rgb(244, 246, 248),
                FrameBg = Rgb(60, 62, 66, 150), FrameHover = Rgb(110, 118, 130, 160), Button = Rgb(80, 84, 90, 150), ButtonHover = Rgb(110, 118, 130, 180),
                Border = Rgb(238, 239, 240, 48), Popup = Rgb(44, 43, 43, 251), Divider = Rgb(238, 239, 240, 48),
                Round = 3f, PanelRound = 0f, FrameRound = 2f, BodyAlpha = 0.9f,
            };
        }
    }
}
