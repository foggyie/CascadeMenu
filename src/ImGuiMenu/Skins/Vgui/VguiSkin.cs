namespace NonsenseMenu.ImGuiMenu
{
    internal sealed partial class ImGuiSkin
    {
        /// <summary>VGUI (kdt255/vgui): olive GoldSrc window with bevels, Tahoma.</summary>
        private static ImGuiSkin CreateVgui()
        {
            return new ImGuiSkin
            {
                Name = "VGUI", Frame = SkinFrame.Vgui, Panel = SkinPanel.GroupBox, Check = SkinCheck.Tick,
                Slider = SkinSlider.Ticks, Font = 5,
                HasAccent = true, Accent = Rgb(196, 181, 80), Accent2 = Rgb(160, 150, 70),
                Bg = Rgb(76, 88, 68), Bar = Rgb(76, 88, 68), Side = Rgb(62, 71, 55), Edge = Rgb(40, 46, 34),
                PanelBg = Rgb(62, 71, 55), PanelHead = Rgb(62, 71, 55),
                Text = Rgb(222, 226, 212), TextDim = Rgb(160, 170, 148), TextOn = Rgb(196, 181, 80),
                FrameBg = Rgb(52, 60, 46), FrameHover = Rgb(58, 67, 51), Button = Rgb(76, 88, 68), ButtonHover = Rgb(88, 101, 79),
                Border = Rgb(136, 145, 118), Popup = Rgb(62, 71, 55), Divider = Rgb(98, 108, 86),
                Round = 0f, PanelRound = 0f, FrameRound = 0f,
            };
        }
    }
}
