using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;
using NonsenseMenu.Mods.Core;

namespace NonsenseMenu.Mods.Desktop
{
    /// <summary>
    /// Window unlocker: takes the PC game window out of fullscreen and makes it
    /// a normal Windows window that can be resized, maximized, minimized and
    /// snapped. Turning it off puts back the mode and size the game had before.
    ///
    /// Unity rewrites the window style whenever the mode or resolution changes,
    /// so the resizable frame is re-added a few frames after every change and
    /// then checked once a second.
    ///
    /// If Unity ignores the switch (the window stays fullscreen, which looked
    /// like "nothing happens"), the window is turned into a normal framed
    /// window through Windows itself. Every change is confirmed with a
    /// notification, and the status line says what happened.
    /// </summary>
    [ModCategory("Desktop")]
    public class WindowUnlockerMod : Mod
    {
        private const int GWL_STYLE = -16;
        private const long WS_CAPTION = 0x00C00000L;
        private const long WS_SYSMENU = 0x00080000L;
        private const long WS_THICKFRAME = 0x00040000L;
        private const long WS_MINIMIZEBOX = 0x00020000L;
        private const long WS_MAXIMIZEBOX = 0x00010000L;
        private const long WS_POPUP = 0x80000000L;
        private const long FrameBits = WS_CAPTION | WS_SYSMENU | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;

