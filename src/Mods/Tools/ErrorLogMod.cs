using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Mods.Tools
{
    /// <summary>
    /// Error Log: Nonsense's (and other mods' and the game's) warnings and
    /// errors, readable in every menu style. Repeats fold into one line with a
    /// count. Copy them for a bug report, clear them, or open the full log
    /// file. Turned on, a small log window sits in your view (move and resize
    /// it with the HUD Editor) and new errors can pop up as notifications.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Tools")]
    public sealed class ErrorLogMod : Mod
    {
        private const int Rows = 8;
        private static readonly string[] ShowNames = { "Errors and warnings", "Errors only" };
        private static readonly string[] FromNames = { "Everything", "Nonsense only", "Other mods and the game" };

        private int _show;
        private int _from;
        private bool _popup = true;
        private float _windowLines = 10f;

        private readonly List<DebugProblem> _view = new List<DebugProblem>();
        private int _viewVersion = -1, _viewStamp = -1, _stamp;
        private float _viewAt;

        // On-screen window
        private Canvas _canvas;
        private RectTransform _canvasRect;
        private TextMeshProUGUI _text;
        private Camera _camera;
        private int _shownVersion = -1, _shownStamp = -1;
        private float _nextText;

        // Pop-ups
        private int _seenErrors = -1;
        private float _nextPopup;

        public ErrorLogMod()
        {
            Name = "Error Log";
            isToggle = true;

            AddSetting(ModSetting.Info("summary", "Since the game started",
                "How many errors and warnings were logged (by Nonsense, other mods and the game)",
                Summary, () => Listener != null && Listener.ErrorCount > 0));
            AddSetting(ModSetting.Dropdown("show", "Show",
                "Which lines to list", ShowNames,
                () => _show, v => { _show = Mathf.Clamp(v, 0, 1); _stamp++; }));
            AddSetting(ModSetting.Dropdown("from", "From",
                "Everything, only Nonsense's own lines, or only other mods and the game", FromNames,
                () => _from, v => { _from = Mathf.Clamp(v, 0, 2); _stamp++; }));
            for (int i = 0; i < Rows; i++)
            {
                int index = i;
                AddSetting(ModSetting.Info("row" + i, i == 0 ? "Newest" : "#" + (i + 1),
                    "A logged warning or error (newest first). ×N means it happened N times in a row",
                    () => RowText(index), () => RowIsError(index)));
            }
            AddSetting(ModSetting.Button("copy", "Copy for a bug report",
                "Copy every listed warning and error, with stack traces, to the clipboard", "Copy", Copy));
            AddSetting(ModSetting.Button("clear", "Clear",
                "Empty this list (the log file keeps everything)", "Clear",
                () => { if (Listener != null) Listener.ClearProblems(); _seenErrors = 0; ModKit.Notify("Error Log", "Cleared."); }));
            AddSetting(ModSetting.Button("file", "Open the full log",
                "Opens BepInEx's LogOutput.log, which has every line since the game started", "Open", OpenLogFile));
            AddSetting(ModSetting.Toggle("popup", "Pop up new errors",
                "While Error Log is on, show a notification when a new error is logged", () => _popup, v => _popup = v));
            AddSetting(ModSetting.Slider("lines", "Window lines",
                "How many lines the on-screen log window shows (move or resize it with the HUD Editor)", 4f, 20f,
                () => _windowLines, v => { _windowLines = Mathf.Round(v); _shownStamp = -1; }, v => Mathf.RoundToInt(v).ToString()));
        }

        private static DebugLogListener Listener { get { return DebugLogListener.Instance; } }

        private static string Summary()
        {
            DebugLogListener l = Listener;
            if (l == null) return "Log capture isn't running";
            if (l.ErrorCount == 0 && l.WarningCount == 0) return "No errors or warnings";
            return l.ErrorCount + " error" + (l.ErrorCount == 1 ? "" : "s") + " · " + l.WarningCount + " warning" + (l.WarningCount == 1 ? "" : "s");
        }

        // -----------------------------------------------------------------
        // The filtered list (newest first), rebuilt only when something changed
        // -----------------------------------------------------------------
        private List<DebugProblem> View()
        {
            DebugLogListener l = Listener;
            int version = l != null ? l.ProblemVersion : 0;
            if (version == _viewVersion && _stamp == _viewStamp && Time.unscaledTime < _viewAt + 1f) return _view;
            _viewVersion = version;
            _viewStamp = _stamp;
            _viewAt = Time.unscaledTime;
            _view.Clear();
            if (l == null) return _view;
            List<DebugProblem> all = l.Problems();
            for (int i = all.Count - 1; i >= 0; i--)
            {
                DebugProblem p = all[i];
                if (_show == 1 && !p.IsError) continue;
                if (_from == 1 && !p.FromNonsense) continue;
                if (_from == 2 && p.FromNonsense) continue;
                _view.Add(p);
            }
            return _view;
        }

        private string RowText(int index)
        {
            List<DebugProblem> v = View();
            if (index >= v.Count) return index == 0 ? "Nothing logged" : "";
            DebugProblem p = v[index];
            string msg = p.Message ?? "";
            if (msg.Length > 150) msg = msg.Substring(0, 147) + "...";
            return p.Last + "  " + (p.IsError ? "ERROR" : "Warning") + "  " + Short(p.Source) + ": " + msg + (p.Count > 1 ? "  ×" + p.Count : "");
        }

        private bool RowIsError(int index)
        {
            List<DebugProblem> v = View();
            return index < v.Count && v[index].IsError;
        }

        private static string Short(string source)
        {
            if (string.IsNullOrEmpty(source)) return "?";
            if (source.IndexOf("Nonsense", StringComparison.OrdinalIgnoreCase) >= 0) return "Nonsense";
            return source.Length > 24 ? source.Substring(0, 24) : source;
        }

        private void Copy()
        {
            List<DebugProblem> v = View();
            var sb = new StringBuilder();
            sb.AppendLine(PluginInfo.NAME + " " + PluginInfo.VERSION + " · Unity " + Application.unityVersion + " · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine(Summary());
            sb.AppendLine();
            for (int i = v.Count - 1; i >= 0; i--)
            {
                DebugProblem p = v[i];
                sb.Append('[').Append(p.First);
                if (p.Count > 1) sb.Append(" - ").Append(p.Last).Append(", ×").Append(p.Count);
                sb.Append("] [").Append(p.Level).Append("] [").Append(p.Source).Append("] ").AppendLine(p.Full);
            }
            GUIUtility.systemCopyBuffer = sb.ToString();
            ModKit.Notify("Error Log", v.Count == 0 ? "Nothing to copy." : v.Count + " line" + (v.Count == 1 ? "" : "s") + " copied.");
        }

        private static void OpenLogFile()
        {
            try
            {
                string path = Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log");
                if (!File.Exists(path)) { ModKit.Notify("Error Log", "No LogOutput.log found."); return; }
                Application.OpenURL("file:///" + path.Replace('\\', '/'));
                ModKit.Notify("Error Log", "Opened LogOutput.log.");
            }
            catch (Exception e)
            {
                ModKit.Notify("Error Log", "Couldn't open the log: " + e.Message);
            }
        }

        // -----------------------------------------------------------------
        // On: a log window in your view, and pop-ups
        // -----------------------------------------------------------------
        public override void OnEnable()
        {
            _seenErrors = Listener != null ? Listener.ErrorCount : 0;
            _shownStamp = -1;
        }

        public override void OnDisable()
        {
            if (_canvas != null) UnityEngine.Object.Destroy(_canvas.gameObject);
            _canvas = null;
            _text = null;
        }

        public override void LateUpdate()
        {
            Popups();

            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
            if (_canvas == null || cam != _camera)
            {
                if (_canvas != null) UnityEngine.Object.Destroy(_canvas.gameObject);
                _camera = cam;
                Build();
                _shownStamp = -1;
            }
            if (_text == null) return;

            DebugLogListener l = Listener;
            int version = l != null ? l.ProblemVersion : 0;
            if ((version == _shownVersion && _stamp == _shownStamp) || Time.unscaledTime < _nextText) return;
            _shownVersion = version;
            _shownStamp = _stamp;
            _nextText = Time.unscaledTime + 0.25f;
            _text.text = WindowText();
        }

        private void Popups()
        {
            DebugLogListener l = Listener;
            if (l == null) return;
            int errors = l.ErrorCount;
            if (_seenErrors < 0 || errors < _seenErrors) _seenErrors = errors;
            if (errors == _seenErrors || !_popup || Time.unscaledTime < _nextPopup) return;
            int fresh = errors - _seenErrors;
            _seenErrors = errors;
            _nextPopup = Time.unscaledTime + 5f;   // a burst of errors is one pop-up
            List<DebugProblem> all = l.Problems();
            string newest = "";
            for (int i = all.Count - 1; i >= 0; i--)
                if (all[i].IsError) { newest = Short(all[i].Source) + ": " + all[i].Message; break; }
            if (newest.Length > 110) newest = newest.Substring(0, 107) + "...";
            ModKit.Notify(fresh > 1 ? fresh + " new errors" : "New error", newest);
        }

        private void Build()
        {
            const float w = 720f, h = 330f;
            _canvas = OverlayCanvas.Create("NonsenseErrorLog", _camera, Plugin.Root != null ? Plugin.Root.transform : null, 205,
                new Vector2(w, h), 0.0005f, new Vector3(0.02f, -0.14f, 0.6f), out _canvasRect, out _);

            RectTransform bg = NonsenseUI.Rect("Background", _canvasRect);
            NonsenseUI.Stretch(bg);
            Image bgImage = NonsenseUI.Panel(bg, new Color(0.035f, 0.04f, 0.05f, 0.86f), 10);
            bgImage.raycastTarget = false;
            NonsenseMenu.Mods.Visual.Shaders.GlassTarget.Mark(bgImage, true);
            RectTransform edge = NonsenseUI.Rect("Edge", _canvasRect);
            NonsenseUI.Stretch(edge);
            NonsenseUI.Outline(edge, new Color(1f, 0.33f, 0.3f, 0.45f), 10).raycastTarget = false;

            RectTransform textRect = NonsenseUI.Rect("Text", _canvasRect);
            NonsenseUI.Stretch(textRect, 14f, 14f, 10f, 10f);
            _text = NonsenseUI.Text(textRect, "", 18f, Color.white, TextAlignmentOptions.TopLeft, false);
            _text.raycastTarget = false;
            _text.richText = true;
            _text.textWrappingMode = TextWrappingModes.NoWrap;
            _text.overflowMode = TextOverflowModes.Ellipsis;
        }

        private string WindowText()
        {
            List<DebugProblem> v = View();
            var sb = new StringBuilder(1024);
            sb.Append("<b>Error Log</b>  <color=#9AA0A6>").Append(Summary()).Append("</color>\n");
            int lines = Mathf.Clamp(Mathf.RoundToInt(_windowLines), 4, 20);
            if (v.Count == 0) sb.Append("<color=#7FD67F>Nothing logged</color>");
            for (int i = 0; i < v.Count && i < lines; i++)
            {
                DebugProblem p = v[i];
                string msg = p.Message ?? "";
                if (msg.Length > 120) msg = msg.Substring(0, 117) + "...";
                sb.Append("<color=#6E737A>").Append(p.Last).Append("</color> ");
                sb.Append(p.IsError ? "<color=#FF5A52>" : "<color=#FFD43B>");
                sb.Append(DebugConsole.Safe(Short(p.Source) + ": " + msg)).Append("</color>");
                if (p.Count > 1) sb.Append(" <color=#9AA0A6>×").Append(p.Count).Append("</color>");
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
