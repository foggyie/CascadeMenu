using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.PhotonBots
{
    /// <summary>
    /// Opens the QR_Code window: a screen UI (on your monitor, not in the world)
    /// with a Steam sign-in QR code. Scan it with the Steam mobile app and the
    /// account is added to BepInEx\config\accounts.txt as a bot account.
    /// No password is typed or stored.
    /// </summary>
    [ModCategory("PhotonBots")]
    public sealed class SignInWithQrMod : Mod
    {
        public SignInWithQrMod()
        {
            Name = "Sign in with QR";
            isToggle = false;

            AddSetting(ModSetting.Info("pb_qr_state", "QR sign-in", "Scan with the Steam app: Steam Guard > Scan a QR code",
                () => QrCodeWindow.StateText, () => QrCodeWindow.Failed));
            AddSetting(ModSetting.Info("pb_qr_accounts", "Bot accounts", "Accounts in BepInEx\\config\\accounts.txt",
                () => BotHost.AccountLines().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        public override void Execute()
        {
            QrCodeWindow.Open();
        }
    }

    /// <summary>The "QR_Code" screen UI and the engine's --qr-login process behind it.</summary>
    internal sealed class QrCodeWindow : MonoBehaviour
    {
        private static QrCodeWindow _instance;
        private static Process _proc;
        private static readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();

        private static Texture2D _qr;
        private static string _status = "Press Sign in with QR to start.";
        private static bool _failed;
        private static bool _done;
        private static bool _visible;
        private static float _closeAt;
        private static string _url = string.Empty;

        private Rect _rect;
        private GUIStyle _title, _text, _small, _button, _panel;
        private Texture2D _bg, _accent, _buttonBg, _buttonHover;

        internal static string StateText
        {
            get
            {
                if (Busy) return "Waiting for a scan (QR_Code window on your screen)";
                return _status;
            }
        }

        internal static bool Failed
        {
            get { return _failed; }
        }

        private static bool Busy
        {
            get
            {
                try { return _proc != null && !_proc.HasExited; }
                catch { return false; }
            }
        }

        /// <summary>Shows the window and asks Steam for a fresh code.</summary>
        internal static void Open()
        {
            if (_instance == null)
            {
                var go = new GameObject("QR_Code");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _instance = go.AddComponent<QrCodeWindow>();
            }
            _visible = true;
            _closeAt = 0f;
            StartLogin();
        }

        private static void StartLogin()
        {
            Cancel();
            _failed = false;
            _done = false;
            _url = string.Empty;
            string root = BotHost.Root;
            if (root == null)
            {
                Fail("PhotonBots folder not found: set it on the Run Bots settings page.");
                return;
            }
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = BotHost.ExePath(root),
                    Arguments = "--qr-login --accounts \"" + BotHost.AccountsFile + "\"",
                    WorkingDirectory = root,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                var p = new Process { StartInfo = psi };
                p.OutputDataReceived += (s, e) => { if (e.Data != null) Lines.Enqueue(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) Lines.Enqueue(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                _proc = p;
                _status = "Asking Steam for a code...";
                BotHost.AddLog("QR sign-in started");
            }
            catch (Exception e)
            {
                Fail("Could not start the engine: " + e.Message);
            }
        }

        private static void Cancel()
        {
            Process p = _proc;
            _proc = null;
            if (p == null) return;
            try
            {
                if (!p.HasExited)
                {
                    try
                    {
                        p.StandardInput.WriteLine("{\"cmd\":\"quit\"}");
                        p.StandardInput.Flush();
                    }
                    catch { }
                    Process victim = p;
                    new System.Threading.Thread(() =>
                    {
                        try { if (!victim.WaitForExit(3000)) victim.Kill(); }
                        catch { }
                    }) { IsBackground = true }.Start();
                }
            }
            catch { }
        }

        private static void Fail(string why)
        {
            _failed = true;
            _status = why;
            BotHost.AddLog("QR sign-in: " + why);
        }

        private void Update()
        {
            string line;
            int n = 0;
            while (n++ < 50 && Lines.TryDequeue(out line)) Handle(line);
            if (_closeAt > 0f && Time.unscaledTime >= _closeAt)
            {
                _closeAt = 0f;
                _visible = false;
            }
        }

        private void OnDestroy()
        {
            Cancel();
        }

        private static void Handle(string line)
        {
            if (line.StartsWith("[QR] ", StringComparison.Ordinal))
            {
                string json = line.Substring(5);
                _url = Js.All(json, "url").Count > 0 ? Js.All(json, "url")[0] : string.Empty;
                List<string> rows = Rows(json);
                if (rows.Count > 0)
                {
                    _qr = Build(rows);
                    _status = "Scan with the Steam app: Steam Guard > Scan a QR code";
                }
                else
                {
                    Fail("Steam sent a code that could not be drawn.");
                }
            }
            else if (line.StartsWith("[QR-DONE] ", StringComparison.Ordinal))
            {
                string user = Js.All(line.Substring(10), "user").Count > 0 ? Js.All(line.Substring(10), "user")[0] : "account";
                _done = true;
                _failed = false;
                _status = user + " added. It is ready to use as a bot.";
                BotHost.Toast("PhotonBots", user + " signed in and added to accounts.txt");
                _closeAt = Time.unscaledTime + 4f;
            }
            else if (line.StartsWith("[QR-FAIL] ", StringComparison.Ordinal))
            {
                List<string> err = Js.All(line.Substring(10), "error");
                if (!_done) Fail(err.Count > 0 ? err[0] : "sign-in failed");
            }
            else
            {
                // "hh:mm:ss.mmm [qr] scanned: approve ..." progress lines
                int tag = line.IndexOf("[qr] ", StringComparison.Ordinal);
                if (tag >= 0 && !_failed && !_done) _status = line.Substring(tag + 5);
            }
        }

        /// <summary>The "rows":["0101..", ...] array of the engine's [QR] line.</summary>
        private static List<string> Rows(string json)
        {
            var rows = new List<string>();
            int i = json.IndexOf("\"rows\":[", StringComparison.Ordinal);
            if (i < 0) return rows;
            i += 8;
            while (i < json.Length && json[i] != ']')
            {
                if (json[i] == '"')
                {
                    int end = json.IndexOf('"', i + 1);
                    if (end < 0) break;
                    rows.Add(json.Substring(i + 1, end - i - 1));
                    i = end + 1;
                }
                else
                {
                    i++;
                }
            }
            return rows;
        }

        /// <summary>Black-on-white texture with a 4-module quiet zone; drawn with point filtering.</summary>
        private static Texture2D Build(List<string> rows)
        {
            const int quiet = 4;
            int size = rows.Count + quiet * 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "QR_Code",
            };
            var pixels = new Color32[size * size];
            var white = new Color32(255, 255, 255, 255);
            var black = new Color32(0, 0, 0, 255);
            for (int k = 0; k < pixels.Length; k++) pixels[k] = white;
            for (int y = 0; y < rows.Count; y++)
            {
                string row = rows[y];
                for (int x = 0; x < row.Length; x++)
                {
                    if (row[x] != '1') continue;
                    // texture rows go bottom-up
                    int ty = size - 1 - (y + quiet);
                    pixels[ty * size + x + quiet] = black;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
            if (_qr != null) Destroy(_qr);
            return tex;
        }

        // ───────────────────────── screen UI ─────────────────────────

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private void Styles()
        {
            if (_title != null) return;
            _bg = Solid(new Color(0.07f, 0.08f, 0.11f, 0.97f));
            _accent = Solid(new Color(0.27f, 0.56f, 1f, 1f));
            _buttonBg = Solid(new Color(0.18f, 0.2f, 0.26f, 1f));
            _buttonHover = Solid(new Color(0.25f, 0.29f, 0.38f, 1f));
            _panel = new GUIStyle { normal = { background = _bg }, padding = new RectOffset(18, 18, 14, 16) };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            _text = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, normal = { textColor = new Color(0.86f, 0.88f, 0.92f) } };
            _small = new GUIStyle(_text) { fontSize = 12, normal = { textColor = new Color(0.6f, 0.64f, 0.7f) } };
            _button = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fixedHeight = 32,
                normal = { background = _buttonBg, textColor = Color.white },
                hover = { background = _buttonHover, textColor = Color.white },
                active = { background = _accent, textColor = Color.white },
            };
        }

        private void OnGUI()
        {
            if (!_visible) return;
            Styles();
            const float w = 360f, h = 520f;
            if (_rect.width < 1f) _rect = new Rect(Screen.width - w - 30f, 60f, w, h);
            _rect = GUI.Window(0x51C0DE, _rect, DrawWindow, GUIContent.none, _panel);
        }

        private void DrawWindow(int id)
        {
            // accent bar
            GUI.DrawTexture(new Rect(0, 0, _rect.width, 4), _accent);
            GUILayout.Label("QR_Code", _title);
            GUILayout.Label("Add a bot account with Steam", _small);
            GUILayout.Space(10);

            float side = _rect.width - 36f;
            Rect box = GUILayoutUtility.GetRect(side, side);
            if (_qr != null && !_done && !_failed)
            {
                GUI.DrawTexture(box, _qr, ScaleMode.ScaleToFit, false);
            }
            else
            {
                GUI.DrawTexture(box, _buttonBg);
                string mid = _done ? "Done" : _failed ? "No code" : "Loading...";
                var center = new GUIStyle(_title) { alignment = TextAnchor.MiddleCenter, normal = { textColor = _done ? new Color(0.4f, 0.9f, 0.5f) : Color.white } };
                GUI.Label(box, mid, center);
            }

            GUILayout.Space(10);
            var status = new GUIStyle(_text);
            if (_failed) status.normal.textColor = new Color(1f, 0.45f, 0.45f);
            if (_done) status.normal.textColor = new Color(0.45f, 0.9f, 0.55f);
            GUILayout.Label(_status, status);
            GUILayout.Label("Steam app: Steam Guard > Scan a QR code. The account is saved to BepInEx\\config\\accounts.txt.", _small);
            GUILayout.FlexibleSpace();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_failed || _done ? "New code" : "Refresh", _button)) StartLogin();
            if (GUILayout.Button("Close", _button))
            {
                Cancel();
                _visible = false;
                if (!_done && !_failed) _status = "Closed.";
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow(new Rect(0, 0, 10000, 40));
        }
    }
}
