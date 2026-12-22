using System.Collections.Generic;
using NonsenseMenu.Menu;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    internal sealed class ImGuiToastItem
    {
        public string Title;
        public string Message;
        public float Time;
    }

    /// <summary>
    /// Dear ImGui notifications in the shared style (Settings → Notifications):
    /// any of 9 spots, Card / Compact / Minimal / Glass, custom colors, size,
    /// duration, icon, timer bar and slide / fade / pop animation.
    /// Used by the overlay layer and by the menu itself.
    /// </summary>
    internal static class ImGuiToasts
    {
        internal static void Add(List<ImGuiToastItem> list, string title, string message)
        {
            list.Add(new ImGuiToastItem { Title = title ?? string.Empty, Message = message ?? string.Empty, Time = Time.unscaledTime });
            while (list.Count > NotifyStyle.Max) list.RemoveAt(0);
        }

        internal static void Draw(List<ImGuiToastItem> list, int width, int height, ImGuiHost host, MenuConfig config, string id,
            bool keepInSight = false)
        {
            if (list.Count == 0) return;
            float now = Time.unscaledTime;
            float life = NotifyStyle.Duration;
            int look = NotifyStyle.Look;
            float scale = NotifyStyle.Scale;
            int column = NotifyStyle.Column;
            int row = NotifyStyle.Row;
            float margin = 18f;

            Color themeBg = ToColor(ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg]);
            themeBg.a = 1f;
            ImGuiSkin skin = config != null && config.ImGuiOverlayFollow.Value ? ImGuiSkin.For(config) : null;
            bool primordial = skin != null;
            if (primordial) themeBg = new Color(skin.Bg.r, skin.Bg.g, skin.Bg.b, 1f);
            Color accent = NotifyStyle.Accent(ImGuiStyleBuilder.Accent(config));
            Color bg = NotifyStyle.Background(themeBg, accent);
            Color text = NotifyStyle.TextOn(bg, ToColor(ImGui.GetStyle().Colors[(int)ImGuiCol.Text]));
            Color dim = new Color(text.r, text.g, text.b, 0.72f);

            // In VR the overlay is held to your face and the lenses cut off its
            // edges: corner and side spots move into a box you can see, like the HUDs.
            float boxX = keepInSight ? 0.5f : 1f, boxY = keepInSight ? 0.62f : 1f;
            float edgeLeft = (width - width * boxX) * 0.5f + margin, edgeRight = width - edgeLeft;
            float edgeTop = (height - height * boxY) * 0.5f + margin, edgeBottom = height - edgeTop;
            float x = column == 0 ? edgeLeft : column == 1 ? width * 0.5f : edgeRight;
            float y = row == 0 ? edgeTop : row == 1 ? height * 0.5f : edgeBottom;
            bool upward = row == 2;
            var pivot = new NVec2(column * 0.5f, upward ? 1f : 0f);
            Vector2 slide = NotifyStyle.SlideFrom;

            // Newest nearest the anchor.
            for (int i = list.Count - 1; i >= 0; i--)
            {
                ImGuiToastItem toast = list[i];
                float age = now - toast.Time;
                if (age > life)
                {
                    list.RemoveAt(i);
                    continue;
                }
                float enter = Mathf.Clamp01(age * 5f);
                float ease = 1f - (1f - enter) * (1f - enter);
                float alpha = Mathf.Clamp01(Mathf.Min(enter * 1.4f, (life - age) * 2.5f));
                var offset = NVec2.Zero;
                float pop = 1f;
                switch (NotifyStyle.Animation)
                {
                    case 0: offset = new NVec2(slide.x * 60f * (1f - ease), -slide.y * 40f * (1f - ease)); break;
                    case 2: pop = Mathf.Lerp(0.85f, 1f, ease); break;
                }

                ImGui.SetNextWindowPos(new NVec2(x + offset.X, y + offset.Y), ImGuiCond.Always, pivot);
                float maxWidth = (look == NotifyStyle.Compact ? 460f : 380f) * scale;
                ImGui.SetNextWindowSizeConstraints(new NVec2(look == NotifyStyle.Compact ? 140f : 240f * scale, 0f), new NVec2(maxWidth, 400f));

                float rounding = look == NotifyStyle.Compact ? 999f : 10f;
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, alpha);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, look == NotifyStyle.Compact ? 14f * scale : rounding);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, look == NotifyStyle.Compact ? new NVec2(14f, 6f) * scale : new NVec2(12f, 10f) * scale);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, look == NotifyStyle.Minimal ? 0f : 1f);
                ImGui.PushStyleColor(ImGuiCol.WindowBg, ImGuiStyleBuilder.V(bg));
                Color border = look == NotifyStyle.Glass ? new Color(1f, 1f, 1f, 0.25f)
                    : primordial ? new Color(41f / 255f, 41f / 255f, 41f / 255f, 1f)
                    : new Color(accent.r, accent.g, accent.b, 0.35f);
                ImGui.PushStyleColor(ImGuiCol.Border, ImGuiStyleBuilder.V(border));
                ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(text));
                ImGui.Begin("##" + id + i, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize |
                                           ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav);
                ImGui.SetWindowFontScale(scale * pop);
                ImDrawListPtr draw = ImGui.GetWindowDrawList();
                NVec2 start = ImGui.GetCursorScreenPos();
                float line = ImGui.GetTextLineHeight();

                if (look == NotifyStyle.Minimal)
                {
                    // Accent bar down the left edge.
                    NVec2 wp = ImGui.GetWindowPos();
                    draw.AddRectFilled(wp, new NVec2(wp.X + 4f, wp.Y + Mathf.Max(line * 2f, 30f)), ImGuiStyleBuilder.U32(accent), 2f);
                }

                float textX = start.X;
                if (NotifyStyle.Icon && look != NotifyStyle.Minimal)
                {
                    float r = look == NotifyStyle.Compact ? line * 0.42f : line * 0.75f;
                    var center = new NVec2(start.X + r, start.Y + (look == NotifyStyle.Compact ? line * 0.5f : r));
                    draw.AddCircleFilled(center, r, ImGuiStyleBuilder.U32(accent), 24);
                    if (look != NotifyStyle.Compact)
                        draw.AddCircleFilled(center, r * 0.32f, ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0.95f)), 12);
                    textX = start.X + r * 2f + 8f;
                    ImGui.SetCursorScreenPos(new NVec2(textX, start.Y));
                }

                if (look == NotifyStyle.Compact)
                {
                    ImGui.PushFont(host.FontBold);
                    ImGui.TextUnformatted(Clean(toast.Title));
                    ImGui.PopFont();
                    if (!string.IsNullOrEmpty(toast.Message))
                    {
                        ImGui.SameLine(0f, 8f);
                        ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(dim));
                        string message = Clean(toast.Message).Replace('\n', ' ');
                        if (message.Length > 70) message = message.Substring(0, 67) + "...";
                        ImGui.TextUnformatted(message);
                        ImGui.PopStyleColor();
                    }
                }
                else
                {
                    ImGui.BeginGroup();
                    ImGui.PushFont(host.FontBold);
                    ImGuiOverlayView.RichText(toast.Title, host.FontBold);
                    ImGui.PopFont();
                    if (!string.IsNullOrEmpty(toast.Message))
                    {
                        ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(dim));
                        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 300f * scale);
                        ImGuiOverlayView.RichText(toast.Message, host.FontBold);
                        ImGui.PopTextWrapPos();
                        ImGui.PopStyleColor();
                    }
                    ImGui.EndGroup();
                }

                if (NotifyStyle.Timer)
                {
                    // Time left, as a thin accent line along the bottom.
                    float left = 1f - age / life;
                    NVec2 wp = ImGui.GetWindowPos();
                    NVec2 ws = ImGui.GetWindowSize();
                    float inset = look == NotifyStyle.Compact ? ws.Y * 0.5f : 8f;
                    float barY = wp.Y + ws.Y - 3f;
                    float barW = (ws.X - inset * 2f) * left;
                    draw.AddRectFilled(new NVec2(wp.X + inset, barY), new NVec2(wp.X + inset + barW, barY + 2f),
                        ImGuiStyleBuilder.U32(new Color(accent.r, accent.g, accent.b, 0.9f)), 1f);
                }

                float h = ImGui.GetWindowHeight();
                ImGui.End();
                ImGui.PopStyleColor(3);
                ImGui.PopStyleVar(4);
                y += upward ? -(h + 6f) : h + 6f;
            }
        }

        private static Color ToColor(NVec4 v)
        {
            return new Color(v.X, v.Y, v.Z, v.W);
        }

        private static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", string.Empty);
        }
    }
}
