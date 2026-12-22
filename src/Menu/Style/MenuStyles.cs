namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Every menu style in one list (MenuStyle value = index), with a short
    /// line about each, so every menu's style switcher shows the same choices.
    /// </summary>
    internal static class MenuStyles
    {
        internal static readonly string[] Names =
        {
            "macOS Window", "Glass Handheld", "Dear ImGui", "Wave", "Fateful", "Flow",
            "Sketch", "Click GUI", "Aura", "Orbit", "Template", "Synapse", "Onyx"
        };

        internal static readonly string[] Blurbs =
        {
            "Desktop-style window with a sidebar",
            "Small glass panel on your wrist",
            "Dense developer-style window",
            "Retro pixel menu",
            "Fateful's own look",
            "Dark panel with switches and sliders",
            "Hand-drawn board like the game's screens",
            "Every tab a column side by side",
            "Gradient pill rows and an icon rail",
            "Cards that curve around you",
            "Classic hand-held menu with page arrows",
            "Hold it in your hand, touch to press",
            "Clean client window with cards and configs"
        };

        internal static string Name(int style)
        {
            return style >= 0 && style < Names.Length ? Names[style] : "Style " + style;
        }
    }
}
