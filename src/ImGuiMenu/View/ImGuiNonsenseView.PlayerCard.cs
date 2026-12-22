using System;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Player card: a floating window for one player with a live camera
    /// (first person / third person / front), their stats and quick actions.
    /// Opens with a pop + slide, the camera tab highlight glides between
    /// tabs, a pulsing LIVE badge, and the header glows in their fur color.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private static readonly string[] CamTabs = { "First person", "Third person", "Front" };

        private NonsensePlayerRow _card;
        private bool _cardOpen;
        private bool _cardClosing;
        private float _cardAnim;        // 0 hidden → 1 shown
        private int _cardMode = NonsensePlayerCam.ThirdPerson;
        private float _cardTabX = -1f;  // animated tab highlight position
        private NonsensePlayerCam _cardCam;
        private Vector3 _cardLastPos;
        private float _cardLastTime;
        private float _cardSpeed;

        internal void OpenPlayerCard(NonsensePlayerRow player)
        {
            if (player == null) return;
            bool same = _card != null && _cardOpen && _card.UserId == player.UserId;
            _card = player;
            _cardOpen = true;
            _cardClosing = false;
            if (!same) _cardAnim = 0f;
            _cardSpeed = 0f;
            _cardLastTime = 0f;
        }

        private void ClosePlayerCard()
        {
            _cardClosing = true;
        }

        private void DrawPlayerCard(int width, int height)
        {
            if (!_cardOpen || _card == null) return;

            // Left the room: close the card.
            if (!PlayerRoster.Contains(_card.UserId)) ClosePlayerCard();

            float dt = Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f);
            _cardAnim = Mathf.MoveTowards(_cardAnim, _cardClosing ? 0f : 1f, dt * (_cardClosing ? 7f : 5f));
            if (_cardClosing && _cardAnim <= 0f)
            {
                _cardOpen = false;
                _cardClosing = false;
                if (_cardCam != null) { _cardCam.Dispose(); _cardCam = null; }
                return;
            }
            float ease = 1f - Mathf.Pow(1f - _cardAnim, 3f); // ease-out cubic

            VRRig rig = _card.GetRig != null ? _card.GetRig() : PlayerActions.FindRigObject(PlayerActions.FindPlayer(_card.UserId));
            NetPlayer net = PlayerActions.FindPlayer(_card.UserId);
            Color fur = _card.GetColor != null ? _card.GetColor() : Color.gray;
            Color accent = ImGuiStyleBuilder.Accent(_config);

            if (rig != null)
            {
                if (_cardCam == null) _cardCam = new NonsensePlayerCam();
                _cardCam.Render(rig, _cardMode);
                TrackSpeed(rig);
            }

            // Pop + slide up on open.
            float w = Mathf.Min(460f, width - 40f);
            float scale = Mathf.Lerp(0.92f, 1f, ease);
            ImGui.SetNextWindowSize(new NVec2(w * scale, 0f), ImGuiCond.Always);
            ImGui.SetNextWindowPos(new NVec2(width * 0.5f, height * 0.5f + (1f - ease) * 28f), ImGuiCond.Always, new NVec2(0.5f, 0.5f));
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Mathf.Clamp01(ease));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, Mathf.Max(12f, ImGui.GetStyle().WindowRounding));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(16f, 14f));
            bool open = true;
            ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse |
                                     ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar;
            if (ImGui.Begin("##playercard", ref open, flags))
            {
                DrawCardHeader(rig, net, fur);
                DrawCardCamera(rig, accent);
                DrawCardTabs(accent);
                DrawCardStats(rig, net);
                DrawCardActions(rig, net);
                DrawCardFooter(rig);

                // Fur-colored glow border.
                ImDrawListPtr fg = ImGui.GetWindowDrawList();
                NVec2 wpos = ImGui.GetWindowPos(), wsize = ImGui.GetWindowSize();
                float pulse = 0.35f + 0.15f * Mathf.Sin(Time.unscaledTime * 2.2f);
                fg.AddRect(wpos, new NVec2(wpos.X + wsize.X, wpos.Y + wsize.Y),
                    ImGuiStyleBuilder.U32(new Color(fur.r, fur.g, fur.b, pulse * ease)), ImGui.GetStyle().WindowRounding, ImDrawFlags.None, 1.5f);
            }
            ImGui.End();
            ImGui.PopStyleVar(3);

            if (ImGui.IsKeyPressed(ImGuiKey.Escape)) ClosePlayerCard();
        }

        private void TrackSpeed(VRRig rig)
        {
            float now = Time.unscaledTime;
            Vector3 pos = rig.transform.position;
            if (_cardLastTime > 0f && now - _cardLastTime > 0.0001f)
            {
                float v = (pos - _cardLastPos).magnitude / (now - _cardLastTime);
                _cardSpeed = Mathf.Lerp(_cardSpeed, v, 0.15f);
            }
            _cardLastPos = pos;
            _cardLastTime = now;
        }

        private void DrawCardHeader(VRRig rig, NetPlayer net, Color fur)
        {
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec2 wpos = ImGui.GetWindowPos();
            float ww = ImGui.GetWindowWidth();

            // Soft fur-colored wash across the top of the card.
            float washH = 74f;
            draw.AddRectFilledMultiColor(new NVec2(wpos.X + 1f, wpos.Y + 1f), new NVec2(wpos.X + ww - 1f, wpos.Y + washH),
                ImGuiStyleBuilder.U32(new Color(fur.r, fur.g, fur.b, 0.30f)), ImGuiStyleBuilder.U32(new Color(fur.r, fur.g, fur.b, 0.10f)),
                ImGuiStyleBuilder.U32(new Color(fur.r, fur.g, fur.b, 0f)), ImGuiStyleBuilder.U32(new Color(fur.r, fur.g, fur.b, 0f)));

            float size = Mathf.Round(ImGui.GetFrameHeight() * 1.6f);
            NVec2 at = ImGui.GetCursorScreenPos();
            string id = _card.UserId;
            DrawPortrait("card:" + id, () => PlayerActions.FindRigObject(PlayerActions.FindPlayer(id)), fur, at, size);
            ImGui.Dummy(new NVec2(size, size));
            ImGui.SameLine(0f, 10f);

            ImGui.BeginGroup();
            ImGui.Dummy(new NVec2(1f, Mathf.Max(0f, (size - ImGui.GetTextLineHeight() * 2.2f) * 0.5f)));
            ImGui.PushFont(_host.FontBold);
            ImGui.TextUnformatted(Clean(_card.Title));
            ImGui.PopFont();
            string platform = PlayerActions.PlatformTag(net, rig);
            if (platform != null)
            {
                ImGui.SameLine(0f, 6f);
                ImGui.TextColored(ImGuiStyleBuilder.V(PlayerActions.PlatformColor(platform)), "[" + platform.ToUpperInvariant() + "]");
            }
            string sub = net != null ? "Player #" + net.ActorNumber : "Player";
            try { if (net != null && net.IsMasterClient) sub += "  ·  master"; } catch { }
            ImGui.TextDisabled(sub);
            ImGui.EndGroup();

            // Close (×) top right.
            float btn = ImGui.GetFrameHeight();
            NVec2 restore = ImGui.GetCursorPos();
            ImGui.SetCursorPos(new NVec2(ww - btn - 12f, 12f));
            ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(0f, 0f, 0f, 0f));
            if (ImGui.Button("×##closecard", new NVec2(btn, btn))) ClosePlayerCard();
            ImGui.PopStyleColor();
            Tip("Close");
            ImGui.SetCursorPos(restore);
            ImGui.Dummy(new NVec2(1f, 4f));
        }

        private void DrawCardCamera(VRRig rig, Color accent)
        {
            float w = ImGui.GetContentRegionAvail().X;
            float h = Mathf.Round(w * 9f / 16f);
            NVec2 min = ImGui.GetCursorScreenPos();
            var max = new NVec2(min.X + w, min.Y + h);
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float rounding = 10f;
            draw.AddRectFilled(min, max, ImGuiStyleBuilder.U32(new Color(0.04f, 0.045f, 0.06f, 1f)), rounding);
            Texture texture = _cardCam != null ? _cardCam.Texture : null;
            if (texture != null && rig != null)
            {
                draw.AddImageRounded(_host.TextureId(texture), min, max, new NVec2(0f, 1f), new NVec2(1f, 0f), 0xFFFFFFFF, rounding);
            }
            else
            {
                const string text = "No view right now";
                NVec2 ts = ImGui.CalcTextSize(text);
                draw.AddText(new NVec2(min.X + (w - ts.X) * 0.5f, min.Y + (h - ts.Y) * 0.5f), ImGui.GetColorU32(ImGuiCol.TextDisabled), text);
            }

            // Pulsing LIVE badge.
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f);
            var bmin = new NVec2(min.X + 10f, min.Y + 10f);
            NVec2 lts = ImGui.CalcTextSize("LIVE");
            var bmax = new NVec2(bmin.X + lts.X + 26f, bmin.Y + lts.Y + 8f);
            draw.AddRectFilled(bmin, bmax, ImGuiStyleBuilder.U32(new Color(0f, 0f, 0f, 0.55f)), (bmax.Y - bmin.Y) * 0.5f);
            draw.AddCircleFilled(new NVec2(bmin.X + 11f, (bmin.Y + bmax.Y) * 0.5f), 4f, ImGuiStyleBuilder.U32(new Color(1f, 0.25f, 0.3f, pulse)), 12);
            draw.AddText(new NVec2(bmin.X + 19f, bmin.Y + 4f), ImGuiStyleBuilder.U32(Color.white), "LIVE");

            draw.AddRect(min, max, ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0.08f)), rounding, ImDrawFlags.None, 1f);
            ImGui.Dummy(new NVec2(w, h));
            ImGui.Dummy(new NVec2(1f, 4f));
        }

        /// <summary>Segmented tabs; the accent pill glides to the picked one.</summary>
        private void DrawCardTabs(Color accent)
        {
            float w = ImGui.GetContentRegionAvail().X;
            float h = ImGui.GetFrameHeight() + 4f;
            NVec2 min = ImGui.GetCursorScreenPos();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec4 fbg = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
            draw.AddRectFilled(min, new NVec2(min.X + w, min.Y + h), ImGuiStyleBuilder.U32(new Color(fbg.X, fbg.Y, fbg.Z, Mathf.Max(fbg.W, 0.9f))), h * 0.3f);

            float seg = w / CamTabs.Length;
            float target = min.X + seg * _cardMode;
            if (_cardTabX < 0f || Mathf.Abs(_cardTabX - target) > w) _cardTabX = target;
            _cardTabX = Mathf.Lerp(_cardTabX, target, 1f - Mathf.Exp(-14f * Mathf.Max(ImGui.GetIO().DeltaTime, 0.0001f)));
            draw.AddRectFilled(new NVec2(_cardTabX + 3f, min.Y + 3f), new NVec2(_cardTabX + seg - 3f, min.Y + h - 3f),
                ImGuiStyleBuilder.U32(accent), (h - 6f) * 0.3f);

            for (int i = 0; i < CamTabs.Length; i++)
            {
                ImGui.SetCursorScreenPos(new NVec2(min.X + seg * i, min.Y));
                if (ImGui.InvisibleButton("##camtab" + i, new NVec2(seg, h))) _cardMode = i;
                bool on = i == _cardMode;
                NVec2 ts = ImGui.CalcTextSize(CamTabs[i]);
                uint color = on ? ImGuiStyleBuilder.U32(Color.white) : ImGui.GetColorU32(ImGui.IsItemHovered() ? ImGuiCol.Text : ImGuiCol.TextDisabled);
                draw.AddText(new NVec2(min.X + seg * i + (seg - ts.X) * 0.5f, min.Y + (h - ts.Y) * 0.5f), color, CamTabs[i]);
            }
            ImGui.SetCursorScreenPos(new NVec2(min.X, min.Y + h));
            ImGui.Dummy(new NVec2(w, 6f));
        }

        private void DrawCardStats(VRRig rig, NetPlayer net)
        {
            int fps = rig != null ? PlayerActions.GetRigFps(rig) : -1;
            float dist = -1f;
            Camera cam = NonsenseMenu.Menu.NonsenseMenuBehaviour.ResolveViewCamera();
            if (rig != null && cam != null) dist = Vector3.Distance(cam.transform.position, rig.transform.position);
            string platform = PlayerActions.PlatformTag(net, rig) ?? "?";

            string[] labels = { "FPS", "Platform", "Speed", "Distance" };
            string[] values =
            {
                fps >= 0 ? fps.ToString() : "-",
                platform,
                _cardSpeed.ToString("0.0") + " m/s",
                dist >= 0f ? dist.ToString("0.0") + " m" : "-"
            };
            float w = ImGui.GetContentRegionAvail().X;
            float gap = 8f;
            float cell = (w - gap * 3f) / 4f;
            float h = ImGui.GetTextLineHeight() * 2.6f + 10f;
            NVec2 origin = ImGui.GetCursorScreenPos();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec4 fbg = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
            for (int i = 0; i < 4; i++)
            {
                var min = new NVec2(origin.X + i * (cell + gap), origin.Y);
                var max = new NVec2(min.X + cell, min.Y + h);
                draw.AddRectFilled(min, max, ImGuiStyleBuilder.U32(new Color(fbg.X, fbg.Y, fbg.Z, Mathf.Max(fbg.W, 0.85f))), 8f);
                NVec2 ls = ImGui.CalcTextSize(labels[i]);
                draw.AddText(new NVec2(min.X + (cell - ls.X) * 0.5f, min.Y + 6f), ImGui.GetColorU32(ImGuiCol.TextDisabled), labels[i]);
                ImGui.PushFont(_host.FontBold);
                string v = Fit(values[i], cell - 8f);
                NVec2 vs = ImGui.CalcTextSize(v);
                Color vc = i == 0 && fps >= 0 ? (fps < 30 ? new Color(1f, 0.4f, 0.4f) : fps < 60 ? new Color(1f, 0.8f, 0.3f) : Color.white)
                    : i == 1 && platform != "?" ? PlayerActions.PlatformColor(platform) : Color.white;
                draw.AddText(new NVec2(min.X + (cell - vs.X) * 0.5f, max.Y - vs.Y - 6f), ImGuiStyleBuilder.U32(vc), v);
                ImGui.PopFont();
            }
            ImGui.Dummy(new NVec2(w, h));
            ImGui.Dummy(new NVec2(1f, 4f));
        }

        private void DrawCardActions(VRRig rig, NetPlayer net)
        {
            float w = ImGui.GetContentRegionAvail().X;
            float gap = ImGui.GetStyle().ItemSpacing.X;
            float third = (w - gap * 2f) / 3f;
            float half = (w - gap) / 2f;

            if (ImGui.Button("Teleport##ct", new NVec2(third, 0f)) && rig != null)
            {
                SafeTeleport.Go(SafeTeleport.NextTo(rig, SafeTeleport.Here, 1.3f));
                Toast("Teleport", "Teleported to " + Clean(_card.Title));
            }
            Tip("Teleport", "Land next to them (never inside a wall)");
            ImGui.SameLine();
            if (ImGui.Button("Copy name##cn", new NVec2(third, 0f))) Run(_card.CopyName);
            ImGui.SameLine();
            if (ImGui.Button("Copy ID##ci", new NVec2(third, 0f))) Run(_card.CopyId);

            bool muted = _card.IsMuted != null && _card.IsMuted();
            if (ImGui.Button((muted ? "Unmute" : "Mute") + "##cm", new NVec2(half, 0f))) Run(_card.ToggleMute);
            Tip(muted ? "Unmute" : "Mute", "Only for you: stop or start hearing this player");
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, ImGuiStyleBuilder.V(new Color(0.62f, 0.18f, 0.2f, 0.85f)));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGuiStyleBuilder.V(new Color(0.75f, 0.22f, 0.25f, 0.95f)));
            if (ImGui.Button("Report##cr", new NVec2(half, 0f))) Run(_card.Report);
            ImGui.PopStyleColor(2);
            Tip("Report", "Open the game's report menu for this player");
            ImGui.Dummy(new NVec2(1f, 2f));
        }

        private void DrawCardFooter(VRRig rig)
        {
            if (rig == null) return;
            Vector3 p = rig.transform.position;
            string text = "X " + p.x.ToString("0.0") + "   Y " + p.y.ToString("0.0") + "   Z " + p.z.ToString("0.0");
            float w = ImGui.GetContentRegionAvail().X;
            NVec2 ts = ImGui.CalcTextSize(text);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (w - ts.X) * 0.5f);
            ImGui.TextDisabled(text);
        }
    }
}
