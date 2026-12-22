namespace NonsenseMenu.ImGuiMenu
{
    internal sealed partial class ImGuiSkin
    {
        /// <summary>Primordial: grey panels with header strips, rounded boxes, Inter.</summary>
        private static ImGuiSkin CreatePrimordial()
        {
            return new ImGuiSkin
            {
                Name = "Primordial", Frame = SkinFrame.Primordial, Panel = SkinPanel.Strip, Check = SkinCheck.Box,
                Slider = SkinSlider.Thin, Font = 3,
                Bg = Rgb(29, 29, 29), Bar = Rgb(41, 41, 41), Side = Rgb(34, 34, 34), Edge = Rgb(11, 11, 10),
                PanelBg = Rgb(34, 34, 34), PanelHead = Rgb(41, 41, 41),
                Text = Rgb(200, 200, 200), TextDim = Rgb(127, 126, 126), TextOn = Rgb(230, 230, 230),
                FrameBg = Rgb(24, 24, 24), FrameHover = Rgb(30, 30, 30), Button = Rgb(41, 41, 41), ButtonHover = Rgb(52, 52, 52),
                Border = Rgb(41, 41, 41), Popup = Rgb(29, 29, 29), Divider = Rgb(41, 41, 41),
                Round = 10f, PanelRound = 10f, FrameRound = 6f,
            };
        }
    }
}
