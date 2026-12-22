using System;
using System.Collections.Generic;
using System.Globalization;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Fun;
using NonsenseMenu.UI;
using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// Wrist Menu: a small screen on your left wrist that opens when you look
    /// at it, like a smartwatch. Pages: Home (time, date, room), Mods (your
    /// starred or switched-on mods, tap to switch), Players (the room's
    /// scoreboard with colours and special badges) and Music (what your PC is
    /// playing, with play / skip). Tap it with your other hand. On a PC it
    /// sits in the bottom-left corner and works with the mouse.
    ///
    /// Idea from SpUtilities by Spanky (MIT), itself based on 64will64's wrist
    /// menu; this one is Nonsense's own design.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class WristMenuMod : Mod
    {
        private static readonly string[] PageNames = { "Home", "Mods", "Players", "Music" };
        private static readonly string[] Hands = { "Left wrist", "Right wrist" };

        private int _hand;
        private bool _always;
        private bool _pc = true;
        private bool _clock24;
        private float _size = 1f;
        private Color _accent = new Color(0.45f, 0.62f, 1f);

        private WristView _view;

        public WristMenuMod()
        {
            Name = "Wrist Menu";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("hand", "Wrist", "Which wrist it sits on (you tap it with the other hand)",
                Hands, () => _hand, v => _hand = v));
            AddSetting(ModSetting.Toggle("always", "Always open", "Stays open instead of opening only when you look at your wrist",
                () => _always, v => _always = v));
            AddSetting(ModSetting.Slider("size", "Size", "How big it is in VR",
                0.6f, 1.8f, () => _size, v => _size = v, v => v.ToString("0.0") + "x"));
            AddSetting(ModSetting.Toggle("pc", "Show on PC screen", "Without a headset it sits in the bottom-left corner (click it with the mouse)",
                () => _pc, v => _pc = v));
            AddSetting(ModSetting.Toggle("clock24", "24-hour clock", "13:05 instead of 1:05 PM",
                () => _clock24, v => _clock24 = v));
            AddSetting(ModSetting.Color("accent", "Accent colour", "Colour of the tabs and highlights",
                () => _accent, v => _accent = v));
            AddSetting(ModSetting.Info("credit", "Credit", "Idea from SpUtilities by Spanky (MIT)", () => "SpUtilities by Spanky"));
        }

        internal int Hand { get { return _hand; } }
        internal bool Always { get { return _always; } }
        internal bool ShowOnPc { get { return _pc; } }
        internal bool Clock24 { get { return _clock24; } }
        internal float Size { get { return _size; } }
        internal Color Accent { get { return _accent; } }
        internal static string[] Pages { get { return PageNames; } }

        public override void OnEnable()
        {
            if (_view != null) return;
            var go = new GameObject("Nonsense_WristMenu");
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            _view = go.AddComponent<WristView>();
            _view.Init(this);
        }

        public override void OnDisable()
        {
            if (_view != null) UnityEngine.Object.Destroy(_view.gameObject);
            _view = null;
        }
    }

    internal sealed class WristView : MonoBehaviour
    {
        private const float W = 400f, H = 260f, WidthMeters = 0.17f;

        private WristMenuMod _mod;
        private Canvas _canvas;
        private RectTransform _canvasRect, _panel, _content, _cursor;
        private CanvasGroup _group;
        private bool _screen;

        private int _page;
        private int _sub;              // page inside Mods / Players
        private float _vis, _lookTimer, _awayTimer;
        private bool _open;
        private float _nextDraw;
        private bool _dirty = true;
        private float _pressCooldown;
        private bool _wasTouching;
        private float _fps;

        private struct Button
        {
            public Rect Area;
            public Action Click;
            public Image Img;
            public Color Base;
        }

        private readonly List<Button> _buttons = new List<Button>();
        private int _hover = -1;

        internal void Init(WristMenuMod mod)
        {
            _mod = mod;
            _canvasRect = gameObject.AddComponent<RectTransform>();
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.sortingOrder = 115;
            gameObject.AddComponent<CanvasScaler>();
            _canvasRect.sizeDelta = new Vector2(W, H);

            _panel = NonsenseUI.Rect("Panel", _canvasRect);
            _panel.sizeDelta = new Vector2(W, H);
            _group = _panel.gameObject.AddComponent<CanvasGroup>();
            RectTransform bg = NonsenseUI.Rect("Bg", _panel);
            NonsenseUI.Stretch(bg);
            NonsenseUI.Image(bg, NonsenseSprites.Rounded(26), new Color(0.05f, 0.06f, 0.09f, 0.93f));
            RectTransform edge = NonsenseUI.Rect("Edge", _panel);
            NonsenseUI.Stretch(edge);
            NonsenseUI.Image(edge, NonsenseSprites.Outline(26, 2), new Color(1f, 1f, 1f, 0.12f));
            _content = NonsenseUI.TopLeft("Content", _panel, 0f, 0f, W, H);

            _cursor = NonsenseUI.TopLeft("Cursor", _panel, 0f, 0f, 14f, 14f);
            NonsenseUI.Image(_cursor, NonsenseSprites.Circle(), Color.white, Image.Type.Simple).raycastTarget = false;
            _cursor.gameObject.SetActive(false);

            ApplyMode(!ModKit.IsVr);
        }

        private void ApplyMode(bool screen)
        {
            _screen = screen;
            var scaler = GetComponent<CanvasScaler>();
            if (screen)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                scaler.enabled = true;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = Mathf.Clamp(Screen.height / 1080f, 0.6f, 2f) * 0.85f;
                _canvasRect.localScale = Vector3.one;
                _panel.anchorMin = _panel.anchorMax = _panel.pivot = Vector2.zero;
                _panel.anchoredPosition = new Vector2(24f, 24f);
            }
            else
            {
                _canvas.renderMode = RenderMode.WorldSpace;
                _canvas.worldCamera = ModKit.ViewCamera;
                scaler.enabled = false;
                _canvasRect.sizeDelta = new Vector2(W, H);
                _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0.5f, 0.5f);
                _panel.anchoredPosition = Vector2.zero;
            }
            _dirty = true;
        }

        private void LateUpdate()
        {
            try
            {
                float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
                _fps = Mathf.Lerp(_fps <= 0f ? 1f / dt : _fps, 1f / dt, 0.08f);

                bool screen = !ModKit.IsVr;
                if (screen != _screen) ApplyMode(screen);

                bool want;
                if (screen)
                {
                    want = _mod.ShowOnPc;
                }
                else
                {
                    if (!Place()) { want = false; }
                    else want = _mod.Always || Looking();
                }
                _open = want;

                _vis = Mathf.MoveTowards(_vis, _open ? 1f : 0f, dt * (_open ? 7.5f : 9f));
                float e = _vis * _vis * (3f - 2f * _vis);
                _group.alpha = e;
                float s = Mathf.Lerp(0.85f, 1f, e);
                _panel.localScale = new Vector3(s, s, 1f);
                _panel.gameObject.SetActive(_vis > 0.001f);
                if (_vis <= 0.001f) { _wasTouching = false; return; }

                if (_dirty || Time.unscaledTime >= _nextDraw) Draw();
                if (_open) Interact();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning("Wrist Menu: " + ex.Message);
            }
        }

        // ---------------------------------------------------------------
        // VR: on the wrist, open when looked at
        // ---------------------------------------------------------------
        private bool Place()
        {
            VRRig rig = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
            Camera cam = ModKit.ViewCamera;
            if (rig == null || cam == null) return false;
            bool left = _mod.Hand == 0;
            GorillaIK ik = rig.GetComponent<GorillaIK>();
            Transform hand = ik != null ? (left ? ik.leftHand : ik.rightHand) : null;
            Transform fore = ik != null ? (left ? ik.leftLowerArm : ik.rightLowerArm) : null;
            if (hand == null) hand = left ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
            if (hand == null) return false;

            float scale = ModKit.Player != null ? Mathf.Max(0.05f, ModKit.Player.scale) : 1f;
            Vector3 wrist = fore != null ? Vector3.Lerp(fore.position, hand.position, 0.55f) : hand.position;
            Vector3 head = cam.transform.position;
            Vector3 toHead = head - wrist;
            Vector3 pos = wrist + (toHead.sqrMagnitude > 1e-6f ? toHead.normalized : Vector3.up) * (0.05f * scale);
            Vector3 look = pos - head;
            Quaternion rot = look.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(look.normalized, cam.transform.up) : _canvasRect.rotation;

            float k = 1f - Mathf.Exp(-30f * Time.unscaledDeltaTime);
            if ((_canvasRect.position - pos).sqrMagnitude > 1f) k = 1f;
            _canvasRect.SetPositionAndRotation(Vector3.Lerp(_canvasRect.position, pos, k), Quaternion.Slerp(_canvasRect.rotation, rot, k));
            float m = WidthMeters * _mod.Size * scale / W;
            _canvasRect.localScale = new Vector3(m, m, m);
            return true;
        }

        private bool Looking()
        {
            Camera cam = ModKit.ViewCamera;
            if (cam == null) return false;
            Vector3 to = _canvasRect.position - cam.transform.position;
            float scale = ModKit.Player != null ? Mathf.Max(0.05f, ModKit.Player.scale) : 1f;
            float angle = Vector3.Angle(cam.transform.forward, to);
            bool near = to.magnitude < 0.85f * scale;
            float dt = Time.unscaledDeltaTime;
            if (!_open)
            {
                _lookTimer = near && angle < 30f ? _lookTimer + dt : 0f;
                return _lookTimer > 0.15f;
            }
            _awayTimer = !near || angle > 45f ? _awayTimer + dt : 0f;
            return _awayTimer < 0.4f;
        }

        // ---------------------------------------------------------------
        // Touch (VR) and mouse (PC)
        // ---------------------------------------------------------------
        private void Interact()
        {
            _pressCooldown -= Time.unscaledDeltaTime;
            Vector2 p;
            bool press, show;
            if (_screen)
            {
                Mouse mouse = Mouse.current;
                if (mouse == null) return;
                Vector2 local;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_panel, mouse.position.ReadValue(), null, out local)) return;
                p = ToPanel(local);
                show = false;
                press = mouse.leftButton.wasPressedThisFrame;
            }
            else
            {
                Transform finger = _mod.Hand == 0 ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
                if (finger == null) return;
                Vector3 l = _panel.InverseTransformPoint(finger.position);
                float depth = Mathf.Abs(l.z) * Mathf.Abs(_panel.lossyScale.z);
                float scale = ModKit.Player != null ? Mathf.Max(0.05f, ModKit.Player.scale) : 1f;
                p = ToPanel(new Vector2(l.x, l.y));
                bool inside = p.x >= 0f && p.y >= 0f && p.x <= W && p.y <= H;
                show = inside && depth < 0.08f * scale;
                bool touching = inside && depth < 0.03f * scale;
                press = touching && !_wasTouching;
                _wasTouching = touching;
            }

            _cursor.gameObject.SetActive(show);
            if (show) _cursor.anchoredPosition = new Vector2(p.x - 7f, -(p.y - 7f));

            int over = -1;
            for (int i = 0; i < _buttons.Count; i++)
                if (_buttons[i].Area.Contains(p)) { over = i; break; }
            if (over != _hover)
            {
                if (_hover >= 0 && _hover < _buttons.Count && _buttons[_hover].Img != null) _buttons[_hover].Img.color = _buttons[_hover].Base;
                _hover = over;
                if (_hover >= 0 && _buttons[_hover].Img != null) _buttons[_hover].Img.color = Lighter(_buttons[_hover].Base, 0.18f);
            }

            if (press && over >= 0 && _pressCooldown <= 0f)
            {
                _pressCooldown = 0.25f;
                Action click = _buttons[over].Click;
                if (!_screen) Buzz();
                click?.Invoke();
                _dirty = true;
            }
        }

        private Vector2 ToPanel(Vector2 local)
        {
            Rect r = _panel.rect;
            return new Vector2(local.x - r.xMin, r.yMax - local.y);
        }

        private void Buzz()
        {
            try
            {
                bool left = _mod.Hand != 0;   // the tapping hand
                GorillaTagger.Instance.StartVibration(left, 0.25f, 0.04f);
            }
            catch { }
        }

        private static Color Lighter(Color c, float a)
        {
            return new Color(Mathf.Lerp(c.r, 1f, a), Mathf.Lerp(c.g, 1f, a), Mathf.Lerp(c.b, 1f, a), Mathf.Max(c.a, 0.2f));
        }

        // ---------------------------------------------------------------
        // Drawing
        // ---------------------------------------------------------------
        private Image Box(float x, float y, float w, float h, Color c, int radius)
        {
            RectTransform r = NonsenseUI.TopLeft("Box", _content, x, y, w, h);
            Image img = NonsenseUI.Image(r, NonsenseSprites.Rounded(radius), c);
            img.raycastTarget = false;
            return img;
        }

        private TextMeshProUGUI Text(float x, float y, float w, float h, string text, float size, Color c,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        {
            TextMeshProUGUI t = NonsenseUI.Label(_content, "Text", text ?? "", size, c, x, y, w, h, align, bold);
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.richText = true;
            return t;
        }

        private void Btn(float x, float y, float w, float h, string label, Action click, Color fill, Color text, float size = 15f)
        {
            Image img = Box(x, y, w, h, fill, Mathf.RoundToInt(Mathf.Min(h * 0.5f, 12f)));
            Text(x + 4f, y, w - 8f, h, label, size, text, TextAlignmentOptions.Center);
            _buttons.Add(new Button { Area = new Rect(x, y, w, h), Click = click, Img = img, Base = fill });
        }

        private void Draw()
        {
            _dirty = false;
            _nextDraw = Time.unscaledTime + 0.5f;
            NonsenseUI.DestroyChildren(_content);
            _buttons.Clear();
            _hover = -1;

            Color accent = _mod.Accent;
            Color text = new Color(0.94f, 0.95f, 0.98f);
            Color dim = new Color(0.62f, 0.65f, 0.72f);

            // Tabs.
            string[] pages = WristMenuMod.Pages;
            float tw = (W - 24f - (pages.Length - 1) * 6f) / pages.Length;
            for (int i = 0; i < pages.Length; i++)
            {
                int page = i;
                bool on = i == _page;
                Btn(12f + i * (tw + 6f), 12f, tw, 30f, pages[i], () => { _page = page; _sub = 0; },
                    on ? accent : new Color(1f, 1f, 1f, 0.06f), on ? Color.white : dim, 14f);
            }

            switch (_page)
            {
                case 0: DrawHome(text, dim, accent); break;
                case 1: DrawMods(text, dim, accent); break;
                case 2: DrawPlayers(text, dim, accent); break;
                default: DrawMusic(text, dim, accent); break;
            }
        }

        private void DrawHome(Color text, Color dim, Color accent)
        {
            DateTime now = DateTime.Now;
            string time = _mod.Clock24 ? now.ToString("HH:mm", CultureInfo.InvariantCulture) : now.ToString("h:mm", CultureInfo.InvariantCulture);
            string ampm = _mod.Clock24 ? "" : " <size=50%>" + now.ToString("tt", CultureInfo.InvariantCulture) + "</size>";
            Text(16f, 50f, W - 32f, 64f, "<b>" + time + "</b>" + ampm, 52f, text);
            Text(18f, 112f, W - 36f, 22f, now.ToString("dddd, MMMM ", CultureInfo.InvariantCulture) + Ordinal(now.Day), 16f, dim);

            string name = VRRig.LocalRig != null && !string.IsNullOrEmpty(VRRig.LocalRig.playerNameVisible) ? VRRig.LocalRig.playerNameVisible : "You";
            Text(18f, 146f, W - 36f, 24f, "<b>" + name + "</b>", 18f, text);

            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            string room = inRoom ? "Room <b>" + net.RoomName + "</b>  ·  " + net.RoomPlayerCount + " players" : "Not in a room";
            Text(18f, 174f, W - 36f, 22f, room, 15f, inRoom ? accent : dim);

            int ping = 0;
            try { if (PhotonNetwork.IsConnected) ping = PhotonNetwork.GetPing(); } catch { }
            Text(18f, 202f, W - 36f, 20f, Mathf.RoundToInt(_fps) + " FPS" + (ping > 0 ? "  ·  " + ping + " ms" : "") + "  ·  " + ModRegistry.EnabledCount + " mods on", 14f, dim);
            Text(18f, 228f, W - 36f, 20f, MenuBrand.Name, 12f, new Color(dim.r, dim.g, dim.b, 0.6f));
        }

        private static string Ordinal(int day)
        {
            int t = day % 100;
            string suffix = t >= 11 && t <= 13 ? "th" : (day % 10 == 1 ? "st" : day % 10 == 2 ? "nd" : day % 10 == 3 ? "rd" : "th");
            return day + suffix;
        }

        private void Pager(int count, int perPage, Color dim, Color accent)
        {
            int pages = Mathf.Max(1, (count + perPage - 1) / perPage);
            _sub = Mathf.Clamp(_sub, 0, pages - 1);
            if (pages <= 1) return;
            float y = H - 40f;
            Btn(12f, y, 70f, 28f, "‹", () => _sub = (_sub - 1 + pages) % pages, new Color(1f, 1f, 1f, 0.07f), Color.white, 20f);
            Text(90f, y, W - 180f, 28f, (_sub + 1) + " / " + pages, 14f, dim, TextAlignmentOptions.Center);
            Btn(W - 82f, y, 70f, 28f, "›", () => _sub = (_sub + 1) % pages, new Color(1f, 1f, 1f, 0.07f), Color.white, 20f);
        }

        private void DrawMods(Color text, Color dim, Color accent)
        {
            List<Mod> mods = Favorites.Mods();
            string title = "Starred mods";
            if (mods.Count == 0)
            {
                title = "Mods that are on";
                foreach (Mod m in ModRegistry.DiscoveredMods)
                    if (m != null && m.isToggle && m.Enabled && m != _mod) mods.Add(m);
            }
            Text(16f, 48f, W - 32f, 20f, title + (mods.Count > 0 ? "  (" + mods.Count + ")" : ""), 13f, dim);
            if (mods.Count == 0)
            {
                Text(16f, 90f, W - 32f, 60f, "Nothing yet. Star mods in the menu\nto put them here.", 15f, dim, TextAlignmentOptions.Center);
                return;
            }

            const int per = 4;
            int pages = Mathf.Max(1, (mods.Count + per - 1) / per);
            _sub = Mathf.Clamp(_sub, 0, pages - 1);
            float y = 72f;
            for (int i = _sub * per; i < mods.Count && i < (_sub + 1) * per; i++)
            {
                Mod mod = mods[i];
                bool on = mod.Enabled;
                Btn(12f, y, W - 24f, 34f, mod.Name,
                    () => { if (mod.isToggle) ModRegistry.SetEffect(mod, !mod.Enabled); else mod.Toggle(); },
                    on ? new Color(accent.r, accent.g, accent.b, 0.28f) : new Color(1f, 1f, 1f, 0.06f), text, 15f);
                Box(24f, y + 11f, 12f, 12f, on ? new Color(0.49f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.25f), 6);
                y += 38f;
            }
            Pager(mods.Count, per, dim, accent);
        }

        private readonly List<string> _roles = new List<string>();
        private readonly List<string> _fake = new List<string>();

        private void DrawPlayers(Color text, Color dim, Color accent)
        {
            var rigs = new List<VRRig>();
            if (NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom)
            {
                if (VRRig.LocalRig != null) rigs.Add(VRRig.LocalRig);
                foreach (VRRig rig in VRRigCache.ActiveRigs)
                    if (rig != null && !rig.isOfflineVRRig && !rigs.Contains(rig)) rigs.Add(rig);
            }
            if (rigs.Count == 0)
            {
                Text(16f, 100f, W - 32f, 40f, "Not in a room", 18f, dim, TextAlignmentOptions.Center);
                return;
            }

            const int per = 10;
            int pages = Mathf.Max(1, (rigs.Count + per - 1) / per);
            _sub = Mathf.Clamp(_sub, 0, pages - 1);
            float colW = (W - 30f) * 0.5f;
            for (int n = 0; n < per; n++)
            {
                int i = _sub * per + n;
                if (i >= rigs.Count) break;
                VRRig rig = rigs[i];
                float x = 12f + (n / 5) * (colW + 6f);
                float y = 50f + (n % 5) * 32f;
                Box(x, y, colW, 28f, new Color(1f, 1f, 1f, 0.05f), 8);
                Color swatch;
                try { swatch = rig.playerColor; } catch { swatch = Color.gray; }
                swatch.a = 1f;
                Box(x + 6f, y + 6f, 16f, 16f, swatch, 8);
                string name = !string.IsNullOrEmpty(rig.playerNameVisible) ? rig.playerNameVisible : "Player";
                string badge = "";
                try
                {
                    CosmeticChecker.GetSpecialRoles(rig, _roles, _fake);
                    if (_roles.Count > 0) badge = " <color=#ffd34d>" + _roles[0] + "</color>";
                    else if (_fake.Count > 0) badge = " <color=#ff5a5a>" + _fake[0] + "</color>";
                }
                catch { }
                Text(x + 28f, y, colW - 32f, 28f, (rig.isOfflineVRRig ? "<b>" + name + "</b>" : name) + "<size=80%>" + badge + "</size>", 13f, text);
            }
            Pager(rigs.Count, per, dim, accent);
        }

        private void DrawMusic(Color text, Color dim, Color accent)
        {
            SpotifyMod spotify = SpotifyMod.Instance;
            if (spotify == null || !spotify.Enabled)
            {
                Text(16f, 66f, W - 32f, 50f, "Shows what your PC is playing\n(Spotify, browsers and more).", 15f, dim, TextAlignmentOptions.Center);
                if (spotify != null)
                    Btn(W * 0.5f - 110f, 140f, 220f, 40f, "Turn on Now Playing", () => ModRegistry.SetEffect(spotify, true), accent, Color.white, 15f);
                return;
            }

            string title = SpotifyMod.Title, artist = SpotifyMod.Artist;
            bool any = !string.IsNullOrEmpty(title);
            Text(18f, 58f, W - 36f, 32f, any ? "<b>" + title + "</b>" : "Nothing playing", 22f, text);
            Text(18f, 92f, W - 36f, 24f, any ? artist : "", 16f, dim);
            Text(18f, 120f, W - 36f, 20f, any ? (SpotifyMod.IsPlaying ? "Playing" : "Paused") : "", 13f, accent);

            float bw = 100f, gap = 14f, x = (W - 3f * bw - 2f * gap) * 0.5f, y = 170f;
            Btn(x, y, bw, 46f, "Previous", () => spotify.Send("prev"), new Color(1f, 1f, 1f, 0.08f), text, 15f);
            Btn(x + bw + gap, y, bw, 46f, SpotifyMod.IsPlaying ? "Pause" : "Play", () => spotify.Send("toggle"), accent, Color.white, 16f);
            Btn(x + 2f * (bw + gap), y, bw, 46f, "Next", () => spotify.Send("next"), new Color(1f, 1f, 1f, 0.08f), text, 15f);
        }
    }
}
