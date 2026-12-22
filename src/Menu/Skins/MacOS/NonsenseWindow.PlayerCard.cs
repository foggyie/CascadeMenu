using System;
using NonsenseMenu.Mods.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// macOS window version of the player card: a popup with a live camera
    /// (first person / third person / front), stats and quick actions — the
    /// same card the ImGui menu has. Pops in, the tab highlight glides, the
    /// LIVE dot pulses and the border glows in the player's fur color.
    /// </summary>
    internal sealed partial class NonsenseWindow
    {
        private RectTransform _cardOverlay;

        internal void OpenPlayerCard(NonsensePlayerRow row)
        {
            if (row == null) return;
            ClosePlayerCardNow();
            CloseDropdown();

            _cardOverlay = NonsenseUI.Rect("PlayerCardOverlay", _root);
            NonsenseUI.Stretch(_cardOverlay);
            Image dim = NonsenseUI.Image(_cardOverlay, NonsenseSprites.White(), Theme.ModalDim, Image.Type.Simple);
            dim.raycastTarget = false;
            Register(_cardOverlay, NonsenseLayerGroup.Overlay, () => { }); // blocks clicks behind the card

            const float W = 460f, H = 486f;
            RectTransform panel = NonsenseUI.Center("Card", _cardOverlay, 0f, 0f, W, H);
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            Register(panel, NonsenseLayerGroup.Overlay, () => { }); // clicks on the card stay on the card

            Color fur = row.GetColor != null ? row.GetColor() : Color.gray;
            RectTransform glowRect = NonsenseUI.Rect("Glow", panel);
            NonsenseUI.Stretch(glowRect, -3f, -3f, -3f, -3f);
            Image glow = NonsenseUI.Panel(glowRect, new Color(fur.r, fur.g, fur.b, 0.45f), 15);
            glow.raycastTarget = false;
            NonsenseUI.Panel(panel, Theme.ViewBg, 12);
            RectTransform border = NonsenseUI.Rect("Border", panel);
            NonsenseUI.Stretch(border);
            NonsenseUI.Outline(border, Theme.ViewBorder, 12);

            // Fur-colored wash along the top.
            RectTransform wash = NonsenseUI.TopLeft("Wash", panel, 1f, 1f, W - 2f, 70f);
            NonsenseUI.Image(wash, NonsenseSprites.RoundedTop(11), new Color(fur.r, fur.g, fur.b, 0.18f), Image.Type.Sliced).raycastTarget = false;

            // Header: live portrait, name, platform, actor #, close.
            RectTransform avatar = NonsenseUI.TopLeft("Avatar", panel, 16f, 14f, 46f, 46f);
            NonsenseUI.Image(avatar, NonsenseSprites.Circle(), Theme.AvatarBg, Image.Type.Simple);
            RectTransform faceRect = NonsenseUI.Rect("Face", avatar);
            NonsenseUI.Stretch(faceRect, 4f, 4f, 4f, 4f);
            Image face = NonsenseUI.Image(faceRect, NonsenseSprites.GorillaFace(), fur, Image.Type.Simple);
            RectTransform liveRect = NonsenseUI.Rect("Live", avatar);
            NonsenseUI.Stretch(liveRect, 1f, 1f, 1f, 1f);
            var live = liveRect.gameObject.AddComponent<RawImage>();
            live.raycastTarget = false;
            avatar.gameObject.AddComponent<NonsenseRigPortrait>().Configure(live, face, row.GetRig, row.GetColor);

            TMP_Text name = NonsenseUI.Text(NonsenseUI.TopLeft("Name", panel, 72f, 16f, W - 140f, 24f),
                row.Title, 16f, Theme.TextPrimary, TextAlignmentOptions.Left, true);
            name.overflowMode = TextOverflowModes.Ellipsis;
            TMP_Text sub = NonsenseUI.Text(NonsenseUI.TopLeft("Sub", panel, 72f, 40f, W - 140f, 18f),
                string.Empty, 10.5f, Theme.TextSecondary, TextAlignmentOptions.Left);

            NonsenseButtonView close = NonsenseWidgets.Button(this, panel, "Close", false, ClosePlayerCard, NonsenseLayerGroup.Overlay);
            close.Root.anchorMin = close.Root.anchorMax = new Vector2(1f, 1f);
            close.Root.pivot = new Vector2(1f, 1f);
            close.Root.anchoredPosition = new Vector2(-14f, -18f);
            close.Root.sizeDelta = new Vector2(62f, 24f);

            // Live camera view.
            const float camW = W - 32f, camH = 241f;
            RectTransform camRect = NonsenseUI.TopLeft("Camera", panel, 16f, 72f, camW, camH);
            NonsenseUI.Panel(camRect, new Color(0.04f, 0.045f, 0.06f, 1f), 10);
            RectTransform camImageRect = NonsenseUI.Rect("Image", camRect);
            NonsenseUI.Stretch(camImageRect, 1f, 1f, 1f, 1f);
            var camImage = camImageRect.gameObject.AddComponent<RawImage>();
            camImage.raycastTarget = false;
            camImageRect.gameObject.AddComponent<RectMask2D>();

            RectTransform badge = NonsenseUI.TopLeft("Live", camRect, 10f, 10f, 56f, 20f);
            NonsenseUI.Panel(badge, new Color(0f, 0f, 0f, 0.55f), 10).raycastTarget = false;
            RectTransform dotRect = NonsenseUI.TopLeft("Dot", badge, 8f, 6f, 8f, 8f);
            Image dot = NonsenseUI.Image(dotRect, NonsenseSprites.Circle(), new Color(1f, 0.25f, 0.3f), Image.Type.Simple);
            NonsenseUI.Text(NonsenseUI.TopLeft("Text", badge, 20f, 1f, 34f, 18f), "LIVE", 9.5f, Color.white, TextAlignmentOptions.Left, true);

            // Camera tabs with a gliding highlight.
            const float tabsTop = 72f + camH + 10f, tabsH = 30f;
            RectTransform tabs = NonsenseUI.TopLeft("Tabs", panel, 16f, tabsTop, camW, tabsH);
            NonsenseUI.Panel(tabs, Theme.FieldBg, 8);
            float seg = camW / 3f;
            RectTransform highlight = NonsenseUI.TopLeft("Highlight", tabs, 3f, 3f, seg - 6f, tabsH - 6f);
            NonsenseUI.Panel(highlight, Theme.Accent, 6).raycastTarget = false;
            string[] tabNames = { "First person", "Third person", "Front" };
            var tabLabels = new TMP_Text[3];
            var card = panel.gameObject.AddComponent<NonsensePlayerCardView>();
            for (int i = 0; i < 3; i++)
            {
                int mode = i;
                RectTransform tab = NonsenseUI.TopLeft("Tab" + i, tabs, seg * i, 0f, seg, tabsH);
                tabLabels[i] = NonsenseUI.Text(tab, tabNames[i], 11f, Theme.TextSecondary, TextAlignmentOptions.Center, true);
                Register(tab, NonsenseLayerGroup.Overlay, () => card.Mode = mode);
            }

            // Stats.
            float statsTop = tabsTop + tabsH + 10f;
            string[] statNames = { "FPS", "Platform", "Speed", "Distance" };
            var statValues = new TMP_Text[4];
            float gap = 8f, cell = (camW - gap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                RectTransform box = NonsenseUI.TopLeft("Stat" + i, panel, 16f + i * (cell + gap), statsTop, cell, 46f);
                NonsenseUI.Panel(box, Theme.FieldBg, 8).raycastTarget = false;
                NonsenseUI.Text(NonsenseUI.TopLeft("Label", box, 0f, 5f, cell, 14f), statNames[i], 9f, Theme.TextSecondary, TextAlignmentOptions.Center);
                statValues[i] = NonsenseUI.Text(NonsenseUI.TopLeft("Value", box, 2f, 20f, cell - 4f, 20f), "-", 13f, Theme.TextPrimary, TextAlignmentOptions.Center, true);
            }

            // Actions.
            float actionsTop = statsTop + 46f + 10f;
            RectTransform actions = NonsenseUI.TopLeft("Actions", panel, 16f, actionsTop, camW, 26f);
            string[] labels = { "Teleport", "Name", "ID", "Mute", "Report" };
            float aw = (camW - 6f * 4f) / 5f;
            NonsenseButtonView muteButton = null;
            for (int i = 0; i < labels.Length; i++)
            {
                Action click;
                switch (i)
                {
                    case 0: click = () => card.Teleport(); break;
                    case 1: click = row.CopyName; break;
                    case 2: click = row.CopyId; break;
                    case 3: click = row.ToggleMute; break;
                    default: click = row.Report; break;
                }
                NonsenseButtonView b = NonsenseWidgets.Button(this, actions, labels[i], i == 0, click, NonsenseLayerGroup.Overlay);
                b.Root.anchorMin = b.Root.anchorMax = new Vector2(0f, 0.5f);
                b.Root.pivot = new Vector2(0f, 0.5f);
                b.Root.anchoredPosition = new Vector2(i * (aw + 6f), 0f);
                b.Root.sizeDelta = new Vector2(aw, 26f);
                if (i == 3) muteButton = b;
            }

            TMP_Text coords = NonsenseUI.Text(NonsenseUI.TopLeft("Coords", panel, 16f, actionsTop + 34f, camW, 16f),
                string.Empty, 9.5f, Theme.TextTertiary, TextAlignmentOptions.Center);

            card.Setup(row, group, panel, glow, camImage, dot, highlight, seg, tabLabels, statValues, sub, coords,
                muteButton != null ? muteButton.Label : null, Theme, this);
        }

        internal void ClosePlayerCard()
        {
            if (_cardOverlay == null) return;
            NonsensePlayerCardView view = _cardOverlay.GetComponentInChildren<NonsensePlayerCardView>();
            if (view != null) view.Close(ClosePlayerCardNow);
            else ClosePlayerCardNow();
        }

        private void ClosePlayerCardNow()
        {
            if (_cardOverlay != null) Destroy(_cardOverlay.gameObject);
            _cardOverlay = null;
            RemoveInteractables(NonsenseLayerGroup.Overlay);
        }
    }

    /// <summary>Drives the macOS player card: camera, stats, tab glide, open / close animation.</summary>
    internal sealed class NonsensePlayerCardView : MonoBehaviour
    {
        internal int Mode = NonsensePlayerCam.ThirdPerson;

        private NonsensePlayerRow _row;
        private CanvasGroup _group;
        private RectTransform _panel;
        private Image _glow;
        private RawImage _camImage;
        private Image _dot;
        private RectTransform _highlight;
        private float _seg;
        private TMP_Text[] _tabs;
        private TMP_Text[] _stats;
        private TMP_Text _sub, _coords, _mute;
        private NonsenseTheme _theme;
        private NonsenseWindow _window;
        private readonly NonsensePlayerCam _cam = new NonsensePlayerCam();
        private float _anim;
        private bool _closing;
        private Action _onClosed;
        private Vector3 _lastPos;
        private float _lastTime, _speed, _nextStats;

        internal void Setup(NonsensePlayerRow row, CanvasGroup group, RectTransform panel, Image glow, RawImage camImage,
            Image dot, RectTransform highlight, float seg, TMP_Text[] tabs, TMP_Text[] stats, TMP_Text sub,
            TMP_Text coords, TMP_Text mute, NonsenseTheme theme, NonsenseWindow window)
        {
            _row = row; _group = group; _panel = panel; _glow = glow; _camImage = camImage; _dot = dot;
            _highlight = highlight; _seg = seg; _tabs = tabs; _stats = stats; _sub = sub; _coords = coords;
            _mute = mute; _theme = theme; _window = window;
            _group.alpha = 0f;
            _panel.localScale = Vector3.one * 0.92f;
        }

        internal void Close(Action onClosed)
        {
            _closing = true;
            _onClosed = onClosed;
        }

        internal void Teleport()
        {
            VRRig rig = Rig();
            if (rig == null) return;
            SafeTeleport.Go(SafeTeleport.NextTo(rig, SafeTeleport.Here, 1.3f));
            NonsenseMenu.Mods.Core.ModKit.Notify("Teleport", "Teleported to " + _row.Title);
        }

        private VRRig Rig()
        {
            if (_row == null) return null;
            return _row.GetRig != null ? _row.GetRig() : PlayerActions.FindRigObject(PlayerActions.FindPlayer(_row.UserId));
        }

        private void Update()
        {
            if (_row == null) return;
            float dt = Time.unscaledDeltaTime;

            // Open: pop + fade in. Close: shrink + fade out, then remove.
            _anim = Mathf.MoveTowards(_anim, _closing ? 0f : 1f, dt * (_closing ? 7f : 5f));
            float ease = 1f - Mathf.Pow(1f - _anim, 3f);
            _group.alpha = ease;
            _panel.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, ease);
            _panel.anchoredPosition = new Vector2(0f, -(1f - ease) * 24f);
            if (_closing && _anim <= 0f)
            {
                _cam.Dispose();
                Action done = _onClosed;
                _onClosed = null;
                if (done != null) done();
                return;
            }
            if (!_closing && !PlayerRoster.Contains(_row.UserId)) _window.ClosePlayerCard();

            // Fur glow pulse + LIVE dot.
            Color fur = _row.GetColor != null ? _row.GetColor() : Color.gray;
            _glow.color = new Color(fur.r, fur.g, fur.b, 0.25f + 0.2f * Mathf.Sin(Time.unscaledTime * 2.2f));
            Color dot = _dot.color;
            dot.a = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f);
            _dot.color = dot;

            // Tab highlight glides to the picked tab.
            Vector2 hp = _highlight.anchoredPosition;
            float target = _seg * Mode + 3f;
            hp.x = Mathf.Lerp(hp.x, target, 1f - Mathf.Exp(-14f * dt));
            _highlight.anchoredPosition = hp;
            for (int i = 0; i < _tabs.Length; i++) _tabs[i].color = i == Mode ? Color.white : (Color)_theme.TextSecondary;

            VRRig rig = Rig();
            if (rig != null)
            {
                _cam.Render(rig, Mode);
                if (_camImage.texture != _cam.Texture) _camImage.texture = _cam.Texture;
                float now = Time.unscaledTime;
                Vector3 pos = rig.transform.position;
                if (_lastTime > 0f && now - _lastTime > 0.0001f)
                    _speed = Mathf.Lerp(_speed, (pos - _lastPos).magnitude / (now - _lastTime), 0.15f);
                _lastPos = pos;
                _lastTime = now;
            }

            if (Time.unscaledTime < _nextStats) return;
            _nextStats = Time.unscaledTime + 0.2f;
            NetPlayer net = PlayerActions.FindPlayer(_row.UserId);
            string platform = PlayerActions.PlatformTag(net, rig);
            string sub = net != null ? "Player #" + net.ActorNumber : "Player";
            if (platform != null) sub = "[" + platform.ToUpperInvariant() + "]  " + sub;
            try { if (net != null && net.IsMasterClient) sub += "  ·  master"; } catch { }
            _sub.text = sub;

            int fps = rig != null ? PlayerActions.GetRigFps(rig) : -1;
            _stats[0].text = fps >= 0 ? fps.ToString() : "-";
            _stats[0].color = fps < 0 ? (Color)_theme.TextPrimary : fps < 30 ? new Color(1f, 0.4f, 0.4f) : fps < 60 ? new Color(1f, 0.8f, 0.3f) : (Color)_theme.TextPrimary;
            _stats[1].text = platform ?? "?";
            _stats[1].color = platform != null ? PlayerActions.PlatformColor(platform) : (Color)_theme.TextPrimary;
            _stats[2].text = _speed.ToString("0.0") + " m/s";
            Camera cam = NonsenseMenu.Menu.NonsenseMenuBehaviour.ResolveViewCamera();
            _stats[3].text = rig != null && cam != null ? Vector3.Distance(cam.transform.position, rig.transform.position).ToString("0.0") + " m" : "-";
            if (rig != null)
            {
                Vector3 p = rig.transform.position;
                _coords.text = "X " + p.x.ToString("0.0") + "    Y " + p.y.ToString("0.0") + "    Z " + p.z.ToString("0.0");
            }
            if (_mute != null && _row.IsMuted != null) _mute.text = _row.IsMuted() ? "Unmute" : "Mute";
        }

        private void OnDestroy()
        {
            _cam.Dispose();
        }
    }
}
