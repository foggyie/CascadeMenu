using System.Collections.Generic;
using System.Globalization;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Overlays;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// The Dear ImGui overlay layer: notifications and HUDs, drawn without
    /// input on a full-view canvas (screen on PC, head-locked in VR). It runs
    /// in its own ImGui context so it keeps working while the menu is closed.
    /// </summary>
    internal sealed class ImGuiOverlayView
    {

        private const float ToastLife = 4.5f;

        private readonly ImGuiHost _host;
        private readonly MenuConfig _config;
        private readonly List<ImGuiToastItem> _toasts = new List<ImGuiToastItem>();
        private readonly List<OverlayMod> _scratch = new List<OverlayMod>();

        internal ImGuiOverlayView(ImGuiHost host, MenuConfig config)
        {
            _host = host;
            _config = config;
        }

        internal bool HasContent
        {
            get
            {
                if (_toasts.Count > 0) return true;
                if (!OverlayMod.ImGuiMode) return false;
                return OverlayMod.RunningHuds.Count > 0 || (_config != null && (_config.ArrayListOn.Value || _config.WatermarkOn.Value));
            }
        }

        internal void Toast(string title, string message)
        {
            ImGuiToasts.Add(_toasts, title, message);
        }

        internal void Draw(int width, int height)
        {
            if (OverlayMod.ImGuiMode)
            {
                DrawHuds(width, height);
                DrawArrayList(width, height);
            }
            DrawToasts(width, height);
        }

        // -----------------------------------------------------------------
        // HUDs
        // -----------------------------------------------------------------
        private void DrawHuds(int width, int height)
        {
            const float margin = 18f;
            const float gap = 6f;
            bool vr = NonsenseMenuBehaviour.IsVrActive();
            int spread = _config != null ? Mathf.Clamp(_config.ImGuiHudSpread.Value, 0, 2) : 1;
            float spreadX = vr ? (spread == 0 ? 0.42f : spread == 1 ? 0.58f : 0.85f)
                               : (spread == 0 ? 0.6f : spread == 1 ? 0.88f : 1f);
            float spreadY = vr ? (spread == 0 ? 0.6f : spread == 1 ? 0.75f : 0.95f)
                               : (spread == 0 ? 0.7f : spread == 1 ? 0.92f : 1f);
            bool pushed = _host.HudFont.NativePtrIsValid();
            if (pushed) ImGui.PushFont(_host.HudFont);
            IReadOnlyList<OverlayMod> running = OverlayMod.RunningHuds;

            for (int a = 0; a <= (int)HudAnchor.BottomRight; a++)
            {
                var anchor = (HudAnchor)a;
                _scratch.Clear();
                for (int i = 0; i < running.Count; i++)
                {
                    if (running[i] != null && running[i].ImGuiAnchor == anchor) _scratch.Add(running[i]);
                }
                if (_scratch.Count == 0) continue;
                _scratch.Sort((x, y) =>
                {
                    int bySlot = x.ImGuiSlot.CompareTo(y.ImGuiSlot);
                    return bySlot != 0 ? bySlot : string.CompareOrdinal(x.Name, y.Name);
                });

                bool bottom = anchor == HudAnchor.BottomLeft || anchor == HudAnchor.BottomCenter || anchor == HudAnchor.BottomRight;
                bool mid = anchor == HudAnchor.MidLeft || anchor == HudAnchor.MidRight;
                float px = anchor == HudAnchor.TopLeft || anchor == HudAnchor.MidLeft || anchor == HudAnchor.BottomLeft ? 0f
                    : anchor == HudAnchor.TopCenter || anchor == HudAnchor.BottomCenter ? 0.5f : 1f;
                // HUDs live inside a centered box so they stay in sight (VR lenses
                // cut off the far corners of the overlay). Settings → HUD spread.
                float left = (width - width * spreadX) * 0.5f + margin;
                float right = width - left;
                float top = (height - height * spreadY) * 0.5f + margin;
                float under = height - top;
                float x = px == 0f ? left : px == 0.5f ? width * 0.5f : right;
                float y = bottom ? under : mid ? height * 0.42f : top;

                for (int i = 0; i < _scratch.Count; i++)
                {
                    float used = DrawHud(_scratch[i], new NVec2(x, y), new NVec2(px, bottom ? 1f : 0f), a * 100 + i);
                    y += bottom ? -(used + gap) : used + gap;
                }
            }
            if (pushed) ImGui.PopFont();
        }

        // -----------------------------------------------------------------
        // ArrayList + watermark (Dear ImGui look)
        // -----------------------------------------------------------------
        private void DrawArrayList(int width, int height)
        {
            if (_config == null || (!_config.ArrayListOn.Value && !_config.WatermarkOn.Value)) return;
            bool vr = NonsenseMenuBehaviour.IsVrActive();
            // Same in-sight box as the HUDs, so nothing sits at the edge of a VR lens.
            float boxX = vr ? 0.62f : 1f, boxY = vr ? 0.8f : 1f;
            float left = (width - width * boxX) * 0.5f + 14f;
            float right = width - left;
            float top = (height - height * boxY) * 0.5f + 14f;
            int size = Mathf.Clamp(_config.ArrayListSize.Value, 0, 2);
            float scale = (size == 0 ? 0.85f : size == 2 ? 1.3f : 1f) * (vr ? 1.25f : 1f);
            bool listRight = _config.ArrayListSide.Value == 0;
            bool rainbow = _config.ArrayListRainbow.Value;

            ImFontPtr font = _host.HudFont.NativePtrIsValid() ? _host.HudFont : ImGui.GetFont();
            ImFontPtr bold = _host.HudFontBold.NativePtrIsValid() ? _host.HudFontBold : font;
            float fontSize = font.FontSize * scale;
            float ratio = fontSize / Mathf.Max(1f, ImGui.GetFontSize());
            ImDrawListPtr draw = ImGui.GetForegroundDrawList();
            Color accent = ImGuiStyleBuilder.Accent(_config);
            NVec4 wb = ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg];
            NVec4 tx = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
            uint bg = ImGuiStyleBuilder.U32(new Color(wb.X, wb.Y, wb.Z, 0.9f));
            uint text = ImGuiStyleBuilder.U32(new Color(tx.X, tx.Y, tx.Z, 1f));
            uint dim = ImGuiStyleBuilder.U32(new Color(tx.X, tx.Y, tx.Z, 0.65f));
            float padX = 8f * scale, padY = 4f * scale;

            if (_config.WatermarkOn.Value)
            {
                string title = NonsenseMenu.Menu.MenuBrand.Name;
                string rest = "  " + ArrayListData.Watermark();
                float titleW = ImGui.CalcTextSize(title).X * ratio;
                float restW = ImGui.CalcTextSize(rest).X * ratio;
                float w = titleW + restW + padX * 2f;
                float h = fontSize + padY * 2f + 2f;
                float x = listRight ? left : right - w;
                var a = new NVec2(x, top);
                var b = new NVec2(x + w, top + h);
                draw.AddRectFilled(a, b, bg, 3f);
                draw.AddRectFilled(a, new NVec2(b.X, a.Y + 2f), ImGuiStyleBuilder.U32(rainbow ? ArrayListData.Rainbow(0) : accent), 3f, ImDrawFlags.RoundCornersTop);
                draw.AddText(bold, fontSize, new NVec2(x + padX, top + padY + 2f), ImGuiStyleBuilder.U32(accent), title);
                draw.AddText(font, fontSize, new NVec2(x + padX + titleW, top + padY + 2f), dim, rest);
            }

            if (!_config.ArrayListOn.Value) return; // watermark only
            IReadOnlyList<ArrayListData.Entry> entries = ArrayListData.Active;
            bool showCategory = _config.ArrayListCategory.Value;
            float smallSize = fontSize * 0.78f;
            float smallRatio = smallSize / Mathf.Max(1f, ImGui.GetFontSize());
            float y = top;
            float rowH = fontSize + padY * 2f;
            for (int i = 0; i < entries.Count && i < 24; i++)
            {
                string name = entries[i].Name;
                string category = showCategory ? "  " + entries[i].Category : string.Empty;
                float nameW = ImGui.CalcTextSize(name).X * ratio;
                float catW = category.Length > 0 ? ImGui.CalcTextSize(category).X * smallRatio : 0f;
                float w = nameW + catW + padX * 2f + 3f;
                float x = listRight ? right - w : left;
                draw.AddRectFilled(new NVec2(x, y), new NVec2(x + w, y + rowH), bg);
                uint bar = ImGuiStyleBuilder.U32(rainbow ? ArrayListData.Rainbow(i + 1) : accent);
                if (listRight) draw.AddRectFilled(new NVec2(x + w - 3f, y), new NVec2(x + w, y + rowH), bar);
                else draw.AddRectFilled(new NVec2(x, y), new NVec2(x + 3f, y + rowH), bar);
                float tx0 = x + padX + (listRight ? 0f : 3f);
                draw.AddText(font, fontSize, new NVec2(tx0, y + padY), text, name);
                if (category.Length > 0)
                    draw.AddText(font, smallSize, new NVec2(tx0 + nameW, y + padY + (fontSize - smallSize) * 0.6f), dim, category);
                y += rowH;
            }
        }

        /// <summary>One HUD as a small classic window. Returns its height.</summary>
        private float DrawHud(OverlayMod hud, NVec2 position, NVec2 pivot, int id)
        {
            ImGui.SetNextWindowPos(position, ImGuiCond.Always, pivot);
            // HUD look (Settings → Dear ImGui → Overlays): Card, Glass or Minimal.
            int look = _config != null ? Mathf.Clamp(_config.ImGuiHudLook.Value, 0, 3) : 0;
            // A menu skin brings its HUD look along (unless HUDs are Minimal): its own palette.
            ImGuiSkin skin = _config != null && _config.ImGuiOverlayFollow.Value ? ImGuiSkin.For(_config) : null;
            if (skin != null && look != 2) look = 3;
            if (skin == null) skin = ImGuiSkin.Fallback;
            bool primordial = look == 3;
            float strength = _config != null ? Mathf.Clamp(_config.ImGuiHudOpacity.Value, 0.1f, 1f) : 1f;
            float rounding = _config != null ? Mathf.Clamp(_config.ImGuiHudRounding.Value, 0f, 16f) : 8f;
            float bgAlpha = Mathf.Clamp(hud.ImGuiOpacity, 0.15f, 1f) * strength;
            ImGui.SetNextWindowBgAlpha(look == 2 ? 0f : look == 1 ? bgAlpha * 0.6f : bgAlpha);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, primordial ? Mathf.Min(skin.Round, 10f) : rounding);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, look == 2 ? 0f : 1f);
            int hudColors = 0;
            if (primordial)
            {
                Color bg = skin.Frame == SkinFrame.Neverlose ? skin.Side : skin.Bg;
                ImGui.PushStyleColor(ImGuiCol.WindowBg, new NVec4(bg.r, bg.g, bg.b, 1f));
                ImGui.PushStyleColor(ImGuiCol.Border, ImGuiStyleBuilder.V(skin.Frame == SkinFrame.Vgui ? skin.Border : skin.Divider));
                ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(skin.Text));
                hudColors = 3;
            }
            else if (look == 1)
            {
                NVec4 wb = ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg];
                ImGui.PushStyleColor(ImGuiCol.WindowBg, new NVec4(Mathf.Lerp(wb.X, 1f, 0.12f), Mathf.Lerp(wb.Y, 1f, 0.12f), Mathf.Lerp(wb.Z, 1f, 0.12f), wb.W));
                ImGui.PushStyleColor(ImGuiCol.Border, new NVec4(1f, 1f, 1f, 0.22f));
                hudColors = 2;
            }
            ImGui.Begin("##hud" + id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize |
                                      ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav |
                                      ImGuiWindowFlags.NoBringToFrontOnFocus);
            ImGui.SetWindowFontScale(Mathf.Clamp(hud.ImGuiSize, 0.6f, 1.6f));

            // Accent strip + name, like a mini title bar.
            Color accent = HudAccent(hud.ImGuiAccent);
            NVec2 p = ImGui.GetCursorScreenPos();
            float line = ImGui.GetTextLineHeight();
            if (primordial)
            {
                // Primordial: grey title, then a thin accent line across the HUD.
                ImGui.TextUnformatted(hud.Name);
                NVec2 wpos = ImGui.GetWindowPos();
                float lineY = ImGui.GetCursorScreenPos().Y + 1f;
                ImGui.GetWindowDrawList().AddRectFilled(new NVec2(wpos.X + 1f, lineY), new NVec2(wpos.X + ImGui.GetWindowWidth() - 1f, lineY + 1f),
                    ImGuiStyleBuilder.U32(accent));
                ImGui.Dummy(new NVec2(1f, 4f));
            }
            else
            {
                ImGui.GetWindowDrawList().AddRectFilled(p, new NVec2(p.X + 3f, p.Y + line), ImGuiStyleBuilder.U32(accent));
                ImGui.SetCursorScreenPos(new NVec2(p.X + 8f, p.Y));
                ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(accent));
                ImGui.TextUnformatted(hud.Name.ToUpperInvariant());
                ImGui.PopStyleColor();
            }

            RichText(hud.ImGuiText, _host.HudFontBold.NativePtrIsValid() ? _host.HudFontBold : _host.FontBold);

            float gauge = hud.ImGuiGauge;
            if (gauge >= 0f)
            {
                ImGui.PushStyleColor(ImGuiCol.PlotHistogram, ImGuiStyleBuilder.V(accent));
                ImGui.ProgressBar(Mathf.Clamp01(gauge), new NVec2(Mathf.Max(160f, ImGui.GetContentRegionAvail().X), 5f), string.Empty);
                ImGui.PopStyleColor();
            }

            float height = ImGui.GetWindowHeight();
            ImGui.End();
            if (hudColors > 0) ImGui.PopStyleColor(hudColors);
            ImGui.PopStyleVar(2);
            return height;
        }

        /// <summary>One accent for every HUD when set (Dear ImGui → Overlays → HUD accent).</summary>
        private Color HudAccent(Color own)
        {
            string hex = _config != null ? _config.ImGuiHudAccent.Value : null;
            Color parsed;
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out parsed)) return parsed;
            return own;
        }

        /// <summary>
        /// Draws Unity rich text: honours &lt;color=#RRGGBB&gt; and &lt;b&gt;,
        /// ignores the other tags (size, align...). One ImGui line per text line.
        /// </summary>
        internal static void RichText(string text, ImFontPtr bold)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] lines = text.Split('\n');
            var colors = new Stack<NVec4>();
            int boldDepth = 0;

            for (int l = 0; l < lines.Length; l++)
            {
                string lineText = lines[l];
                bool any = false;
                int i = 0;
                while (i < lineText.Length)
                {
                    int tag = lineText.IndexOf('<', i);
                    int end = tag >= 0 ? lineText.IndexOf('>', tag) : -1;
                    string chunk = tag < 0 || end < 0 ? lineText.Substring(i) : lineText.Substring(i, tag - i);
                    if (chunk.Length > 0)
                    {
                        if (any) ImGui.SameLine(0f, 0f);
                        bool pushedColor = colors.Count > 0;
                        if (pushedColor) ImGui.PushStyleColor(ImGuiCol.Text, colors.Peek());
                        bool pushedFont = boldDepth > 0 && bold.NativePtrIsValid();
                        if (pushedFont) ImGui.PushFont(bold);
                        ImGui.TextUnformatted(chunk);
                        if (pushedFont) ImGui.PopFont();
                        if (pushedColor) ImGui.PopStyleColor();
                        any = true;
                    }
                    if (tag < 0 || end < 0) break;

                    string name = lineText.Substring(tag + 1, end - tag - 1).Trim().ToLowerInvariant();
                    if (name.StartsWith("color="))
                    {
                        Color c;
                        string hex = name.Substring(6).Trim('"', '\'');
                        colors.Push(ColorUtility.TryParseHtmlString(hex, out c) ? ImGuiStyleBuilder.V(c) : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
                    }
                    else if (name == "/color")
                    {
                        if (colors.Count > 0) colors.Pop();
                    }
                    else if (name == "b")
                    {
                        boldDepth++;
                    }
                    else if (name == "/b")
                    {
                        boldDepth = Mathf.Max(0, boldDepth - 1);
                    }
                    i = end + 1;
                }
                if (!any) ImGui.TextUnformatted(" ");
            }
        }

        // -----------------------------------------------------------------
        // Notifications
        // -----------------------------------------------------------------
        private void DrawToasts(int width, int height)
        {
            ImGuiToasts.Draw(_toasts, width, height, _host, _config, "ntoast", NonsenseMenuBehaviour.IsVrActive());
        }

        /// <summary>Where the first notification sits: 0 top, 1 middle, 2 lower (default), 3 bottom.</summary>
        internal static float ToastStartY(int spot, int height)
        {
            switch (spot)
            {
                case 0: return 18f;
                case 1: return height * 0.38f;
                case 3: return height - 18f;
                default: return height * 0.6f;
            }
        }
    }

    internal static class ImFontExtensions
    {
        internal static unsafe bool NativePtrIsValid(this ImFontPtr font)
        {
            return font.NativePtr != null;
        }
    }
}
