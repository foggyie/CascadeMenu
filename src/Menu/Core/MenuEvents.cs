using System;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Things happening in the menu that other features can listen to
    /// (Custom Menu Sounds): a click on any menu item and a page change.
    /// Every menu style raises them; listeners can't break the menu.
    /// </summary>
    internal static class MenuEvents
    {
        internal static event Action Clicked;
        internal static event Action PageChanged;

        internal static void RaiseClicked()
        {
            try { Clicked?.Invoke(); } catch (Exception e) { Plugin.Log?.LogDebug("Menu click listener: " + e.Message); }
        }

        internal static void RaisePageChanged()
        {
            try { PageChanged?.Invoke(); } catch (Exception e) { Plugin.Log?.LogDebug("Menu page listener: " + e.Message); }
        }

        /// <summary>Is any menu style open right now?</summary>
        internal static bool AnyOpen
        {
            get
            {
                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                return menu != null && menu.AnyMenuOpen;
            }
        }
    }
}
