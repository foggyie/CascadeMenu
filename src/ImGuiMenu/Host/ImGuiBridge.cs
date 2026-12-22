using System;
using System.Runtime.CompilerServices;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>What the rest of the menu can ask of the Dear ImGui menu.</summary>
    internal interface IImGuiMenu
    {
        bool IsOpen { get; }
        bool WantsKeyboard { get; }
        void SetOpen(bool open);
        void ShowPage(NonsensePage page);
        void Navigate(string tag, string title);
        void Rebuild();
        void Back();
        void Toast(string title, string message);
        void Confirm(string title, string message, string confirmText, Action onConfirm);
        void Recenter();

        /// <summary>True when notifications are drawn by the ImGui overlay layer.</summary>
        bool OverlayToasts { get; }

        /// <summary>Shows a notification on the ImGui overlay layer (menu open or closed).</summary>
        void Notify(string title, string message);
    }

    /// <summary>
    /// The only door into the Dear ImGui menu. It holds no ImGuiNET types,
    /// so NonsenseMenuBehaviour can call it freely: the binding is loaded only
    /// when the "Dear ImGui" menu style is actually used.
    /// </summary>
    internal static class ImGuiBridge
    {
        private static IImGuiMenu _host;
        private static bool _failedLogged;

        internal static bool IsOpen
        {
            get { return _host != null && _host.IsOpen; }
        }

        internal static bool WantsKeyboard
        {
            get { return _host != null && _host.IsOpen && _host.WantsKeyboard; }
        }

        /// <summary>Why the ImGui menu is unavailable (null when it works).</summary>
        internal static string Problem
        {
            get { return ImGuiRuntime.Error; }
        }

        /// <summary>Starts the ImGui menu on first use. False when it cannot run here.</summary>
        internal static bool Ensure(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            if (_host != null) return true;
            if (!ImGuiRuntime.Prepare())
            {
                if (!_failedLogged)
                {
                    _failedLogged = true;
                    Plugin.Log?.LogError("Dear ImGui menu unavailable: " + ImGuiRuntime.Error);
                }
                return false;
            }

            try
            {
                _host = Create(menu, config);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Dear ImGui menu failed to start: " + exception);
                _host = null;
            }
            return _host != null;
        }

        // Kept out of line so ImGuiHost (and ImGuiNET) only load after Prepare().
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IImGuiMenu Create(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            ImGuiHost host = Plugin.Root.AddComponent<ImGuiHost>();
            if (!host.Initialize(menu, config))
            {
                UnityEngine.Object.Destroy(host);
                return null;
            }
            return host;
        }

        internal static void SetOpen(bool open)
        {
            if (_host != null) _host.SetOpen(open);
        }

        internal static void Toggle(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            if (IsOpen)
            {
                _host.SetOpen(false);
                return;
            }
            if (Ensure(menu, config)) _host.SetOpen(true);
            else menu.ShowToast("Dear ImGui unavailable", ImGuiRuntime.Error ?? "It could not start on this PC.");
        }

        internal static bool ShowPage(NonsensePage page)
        {
            if (!IsOpen || page == null) return false;
            _host.ShowPage(page);
            return true;
        }

        internal static bool Navigate(string tag, string title)
        {
            if (!IsOpen) return false;
            _host.Navigate(tag, title);
            return true;
        }

        internal static bool Rebuild()
        {
            if (!IsOpen) return false;
            _host.Rebuild();
            return true;
        }

        internal static bool Back()
        {
            if (!IsOpen) return false;
            _host.Back();
            return true;
        }

        internal static bool Toast(string title, string message)
        {
            if (Notify(title, message)) return true;
            if (!IsOpen) return false;
            _host.Toast(title, message);
            return true;
        }

        /// <summary>Routes a notification to ImGui when "ImGui Notifications" is on.</summary>
        internal static bool Notify(string title, string message)
        {
            if (_host == null || !_host.OverlayToasts) return false;
            _host.Notify(title, message);
            return true;
        }

        private static bool _overlayStartFailed;

        /// <summary>Set by Settings (window size / reset) so the PC window is re-sized and centered next frame.</summary>
        internal static bool ResetWindow;

        /// <summary>
        /// Starts ImGui just for notifications / HUDs when those options are on,
        /// whatever the menu style. Gives up quietly (once) if ImGui cannot run.
        /// </summary>
        internal static void EnsureOverlays(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            if (_host != null || _overlayStartFailed || config == null) return;
            if (!config.UseImGuiNotifications && !config.UseImGuiHuds) return;
            if (!Ensure(menu, config)) _overlayStartFailed = true;
        }

        internal static bool Confirm(string title, string message, string confirmText, Action onConfirm)
        {
            if (!IsOpen) return false;
            _host.Confirm(title, message, confirmText, onConfirm);
            return true;
        }

        internal static bool Recenter()
        {
            if (!IsOpen) return false;
            _host.Recenter();
            return true;
        }
    }
}
