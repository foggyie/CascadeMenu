namespace NonsenseMenu.ImGuiMenu
{
    internal sealed partial class ImGuiSkin
    {
        /// <summary>Neverlose (kdt255/Neverlose-Reloaded): navy sidebar, pill switches, blue accent, Inter.</summary>
        private static ImGuiSkin CreateNeverlose()
        {
            return new ImGuiSkin
            {
                Name = "Neverlose", Frame = SkinFrame.Neverlose, Panel = SkinPanel.LabelAbove, Check = SkinCheck.Pill,
                Slider = SkinSlider.Track, ControlRight = true, RowDividers = true, Font = 3,
                HasAccent = true, Accent = Rgb(74, 128, 255), Accent2 = Rgb(110, 160, 255),
                Bg = Rgb(17, 21, 28), Bar = Rgb(17, 21, 28), Side = Rgb(35, 40, 49), Edge = Rgb(8, 10, 14),
                PanelBg = Rgb(12, 15, 21), PanelHead = Rgb(12, 15, 21),
                Text = Rgb(222, 227, 236), TextDim = Rgb(122, 130, 145), TextOn = Rgb(240, 243, 248),
                FrameBg = Rgb(24, 28, 37), FrameHover = Rgb(30, 35, 45), Button = Rgb(28, 33, 43), ButtonHover = Rgb(36, 42, 54),
                Border = Rgb(30, 35, 45), Popup = Rgb(19, 23, 31), Divider = Rgb(26, 31, 40),
                Round = 14f, PanelRound = 9f, FrameRound = 5f,
            };
        }
    }
}
