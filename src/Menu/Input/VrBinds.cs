using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Controller-button binding checker.
    ///
    /// Knows which physical buttons open the menu (Settings → Input: menu hand
    /// + open mode + the optional extra VR bind) and which buttons other mods
    /// use, so a bind never silently clashes:
    ///  - a button that opens the menu is refused (one press would do both);
    ///  - a button shared with another mod or Acrobatics is allowed but flagged.
    /// </summary>
    internal static class VrBinds
    {
        private static readonly List<VrBindSetting> All = new List<VrBindSetting>();

        private static MenuConfig Config
        {
            get
            {
                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                return menu != null ? menu.Config : null;
            }
        }

        internal static void Register(VrBindSetting bind)
        {
            if (bind != null && !All.Contains(bind)) All.Add(bind);
        }

        /// <summary>Every button that currently opens or closes the menu.</summary>
        internal static List<VrButton> MenuButtons()
        {
            var buttons = new List<VrButton>(3);
            MenuConfig config = Config;
            if (config == null) return buttons;

            bool right = config.MenuHand.Value == 1;
            switch (config.MenuOpenMode.Value)
            {
                case 0: buttons.Add(right ? VrButton.RightSecondary : VrButton.LeftSecondary); break;
                case 1: buttons.Add(right ? VrButton.RightStick : VrButton.LeftStick); break;
                case 2: buttons.Add(right ? VrButton.RightPrimary : VrButton.LeftPrimary); break;
                case 3:
                    buttons.Add(right ? VrButton.RightSecondary : VrButton.LeftSecondary);
                    buttons.Add(right ? VrButton.RightStick : VrButton.LeftStick);
                    break;
            }

            VrButton extra = VrInput.Parse(config.MenuButton.Value);
            if (extra != VrButton.None && !buttons.Contains(extra)) buttons.Add(extra);
            return buttons;
        }

        internal static bool OpensMenu(VrButton button)
        {
            return button != VrButton.None && MenuButtons().Contains(button);
        }

        /// <summary>Who else uses this button (null when nobody).</summary>
        internal static string SharedWith(VrButton button, VrBindSetting except)
        {
            if (button == VrButton.None) return null;
            MenuConfig config = Config;
            if (config != null && VrInput.Parse(config.AcrobaticsButton.Value) == button) return "Acrobatics";

            for (int i = 0; i < All.Count; i++)
            {
                VrBindSetting other = All[i];
                if (other == null || other == except || other.Button != button || other.Owner == null) continue;
                // A toggle bind works even while its mod is off (it turns it on),
                // so it always counts. A mod's own action button only counts while armed.
                if (other.TogglesOwner) return other.Owner.Name + " (on/off)";
                if (other.Owner.Enabled) return other.Owner.Name;
            }
            return null;
        }

        /// <summary>One line for the settings page, e.g. "Right hand · OK".</summary>
        internal static string Describe(VrButton button, VrBindSetting self)
        {
            if (button == VrButton.None) return "Not bound";
            string hand = VrInput.HandOf(button);
            if (OpensMenu(button)) return hand + " · also opens the menu!";
            string shared = SharedWith(button, self);
            if (shared != null) return hand + " · shared with " + shared;
            string game = VrInput.GameUse(button);
            if (game != null) return hand + " · OK, but the game also uses it for " + game;
            if (VrInput.IsStickPush(button)) return hand + " · OK (paused while the menu is open)";
            return hand + " · OK, no conflicts";
        }

        internal static bool HasProblem(VrButton button, VrBindSetting self)
        {
            return button != VrButton.None &&
                   (OpensMenu(button) || SharedWith(button, self) != null || VrInput.GameUse(button) != null);
        }

        /// <summary>Every mod's on/off controller bind, for the registry's input loop.</summary>
        internal static List<VrBindSetting> Binds
        {
            get { return All; }
        }

        /// <summary>Text for the menu-button settings: which mod binds would now clash.</summary>
        internal static string MenuConflicts()
        {
            List<VrButton> menuButtons = MenuButtons();
            var names = new List<string>();
            for (int i = 0; i < All.Count; i++)
            {
                VrBindSetting bind = All[i];
                if (bind == null || bind.Owner == null || bind.Button == VrButton.None) continue;
                if (menuButtons.Contains(bind.Button)) names.Add(bind.Owner.Name + " (" + VrInput.Name(bind.Button) + ")");
            }
            return names.Count == 0 ? null : string.Join(", ", names.ToArray());
        }

        /// <summary>Human-readable list of the menu's own buttons.</summary>
        internal static string MenuButtonsText()
        {
            List<VrButton> buttons = MenuButtons();
            if (buttons.Count == 0) return "Keyboard only";
            var names = new string[buttons.Count];
            for (int i = 0; i < buttons.Count; i++) names[i] = VrInput.Name(buttons[i]);
            return string.Join(" + ", names);
        }

        internal static void Toast(string title, string message)
        {
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            if (menu != null) menu.ShowToast(title, message);
        }
    }

    /// <summary>
    /// A controller-button bind owned by one mod: a dropdown on the mod's
    /// settings page, a live "Button check" line under it, and press / hold
    /// reads for the mod. Picking a button that opens the menu is refused.
    /// </summary>
    internal sealed class VrBindSetting
    {
        internal readonly Mod Owner;
        internal VrButton Button;

        /// <summary>
        /// True for the on/off bind every mod gets (it switches the mod
        /// itself). False for a mod's own action button (Ghost, Checkpoint...).
        /// </summary>
        internal readonly bool TogglesOwner;

        /// <summary>Called after the button changes (used to save it).</summary>
        internal Action Changed;

        private bool _wasHeld;

        internal VrBindSetting(Mod owner, VrButton defaultButton, bool togglesOwner = false)
        {
            Owner = owner;
            Button = defaultButton;
            TogglesOwner = togglesOwner;
            VrBinds.Register(this);
        }

        /// <summary>
        /// Picks a new button, refusing menu buttons and warning on shared
        /// ones. Returns false when the choice was refused.
        /// </summary>
        internal bool TrySet(VrButton next)
        {
            if (next != VrButton.None && VrBinds.OpensMenu(next))
            {
                VrBinds.Toast("Button in use",
                    VrInput.Name(next) + " opens your menu. Pick another button, or change the menu button in Settings → Input.");
                return false;
            }
            Button = next;
            _wasHeld = true; // the press that picked it must not fire it
            if (Changed != null) Changed();

            string shared = VrBinds.SharedWith(next, this);
            string game = VrInput.GameUse(next);
            if (shared != null)
            {
                VrBinds.Toast("Shared button", VrInput.Name(next) + " is also used by " + shared + ".");
            }
            else if (game != null)
            {
                VrBinds.Toast("Heads up", VrInput.Name(next) + " is also used by the game for " + game + ".");
            }
            return true;
        }

        /// <summary>Adds the dropdown + checker rows. Call from the mod constructor.</summary>
        internal void AddTo(Action<ModSetting> add, string title = "Controller button")
        {
            add(ModSetting.Dropdown("vrButton", title,
                "Which controller button triggers this mod (left or right hand)",
                VrInput.ButtonNames,
                () => (int)Button,
                value => TrySet(VrInput.FromIndex(value))));

            add(ModSetting.Info("vrCheck", "Button check",
                "Which hand it is on, and whether it clashes with the menu or another mod",
                () => VrBinds.Describe(Button, this),
                () => VrBinds.HasProblem(Button, this)));
        }

        /// <summary>
        /// True on the frame the button goes down. A menu-opening button never
        /// counts (for saves made before the checker, or after the menu button changed).
        /// </summary>
        internal bool Pressed()
        {
            bool held = Held();
            bool pressed = held && !_wasHeld;
            _wasHeld = held;
            return pressed;
        }

        internal bool Held()
        {
            if (Button == VrButton.None || VrBinds.OpensMenu(Button)) return false;
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            if (menu != null && (menu.IsTyping || menu.IsRebinding)) return false;
            // The stick scrolls and moves the menu while it is open.
            if (VrInput.IsStickPush(Button) && NonsenseMenuBehaviour.IsMenuOpen) return false;
            try
            {
                return VrInput.Held(Button);
            }
            catch
            {
                return false;
            }
        }
    }
}