        private const int SW_MAXIMIZE = 3;
        private const int SW_MINIMIZE = 6;
        private const int SW_RESTORE = 9;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int max);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int cmd);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        private static readonly string[] ModeNames =
        {
            "Windowed", "Maximized window", "Borderless fullscreen", "Exclusive fullscreen",
        };

        private static readonly string[] SizeNames =
        {
            "1280 x 720", "1600 x 900", "1920 x 1080", "2560 x 1440", "Half screen", "Keep current",
        };

        private int _mode;
        private int _size = 1;
        private bool _resizable = true;
        private bool _onTop;

        private bool _active;
        private FullScreenMode _savedMode;
        private int _savedWidth;
        private int _savedHeight;

        private IntPtr _hwnd;
        private int _fixFrames;
        private bool _maximizeAfterFix;
        private float _nextCheck;
        private bool _wantWindowed;
        private int _wantW, _wantH;
        private string _status = "off";

        public WindowUnlockerMod()
        {
            Name = "Window Unlocker";
            isToggle = true;

            AddSetting(ModSetting.Dropdown(
                "mode", "Window mode",
                "Windowed, a maximized window with a title bar, borderless fullscreen or real fullscreen",
                ModeNames,
                () => _mode,
                value =>
                {
                    _mode = Mathf.Clamp(value, 0, ModeNames.Length - 1);
                    if (_active) Apply();
                }));

            AddSetting(ModSetting.Dropdown(
                "size", "Window size",
                "Size of the window in Windowed mode",
                SizeNames,
                () => _size,
                value =>
                {
                    _size = Mathf.Clamp(value, 0, SizeNames.Length - 1);
                    if (_active && _mode == 0) Apply();
                }));

            AddSetting(ModSetting.Toggle(
                "resizable", "Resizable",
                "Drag the window edges to resize it, with working maximize and minimize buttons",
                () => _resizable,
                value =>
                {
                    _resizable = value;
                    if (_active) FixStyle();
                }));

            AddSetting(ModSetting.Toggle(
                "ontop", "Always on top",
                "Keep the game window above other windows",
                () => _onTop,
                value =>
                {
                    _onTop = value;
                    if (_active) ApplyTopMost();
                }));

            AddSetting(ModSetting.Button(
                "maximize", "Maximize", "Fill the screen but keep the title bar", "Maximize",
                () => RunOnWindow(h => ShowWindow(h, SW_MAXIMIZE))));

            AddSetting(ModSetting.Button(
                "restore", "Restore", "Go back to the normal window size", "Restore",
                () => RunOnWindow(h => ShowWindow(h, SW_RESTORE))));

            AddSetting(ModSetting.Button(
                "minimize", "Minimize", "Send the game to the taskbar", "Minimize",
                () => RunOnWindow(h => ShowWindow(h, SW_MINIMIZE))));

            AddSetting(ModSetting.Button(
                "center", "Center window", "Move the window to the middle of the screen", "Center",
                CenterWindow));

            AddSetting(ModSetting.Button(
                "apply", "Apply again", "Re-apply the window mode and size now", "Apply",
                () => { if (_active) Apply(); else ModKit.Notify("Window Unlocker", "Turn Window Unlocker on first"); }));

            AddSetting(ModSetting.Info(
                "now", "Current",
                "What the game window is doing right now",
                () => Screen.fullScreenMode + "  " + Screen.width + " x " + Screen.height + "  ·  " + _status));
        }

        private static bool OnWindows
        {
            get
            {
                return Application.platform == RuntimePlatform.WindowsPlayer
                    || Application.platform == RuntimePlatform.WindowsEditor;
            }
        }

        public override void OnEnable()
        {
            if (!OnWindows)
            {
                ModKit.Notify("Window Unlocker", "Only works on Windows PC");
                return;
            }

            _savedMode = Screen.fullScreenMode;
            _savedWidth = Screen.width;
            _savedHeight = Screen.height;
            _active = true;
            Apply();
        }

        public override void OnDisable()
        {
            if (!_active) return;
            _active = false;
            _fixFrames = 0;
            _wantWindowed = false;
            _status = "off";

            try
            {
                if (_onTop) RunOnWindow(h => SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE));
                Screen.SetResolution(_savedWidth, _savedHeight, _savedMode);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense Window Unlocker restore failed: " + exception.Message);
            }
        }

        public override void Update()
        {
            if (!_active) return;

            if (_fixFrames > 0)
            {
                _fixFrames--;
                if (_fixFrames == 0)
                {
                    FixStyle();
                    ApplyTopMost();
                    if (_wantWindowed && !IsWindowedNow()) ForceWindowed();
                    if (_maximizeAfterFix) RunOnWindow(h => ShowWindow(h, SW_MAXIMIZE));
                    _maximizeAfterFix = false;
                    Report();
                }
                return;
            }

            // Unity puts its own style back after alt-tab or a resolution change.
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (_wantWindowed && _resizable && !HasFrame())
                FixStyle();
        }

        private void Apply()
        {
            try
            {
                int screenW = Screen.currentResolution.width;
                int screenH = Screen.currentResolution.height;
                _wantWindowed = _mode <= 1;

                switch (_mode)
                {
                    case 2:
                        Screen.SetResolution(screenW, screenH, FullScreenMode.FullScreenWindow);
                        break;
                    case 3:
                        Screen.SetResolution(screenW, screenH, FullScreenMode.ExclusiveFullScreen);
                        break;
                    case 1:
                        _wantW = Mathf.RoundToInt(screenW * 0.75f);
                        _wantH = Mathf.RoundToInt(screenH * 0.75f);
                        Screen.SetResolution(_wantW, _wantH, FullScreenMode.Windowed);
                        _maximizeAfterFix = true;
                        break;
                    default:
                        int w, h;
                        WindowSize(screenW, screenH, out w, out h);
                        _wantW = w;
                        _wantH = h;
                        Screen.SetResolution(w, h, FullScreenMode.Windowed);
                        break;
                }

                // Give Unity a few frames to rebuild the window before touching its style.
                _fixFrames = 6;
                _status = "switching to " + ModeNames[_mode];
            }
            catch (Exception exception)
            {
                _status = "failed: " + exception.Message;
                Plugin.Log?.LogWarning("Nonsense Window Unlocker failed: " + exception.Message);
                ModKit.Notify("Window Unlocker", "Couldn't change the window: " + exception.Message);
            }
        }

        /// <summary>True when the game window has a normal frame (Unity's mode or our forced style).</summary>
        private bool IsWindowedNow()
        {
            if (Screen.fullScreenMode == FullScreenMode.Windowed) return true;
            IntPtr hwnd = Window();
            if (hwnd == IntPtr.Zero) return false;
            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            return (style & WS_CAPTION) == WS_CAPTION && (style & WS_POPUP) == 0;
        }

        /// <summary>
        /// Unity didn't leave fullscreen: give the window a normal frame and the
        /// wanted size, centred, through Windows directly.
        /// </summary>
        private void ForceWindowed()
        {
            IntPtr hwnd = Window();
            if (hwnd == IntPtr.Zero)
            {
                _status = "couldn't find the game window";
                return;
            }
            try { Screen.fullScreenMode = FullScreenMode.Windowed; } catch { }
            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            long next = (style & ~WS_POPUP) | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
            if (_resizable) next |= WS_THICKFRAME | WS_MAXIMIZEBOX;
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(next));
            int screenW = GetSystemMetrics(0);
            int screenH = GetSystemMetrics(1);
            int w = Mathf.Clamp(_wantW > 0 ? _wantW : 1600, 640, Mathf.Max(640, screenW));
            int h = Mathf.Clamp(_wantH > 0 ? _wantH : 900, 360, Mathf.Max(360, screenH));
            SetWindowPos(hwnd, IntPtr.Zero, Mathf.Max(0, (screenW - w) / 2), Mathf.Max(0, (screenH - h) / 2), w, h,
                SWP_NOZORDER | SWP_FRAMECHANGED);
            Plugin.Log?.LogInfo("Nonsense Window Unlocker: Unity stayed fullscreen, forced a normal window " + w + " x " + h + ".");
        }

        private void Report()
        {
            bool ok = !_wantWindowed || IsWindowedNow();
            _status = ok ? ModeNames[_mode] : "the game refused to leave fullscreen";
            string text = ok ? ModeNames[_mode] + "  " + Screen.width + " x " + Screen.height
                             : "The game stayed fullscreen. Try Apply again, or press Alt+Enter.";
            ModKit.Notify("Window Unlocker", text);
            Plugin.Log?.LogInfo("Nonsense Window Unlocker: " + _status + " (" + Screen.fullScreenMode + " " + Screen.width + "x" + Screen.height + ").");
        }

        private void WindowSize(int screenW, int screenH, out int w, out int h)
        {
            switch (_size)
            {
                case 0: w = 1280; h = 720; break;
                case 2: w = 1920; h = 1080; break;
                case 3: w = 2560; h = 1440; break;
                case 4: w = screenW / 2; h = screenH / 2; break;
                case 5:
                    w = Screen.width;
                    h = Screen.height;
                    if (Screen.fullScreenMode != FullScreenMode.Windowed)
                    {
                        w = Mathf.RoundToInt(screenW * 0.75f);
                        h = Mathf.RoundToInt(screenH * 0.75f);
                    }
                    break;
                default: w = 1600; h = 900; break;
            }

            // Leave room for the title bar and taskbar.
            w = Mathf.Clamp(w, 640, Mathf.Max(640, screenW - 40));
            h = Mathf.Clamp(h, 360, Mathf.Max(360, screenH - 80));
        }

        private bool HasFrame()
        {
            IntPtr hwnd = Window();
            if (hwnd == IntPtr.Zero) return true;
            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            return (style & WS_THICKFRAME) != 0;
        }

        private void FixStyle()
        {
            if (!_wantWindowed && Screen.fullScreenMode != FullScreenMode.Windowed) return;
            IntPtr hwnd = Window();
            if (hwnd == IntPtr.Zero) return;

            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            long next = _resizable
                ? (style | FrameBits) & ~WS_POPUP
                : style & ~(WS_THICKFRAME | WS_MAXIMIZEBOX);
            if (next == style) return;

            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(next));
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        private void ApplyTopMost()
        {
            RunOnWindow(h => SetWindowPos(h, _onTop ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE));
        }

        private void CenterWindow()
        {
            if (Screen.fullScreenMode != FullScreenMode.Windowed) return;
            RunOnWindow(h =>
            {
                if (IsZoomed(h)) ShowWindow(h, SW_RESTORE);
                int screenW = GetSystemMetrics(0);
                int screenH = GetSystemMetrics(1);
                int w = Screen.width;
                int ht = Screen.height;
                SetWindowPos(h, IntPtr.Zero, Mathf.Max(0, (screenW - w) / 2), Mathf.Max(0, (screenH - ht) / 2),
                    0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            });
        }

        private void RunOnWindow(Action<IntPtr> action)
        {
            if (!OnWindows) return;
            try
            {
                IntPtr hwnd = Window();
                if (hwnd != IntPtr.Zero) action(hwnd);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense Window Unlocker: " + exception.Message);
            }
        }

        /// <summary>The game's own top-level Unity window (not a console or popup).</summary>
        private IntPtr Window()
        {
            if (_hwnd != IntPtr.Zero && IsWindow(_hwnd)) return _hwnd;

            _hwnd = IntPtr.Zero;
            uint pid = (uint)Process.GetCurrentProcess().Id;
            IntPtr found = IntPtr.Zero;
            var name = new System.Text.StringBuilder(64);

            EnumWindows((hWnd, _) =>
            {
                uint owner;
                GetWindowThreadProcessId(hWnd, out owner);
                if (owner != pid || !IsWindowVisible(hWnd)) return true;
                name.Length = 0;
                GetClassName(hWnd, name, name.Capacity);
                if (name.ToString() != "UnityWndClass") return true;
                found = hWnd;
                return false;
            }, IntPtr.Zero);

            if (found == IntPtr.Zero)
            {
                try { found = Process.GetCurrentProcess().MainWindowHandle; } catch { }
            }
            _hwnd = found;
            return _hwnd;
        }
    }
}
