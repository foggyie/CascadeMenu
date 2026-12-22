using System;
using NonsenseMenu.Menu;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Mod tiles (Settings → Dear ImGui → Layout → Mod tiles): mods as a grid
    /// of compact tiles instead of list rows.
    ///   ┌──────────────────────────┐
    ///   │ ●              [on]  ⋮   │   icon · switch / ▶ run · settings
    ///   │                          │
    ///   │ Mod name             ☆   │   name · favorite star
    ///   └──────────────────────────┘
    /// Clicking the tile body toggles the mod (or runs it). Other rows
    /// (subheaders, sliders…) between runs of mods keep their normal look.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private const float TileMinWidth = 168f;
        private const float TileGap = 10f;

        private bool TilesMode
        {
            get { return _config != null && _config.ImGuiModTiles.Value && !Simple; }
        }

        /// <summary>One page part in tile mode: its title, then rows with mods grouped into grids.</summary>
        private void DrawTilePart(Part part)
        {
            ImGui.PushID(part.Index);
            if (!string.IsNullOrEmpty(part.Title))
            {
                ImGui.Spacing();
                ImGui.PushFont(_host.FontBold);
                ImGui.TextUnformatted(part.Title);
                ImGui.PopFont();
                if (part.From == 0 && !string.IsNullOrEmpty(part.Section.Description)) Tip(part.Section.Description);
                ImGui.Dummy(new NVec2(1f, 2f));
            }

            NonsenseSection section = part.Section;
            int r = part.From;
            while (r < part.To)
            {
                if (section.Rows[r] is NonsenseModRow)
                {
                    int end = r;
                    while (end < part.To && section.Rows[end] is NonsenseModRow) end++;
                    DrawTileGrid(section, r, end);
                    r = end;
                }
                else
                {
                    int end = r;
                    while (end < part.To && !(section.Rows[end] is NonsenseModRow)) end++;
                    DrawRows(section, r, end);
                    r = end;
                }
            }
            ImGui.Dummy(new NVec2(1f, 8f));
            ImGui.PopID();
        }

        private void DrawTileGrid(NonsenseSection section, int from, int to)
        {
            float avail = ImGui.GetContentRegionAvail().X;
            int columns = Mathf.Max(1, Mathf.FloorToInt((avail + TileGap) / (TileMinWidth + TileGap)));
            float width = Mathf.Floor((avail - TileGap * (columns - 1)) / columns);
            float height = Mathf.Round(ImGui.GetFrameHeight() * 2.7f);
            float viewTop = _viewHeight > 0f ? _viewTop : ImGui.GetWindowPos().Y;
            float viewBottom = viewTop + (_viewHeight > 0f ? _viewHeight : ImGui.GetWindowHeight());

            NVec2 origin = ImGui.GetCursorScreenPos();
            int count = to - from;
            int rows = (count + columns - 1) / columns;
            for (int i = 0; i < count; i++)
            {
                int col = i % columns;
                int row = i / columns;
                var min = new NVec2(origin.X + col * (width + TileGap), origin.Y + row * (height + TileGap));
                // Off-screen tiles cost nothing: only visible ones are drawn.
                if (min.Y + height < viewTop - height || min.Y > viewBottom + height) continue;
                ImGui.PushID(from + i);
                try
                {
                    DrawTile((NonsenseModRow)section.Rows[from + i], min, new NVec2(width, height));
                }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Dear ImGui tile \"" + section.Rows[from + i].Title + "\": " + exception.Message);
                }
                ImGui.PopID();
            }

            // Reserve the grid's space in the layout.
            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new NVec2(avail, rows * height + Mathf.Max(0, rows - 1) * TileGap));
            ImGui.Dummy(new NVec2(1f, 4f));
        }

        private void DrawTile(NonsenseModRow mod, NVec2 min, NVec2 size)
        {
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            ImGuiStylePtr style = ImGui.GetStyle();
            var max = new NVec2(min.X + size.X, min.Y + size.Y);
            float rounding = Mathf.Max(6f, style.FrameRounding * 1.4f);
            float pad = 10f;
            float frame = ImGui.GetFrameHeight();

            bool enabled = mod.IsToggle && mod.GetEnabled != null && mod.GetEnabled();
            bool active = mod.GetActive != null && mod.GetActive();
            Color accent = ImGuiStyleBuilder.Accent(_config);

            // Body: the whole tile is one button (toggle / run); the small
            // controls drawn on top take the click when hovered.
            ImGui.SetCursorScreenPos(min);
            ImGui.SetNextItemAllowOverlap();
            bool bodyPressed = ImGui.InvisibleButton("##tile", size);
            bool hovered = ImGui.IsItemHovered();
            string rcId = "##rc_" + mod.Title;
            if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) ImGui.OpenPopup(rcId);
            ModPopup(mod, rcId);
            if (hovered && !string.IsNullOrEmpty(mod.Subtitle))
            {
                string key = mod.GetKeyLabel != null ? mod.GetKeyLabel() : "None";
                Tip(Clean(mod.Title), ModTip(mod, enabled ? (active ? "On (running)" : "On") : "Off", key));
            }

            NVec4 bgv = style.Colors[(int)ImGuiCol.FrameBg];
            Color bg = new Color(bgv.X, bgv.Y, bgv.Z, Mathf.Max(bgv.W, 0.9f));
            if (hovered) bg = Color.Lerp(bg, Color.white, 0.05f);
            if (enabled) bg = Color.Lerp(bg, accent, 0.10f);
            draw.AddRectFilled(min, max, ImGuiStyleBuilder.U32(bg), rounding);
            NVec4 bv = style.Colors[(int)ImGuiCol.Border];
            Color border = enabled ? new Color(accent.r, accent.g, accent.b, 0.55f) : new Color(bv.X, bv.Y, bv.Z, bv.W * 0.6f);
            draw.AddRect(min, max, ImGuiStyleBuilder.U32(border), rounding, ImDrawFlags.None, 1f);

            // Top-left: status dot (accent while on / running).
            float dot = Mathf.Round(frame * 0.32f);
            var dotCenter = new NVec2(min.X + pad + dot, min.Y + pad + frame * 0.5f);
            Color dotColor = enabled || active ? accent : new Color(0.55f, 0.57f, 0.62f, 0.9f);
            draw.AddCircleFilled(dotCenter, dot, ImGuiStyleBuilder.U32(dotColor), 20);
            draw.AddCircle(dotCenter, dot + 2f, ImGuiStyleBuilder.U32(new Color(dotColor.r, dotColor.g, dotColor.b, 0.35f)), 20, 1.5f);

            // Top-right: ⋮ settings, then the switch (toggle) or ▶ (action).
            float right = max.X - pad;
            if (mod.OpenSettings != null)
            {
                float kw = frame * 0.8f;
                right -= kw;
                var kmin = new NVec2(right, min.Y + pad);
                ImGui.SetCursorScreenPos(kmin);
                PushQuietButton();
                if (ImGui.Button("##set", new NVec2(kw, frame))) Run(mod.OpenSettings);
                PopQuietButton();
                // ⋮ drawn as three dots (the glyph is not in the font).
                uint dotsColor = ImGui.GetColorU32(ImGuiCol.TextDisabled);
                float dr = Mathf.Max(1.5f, frame * 0.07f);
                for (int d = -1; d <= 1; d++)
                    draw.AddCircleFilled(new NVec2(kmin.X + kw * 0.5f, kmin.Y + frame * 0.5f + d * dr * 3f), dr, dotsColor, 8);
                Tip("Settings", "Settings and controller bind for " + Clean(mod.Title));
                right -= 4f;
            }
            if (mod.IsToggle)
            {
                right -= SwitchWidth;
                ImGui.SetCursorScreenPos(new NVec2(right, min.Y + pad));
                bool value = enabled;
                if (Switch("##on", ref value) && mod.SetEnabled != null)
                {
                    bool set = value;
                    Run(() => mod.SetEnabled(set));
                }
            }
            else
            {
                float pw = frame * 1.25f;
                right -= pw;
                var pmin = new NVec2(right, min.Y + pad);
                ImGui.SetCursorScreenPos(pmin);
                PushQuietButton();
                if (ImGui.Button("##run", new NVec2(pw, frame))) Run(mod.Activate);
                PopQuietButton();
                // ▶ triangle drawn by hand (crisp at any size).
                float t = frame * 0.22f;
                var c = new NVec2(pmin.X + pw * 0.5f + t * 0.15f, pmin.Y + frame * 0.5f);
                draw.AddTriangleFilled(new NVec2(c.X - t * 0.7f, c.Y - t), new NVec2(c.X - t * 0.7f, c.Y + t), new NVec2(c.X + t, c.Y),
                    ImGuiStyleBuilder.U32(active ? accent : new Color(0.85f, 0.86f, 0.9f, 1f)));
                Tip(Clean(mod.Title), "Run");
            }

            // Bottom-right: favorite star.
            bool starred = Favorites.Contains(mod.Title);
            string star = starred ? "★" : "☆";
            float sw = ButtonWidth(star);
            ImGui.SetCursorScreenPos(new NVec2(max.X - pad - sw, max.Y - pad - frame));
            PushQuietButton();
            if (starred) ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(accent));
            if (ImGui.Button(star + "##star", new NVec2(sw, frame))) Favorites.Toggle(mod.Title);
            if (starred) ImGui.PopStyleColor();
            PopQuietButton();
            Tip(starred ? "Unstar" : "Star", starred ? "Remove from the favorites bar" : "Pin to the favorites bar on top");

            // Bottom-left: the name (bold while on), cut with … to fit.
            string name = Clean(mod.Title);
            float nameRoom = size.X - pad * 2f - sw - 6f;
            ImGui.PushFont(enabled ? _host.FontBold : _host.FontBody);
            name = Fit(name, nameRoom);
            float lineH = ImGui.GetFontSize();
            draw.AddText(new NVec2(min.X + pad, max.Y - pad - (frame + lineH) * 0.5f),
                ImGui.GetColorU32(enabled ? ImGuiCol.Text : ImGuiCol.Text), name);
            ImGui.PopFont();

            if (bodyPressed)
            {
                if (mod.IsToggle && mod.SetEnabled != null)
                {
                    bool set = !enabled;
                    Run(() => mod.SetEnabled(set));
                }
                else if (!mod.IsToggle && mod.Activate != null)
                {
                    Run(mod.Activate);
                }
            }
        }

        /// <summary>Flat, background-less buttons for the tile's small controls.</summary>
        private static void PushQuietButton()
        {
            ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(0f, 0f, 0f, 0f));
            NVec4 hover = ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonHovered];
            hover.W *= 0.6f;
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, hover);
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new NVec2(4f, ImGui.GetStyle().FramePadding.Y));
        }

        private static void PopQuietButton()
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(2);
        }

        /// <summary>Cuts text with "…" so it fits the given width in the current font.</summary>
        private static string Fit(string text, float width)
        {
            if (string.IsNullOrEmpty(text) || ImGui.CalcTextSize(text).X <= width) return text;
            const string ellipsis = "…";
            int length = text.Length;
            while (length > 1 && ImGui.CalcTextSize(text.Substring(0, length) + ellipsis).X > width) length--;
            return text.Substring(0, length) + ellipsis;
        }
    }
}
