namespace NonsenseMenu.ImGuiMenu
{
    internal sealed partial class ImGuiSkin
    {
        /// <summary>Skeet / gamesense: near-black window, rainbow top line, icon tab column, inset group boxes, green accent, Verdana.</summary>
        private static ImGuiSkin CreateSkeet()
        {
            return new ImGuiSkin
            {
                Name = "Skeet", Frame = SkinFrame.Skeet, Panel = SkinPanel.Skeet, Check = SkinCheck.Skeet,
                Slider = SkinSlider.Skeet, Font = 6,
                HasAccent = true, Accent = Rgb(141, 188, 0), Accent2 = Rgb(96, 128, 0),
                Bg = Rgb(12, 12, 12), Bar = Rgb(12, 12, 12), Side = Rgb(12, 12, 12), Edge = Rgb(0, 0, 0),
                PanelBg = Rgb(23, 23, 23), PanelHead = Rgb(23, 23, 23),
                Text = Rgb(205, 205, 205), TextDim = Rgb(128, 128, 128), TextOn = Rgb(205, 205, 205),
                FrameBg = Rgb(31, 31, 31), FrameHover = Rgb(41, 41, 41), Button = Rgb(34, 34, 34), ButtonHover = Rgb(40, 40, 40),
                Border = Rgb(10, 10, 10), Popup = Rgb(34, 33, 34), Divider = Rgb(40, 40, 40),
                Round = 0f, PanelRound = 0f, FrameRound = 0f,
            };
        }
    }
}
