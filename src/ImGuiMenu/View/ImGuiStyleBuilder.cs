using NonsenseMenu.Menu;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Builds the ImGui style from Settings → Dear ImGui: corner rounding
    /// (sharp to very round), opacity, and colors that either follow the
    /// Nonsense theme or come from one custom accent color.
    /// Only re-applied when one of those inputs changes.
    /// </summary>
    internal static class ImGuiStyleBuilder
    {
        // Last style key per ImGui context (the menu and the overlay layer each have one).
        private static readonly System.Collections.Generic.Dictionary<System.IntPtr, string> Applied =
            new System.Collections.Generic.Dictionary<System.IntPtr, string>();

        internal static Color Accent(MenuConfig config)
        {
            Color skinAccent;
            if (ImGuiSkin.TryAccent(config, out skinAccent)) return skinAccent;
            if (config != null && config.ImGuiColorMode.Value == 2)
            {
                return new Color(0.82f, 0.82f, 0.85f, 1f); // classic: light grey highlights
            }
            if (config != null && config.ImGuiColorMode.Value == 1)
            {
                Color custom;
                if (ColorUtility.TryParseHtmlString(config.ImGuiAccent.Value, out custom)) return custom;
            }
            NonsenseTheme theme = NonsenseTheme.Active;
            return theme != null ? theme.Accent.Value : new Color(0.49f, 0.36f, 1f, 1f);
        }

        /// <summary>Rounding currently in use (0 = sharp).</summary>
        internal static float Rounding(MenuConfig config)
        {
            if (config == null) return 8f;
            if (config.ImGuiCorners.Value == 1) return 0f;
            return Mathf.Clamp(config.ImGuiRounding.Value, 0f, 16f);
        }

        internal static void Apply(MenuConfig config)
        {
            if (config == null) return;
            NonsenseTheme theme = NonsenseTheme.Active;
            string key = config.ImGuiRounding.Value.ToString("0.0") + "|" + config.ImGuiColorMode.Value + "|" +
                         config.ImGuiAccent.Value + "|" + config.ImGuiOpacity.Value.ToString("0.00") + "|" +
                         (theme != null ? theme.Name + theme.Version : "none") + "|" + config.ImGuiDensity.Value + "|" + config.ImGuiBorders.Value +
                         "|" + config.ImGuiCorners.Value + "|" + config.ImGuiSimple.Value;
            System.IntPtr context = ImGui.GetCurrentContext();
            string last;
            if (Applied.TryGetValue(context, out last) && last == key) return;
            Applied[context] = key;

            ImGuiStylePtr style = ImGui.GetStyle();
            // Smooth edges: anti-aliased lines/shapes and finer curves on rounded corners.
            style.AntiAliasedLines = true;
            style.AntiAliasedLinesUseTex = true;
            style.AntiAliasedFill = true;
            style.CurveTessellationTol = 0.6f;
            style.CircleTessellationMaxError = 0.2f;
            if (config.ImGuiSimple.Value)
            {
                ApplyNormal(style, config);
                ApplyDensity(style, config);
                return;
            }
            if (config.ImGuiColorMode.Value == 2)
            {
                ApplyClassic(style, config);
                ApplyDensity(style, config);
                return;
            }
            float r = Rounding(config);
            style.WindowRounding = r;
            style.ChildRounding = r;
            style.PopupRounding = r;
            style.FrameRounding = r * 0.75f;
            style.GrabRounding = r;
            style.TabRounding = r * 0.75f;
            style.ScrollbarRounding = 12f;
            style.WindowPadding = new NVec2(14f, 12f);
            style.FramePadding = new NVec2(10f, 6f);
            style.ItemSpacing = new NVec2(10f, 8f);
            style.ItemInnerSpacing = new NVec2(8f, 6f);
            style.IndentSpacing = 18f;
            style.ScrollbarSize = 12f;
            style.GrabMinSize = 12f;
            style.WindowBorderSize = 1f;
            style.ChildBorderSize = 1f;
            style.PopupBorderSize = 1f;
            style.FrameBorderSize = 0f;
            style.SeparatorTextBorderSize = 1f;
            style.SeparatorTextPadding = new NVec2(10f, 4f);
            style.WindowTitleAlign = new NVec2(0.5f, 0.5f);

            bool followTheme = config.ImGuiColorMode.Value == 0 && theme != null;
            Color accent = Accent(config);
            Color bg, card, text, dim, field, border, separator, title;
            if (followTheme)
            {
                bg = theme.ContentBg.Value;
                card = theme.SidebarBg.Value;
                text = theme.TextPrimary.Value;
                dim = theme.TextSecondary.Value;
                field = theme.FieldBg.Value;
                border = theme.WindowBorder.Value;
                separator = theme.Separator.Value;
                title = theme.TitlebarBg.Value;
            }
            else
            {
                // Neutral dark base so any accent looks good on it.
                bg = new Color(0.075f, 0.078f, 0.095f, 1f);
                card = new Color(0.11f, 0.115f, 0.14f, 1f);
                text = new Color(0.93f, 0.94f, 0.96f, 1f);
                dim = new Color(0.58f, 0.61f, 0.68f, 1f);
                field = new Color(0.15f, 0.155f, 0.19f, 1f);
                border = Color.Lerp(new Color(0.22f, 0.23f, 0.28f, 1f), accent, 0.25f);
                separator = new Color(0.22f, 0.23f, 0.28f, 1f);
                title = new Color(0.09f, 0.093f, 0.115f, 1f);
            }

            float opacity = Mathf.Clamp(config.ImGuiOpacity.Value, 0.4f, 1f);
            Set(style, ImGuiCol.Text, text);
            Set(style, ImGuiCol.TextDisabled, dim);
            Set(style, ImGuiCol.WindowBg, A(bg, opacity));
            Set(style, ImGuiCol.ChildBg, A(card, Mathf.Min(1f, opacity * 0.9f)));
            Set(style, ImGuiCol.PopupBg, A(bg, 0.98f));
            Set(style, ImGuiCol.Border, A(border, 0.75f));
            Set(style, ImGuiCol.BorderShadow, Color.clear);
            Set(style, ImGuiCol.FrameBg, field);
            Set(style, ImGuiCol.FrameBgHovered, Color.Lerp(field, accent, 0.22f));
            Set(style, ImGuiCol.FrameBgActive, Color.Lerp(field, accent, 0.38f));
            Set(style, ImGuiCol.TitleBg, title);
            Set(style, ImGuiCol.TitleBgActive, title);
            Set(style, ImGuiCol.TitleBgCollapsed, title);
            Set(style, ImGuiCol.MenuBarBg, title);
            Set(style, ImGuiCol.ScrollbarBg, Color.clear);
            Set(style, ImGuiCol.ScrollbarGrab, A(dim, 0.35f));
            Set(style, ImGuiCol.ScrollbarGrabHovered, A(dim, 0.55f));
            Set(style, ImGuiCol.ScrollbarGrabActive, A(accent, 0.8f));
            Set(style, ImGuiCol.CheckMark, accent);
            Set(style, ImGuiCol.SliderGrab, accent);
            Set(style, ImGuiCol.SliderGrabActive, Color.Lerp(accent, Color.white, 0.3f));
            Set(style, ImGuiCol.Button, Color.Lerp(field, accent, 0.12f));
            Set(style, ImGuiCol.ButtonHovered, Color.Lerp(field, accent, 0.55f));
            Set(style, ImGuiCol.ButtonActive, accent);
            Set(style, ImGuiCol.Header, A(accent, 0.24f));
            Set(style, ImGuiCol.HeaderHovered, A(accent, 0.34f));
            Set(style, ImGuiCol.HeaderActive, A(accent, 0.65f));
            Set(style, ImGuiCol.Separator, A(separator, 0.9f));
            Set(style, ImGuiCol.SeparatorHovered, A(accent, 0.7f));
            Set(style, ImGuiCol.SeparatorActive, accent);
            Set(style, ImGuiCol.ResizeGrip, A(accent, 0.20f));
            Set(style, ImGuiCol.ResizeGripHovered, A(accent, 0.55f));
            Set(style, ImGuiCol.ResizeGripActive, accent);
            Set(style, ImGuiCol.Tab, Color.Lerp(field, accent, 0.10f));
            Set(style, ImGuiCol.TabHovered, Color.Lerp(field, accent, 0.55f));
            Set(style, ImGuiCol.TabSelected, accent);
            Set(style, ImGuiCol.TabSelectedOverline, Color.Lerp(accent, Color.white, 0.4f));
            Set(style, ImGuiCol.TextSelectedBg, A(accent, 0.35f));
            Set(style, ImGuiCol.NavCursor, accent);
            Set(style, ImGuiCol.ModalWindowDimBg, new Color(0f, 0f, 0f, 0.45f));
            Set(style, ImGuiCol.TableRowBg, Color.clear);
            Set(style, ImGuiCol.TableRowBgAlt, A(text, 0.03f));
            Set(style, ImGuiCol.PlotHistogram, accent);
            ApplyDensity(style, config);
        }

        /// <summary>
        /// Normal ImGui: Dear ImGui's own dark style, nothing extra. Only the
        /// accent color (where ImGui uses its blue), the rounding and the
        /// window opacity come from Settings; the font from the Font setting.
        /// </summary>
        private static void ApplyNormal(ImGuiStylePtr style, MenuConfig config)
        {
            ImGui.StyleColorsDark();
            Color accent = Accent(config);
            Color light = Color.Lerp(accent, Color.white, 0.25f);
            float r = Rounding(config);
            style.WindowRounding = r;
            style.ChildRounding = r;
            style.PopupRounding = r;
            style.FrameRounding = r;
            style.GrabRounding = r;
            style.TabRounding = r;
            style.ScrollbarRounding = r;
            style.WindowTitleAlign = new NVec2(0.5f, 0.5f);
            style.WindowPadding = new NVec2(8f, 8f);
            style.FramePadding = new NVec2(6f, 4f);
            style.ItemSpacing = new NVec2(8f, 5f);
            style.ItemInnerSpacing = new NVec2(5f, 4f);

            // Every color is ImGui's dark grey tinted toward the accent (red accent =
            // dark maroon window, red-brown buttons and tabs).
            float opacity = Mathf.Clamp(config.ImGuiOpacity.Value, 0.4f, 1f);
            Set(style, ImGuiCol.WindowBg, Tint(0.06f, accent, 0.07f, opacity));
            Set(style, ImGuiCol.ChildBg, new Color(0f, 0f, 0f, 0f));
            Set(style, ImGuiCol.PopupBg, Tint(0.08f, accent, 0.09f, 0.97f));
            Set(style, ImGuiCol.Border, Tint(0.22f, accent, 0.35f, 0.55f));
            Set(style, ImGuiCol.FrameBg, Tint(0.12f, accent, 0.24f, 0.9f));
            Set(style, ImGuiCol.FrameBgHovered, Tint(0.12f, accent, 0.36f, 0.95f));
            Set(style, ImGuiCol.FrameBgActive, Tint(0.12f, accent, 0.46f, 1f));
            Set(style, ImGuiCol.TitleBg, Tint(0.04f, accent, 0.12f, 1f));
            Set(style, ImGuiCol.TitleBgActive, Tint(0.04f, accent, 0.2f, 1f));
            Set(style, ImGuiCol.TitleBgCollapsed, Tint(0.04f, accent, 0.12f, 0.8f));
            Set(style, ImGuiCol.MenuBarBg, Tint(0.08f, accent, 0.12f, 1f));
            Set(style, ImGuiCol.Button, Tint(0.12f, accent, 0.3f, 1f));
            Set(style, ImGuiCol.ButtonHovered, Tint(0.12f, accent, 0.5f, 1f));
            Set(style, ImGuiCol.ButtonActive, Tint(0.12f, accent, 0.7f, 1f));
            Set(style, ImGuiCol.Header, Tint(0.12f, accent, 0.34f, 1f));
            Set(style, ImGuiCol.HeaderHovered, Tint(0.12f, accent, 0.5f, 1f));
            Set(style, ImGuiCol.HeaderActive, Tint(0.12f, accent, 0.65f, 1f));
            Set(style, ImGuiCol.Tab, Tint(0.1f, accent, 0.26f, 1f));
            Set(style, ImGuiCol.TabHovered, Tint(0.1f, accent, 0.5f, 1f));
            Set(style, ImGuiCol.TabSelected, Tint(0.1f, accent, 0.44f, 1f));
            Set(style, ImGuiCol.TabSelectedOverline, light);
            Set(style, ImGuiCol.CheckMark, light);
            Set(style, ImGuiCol.SliderGrab, accent);
            Set(style, ImGuiCol.SliderGrabActive, light);
            Set(style, ImGuiCol.Separator, Tint(0.22f, accent, 0.3f, 0.6f));
            Set(style, ImGuiCol.SeparatorHovered, A(accent, 0.78f));
            Set(style, ImGuiCol.SeparatorActive, accent);
            Set(style, ImGuiCol.ScrollbarBg, new Color(0f, 0f, 0f, 0.15f));
            Set(style, ImGuiCol.ScrollbarGrab, Tint(0.2f, accent, 0.35f, 1f));
            Set(style, ImGuiCol.ScrollbarGrabHovered, Tint(0.2f, accent, 0.5f, 1f));
            Set(style, ImGuiCol.ScrollbarGrabActive, Tint(0.2f, accent, 0.65f, 1f));
            Set(style, ImGuiCol.ResizeGrip, A(accent, 0.20f));
            Set(style, ImGuiCol.ResizeGripHovered, A(accent, 0.67f));
            Set(style, ImGuiCol.ResizeGripActive, A(accent, 0.95f));
            Set(style, ImGuiCol.TextSelectedBg, A(accent, 0.35f));
            Set(style, ImGuiCol.NavCursor, accent);
            Set(style, ImGuiCol.PlotHistogram, accent);
            Set(style, ImGuiCol.Text, new Color(0.9f, 0.88f, 0.88f, 1f));
        }

        /// <summary>A dark grey of <paramref name="grey"/> pulled <paramref name="amount"/> toward the accent.</summary>
        private static Color Tint(float grey, Color accent, float amount, float alpha)
        {
            Color c = Color.Lerp(new Color(grey, grey, grey, 1f), accent, amount);
            c.a = alpha;
            return c;
        }

        /// <summary>Compact / Normal / Comfy spacing, and borders on or off.</summary>
        private static void ApplyDensity(ImGuiStylePtr style, MenuConfig config)
        {
            if (config.ImGuiCorners.Value == 1) style.ScrollbarRounding = 0f;
            int density = Mathf.Clamp(config.ImGuiDensity.Value, 0, 2);
            float f = density == 0 ? 0.65f : density == 2 ? 1.45f : 1f;
            style.WindowPadding = style.WindowPadding * f;
            style.FramePadding = style.FramePadding * f;
            style.ItemSpacing = style.ItemSpacing * f;
            style.ItemInnerSpacing = style.ItemInnerSpacing * f;

            float border = config.ImGuiBorders.Value ? 1f : 0f;
            style.WindowBorderSize = border;
            style.ChildBorderSize = border;
            style.PopupBorderSize = border;
        }

        /// <summary>
        /// Classic Dear ImGui look: neutral greys, compact spacing, small
        /// rounding, a lighter grey for checkmarks and grabs.
        /// </summary>
        private static void ApplyClassic(ImGuiStylePtr style, MenuConfig config)
        {
            float r = Rounding(config);
            style.WindowRounding = r;
            style.ChildRounding = r;
            style.PopupRounding = r;
            style.FrameRounding = r;
            style.GrabRounding = r;
            style.TabRounding = r;
            style.ScrollbarRounding = r * 2f;
            style.WindowPadding = new NVec2(8f, 8f);
            style.FramePadding = new NVec2(6f, 4f);
            style.ItemSpacing = new NVec2(8f, 5f);
            style.ItemInnerSpacing = new NVec2(6f, 4f);
            style.IndentSpacing = 18f;
            style.ScrollbarSize = 14f;
            style.GrabMinSize = 10f;
            style.WindowBorderSize = 1f;
            style.ChildBorderSize = 1f;
            style.PopupBorderSize = 1f;
            style.FrameBorderSize = 0f;
            style.TabBorderSize = 0f;
            style.SeparatorTextBorderSize = 1f;
            style.SeparatorTextPadding = new NVec2(14f, 2f);
            style.WindowTitleAlign = new NVec2(0.5f, 0.5f);

            float opacity = Mathf.Clamp(config.ImGuiOpacity.Value, 0.4f, 1f);
            Color text = new Color(0.92f, 0.92f, 0.93f, 1f);
            Color dim = new Color(0.55f, 0.55f, 0.58f, 1f);
            Color window = new Color(0.10f, 0.10f, 0.11f, 1f);
            Color frame = new Color(0.17f, 0.17f, 0.18f, 1f);
            Color button = new Color(0.20f, 0.20f, 0.215f, 1f);
            Color hover = new Color(0.28f, 0.28f, 0.30f, 1f);
            Color active = new Color(0.36f, 0.36f, 0.39f, 1f);
            Color title = new Color(0.08f, 0.08f, 0.085f, 1f);
            Color titleActive = new Color(0.14f, 0.14f, 0.15f, 1f);
            Color border = new Color(0.33f, 0.33f, 0.36f, 0.65f);
            Color light = new Color(0.82f, 0.82f, 0.85f, 1f);

            Set(style, ImGuiCol.Text, text);
            Set(style, ImGuiCol.TextDisabled, dim);
            Set(style, ImGuiCol.WindowBg, A(window, opacity));
            Set(style, ImGuiCol.ChildBg, Color.clear);
            Set(style, ImGuiCol.PopupBg, A(new Color(0.09f, 0.09f, 0.10f, 1f), 0.98f));
            Set(style, ImGuiCol.Border, border);
            Set(style, ImGuiCol.BorderShadow, Color.clear);
            Set(style, ImGuiCol.FrameBg, frame);
            Set(style, ImGuiCol.FrameBgHovered, hover);
            Set(style, ImGuiCol.FrameBgActive, active);
            Set(style, ImGuiCol.TitleBg, title);
            Set(style, ImGuiCol.TitleBgActive, titleActive);
            Set(style, ImGuiCol.TitleBgCollapsed, title);
            Set(style, ImGuiCol.MenuBarBg, title);
            Set(style, ImGuiCol.ScrollbarBg, A(window, 0.6f));
            Set(style, ImGuiCol.ScrollbarGrab, new Color(0.32f, 0.32f, 0.35f, 1f));
            Set(style, ImGuiCol.ScrollbarGrabHovered, new Color(0.42f, 0.42f, 0.45f, 1f));
            Set(style, ImGuiCol.ScrollbarGrabActive, new Color(0.52f, 0.52f, 0.56f, 1f));
            Set(style, ImGuiCol.CheckMark, light);
            Set(style, ImGuiCol.SliderGrab, new Color(0.55f, 0.55f, 0.59f, 1f));
            Set(style, ImGuiCol.SliderGrabActive, light);
            Set(style, ImGuiCol.Button, button);
            Set(style, ImGuiCol.ButtonHovered, hover);
            Set(style, ImGuiCol.ButtonActive, active);
            Set(style, ImGuiCol.Header, new Color(0.22f, 0.22f, 0.24f, 1f));
            Set(style, ImGuiCol.HeaderHovered, hover);
            Set(style, ImGuiCol.HeaderActive, active);
            Set(style, ImGuiCol.Separator, border);
            Set(style, ImGuiCol.SeparatorHovered, hover);
            Set(style, ImGuiCol.SeparatorActive, active);
            Set(style, ImGuiCol.ResizeGrip, A(hover, 0.4f));
            Set(style, ImGuiCol.ResizeGripHovered, hover);
            Set(style, ImGuiCol.ResizeGripActive, active);
            Set(style, ImGuiCol.Tab, new Color(0.15f, 0.15f, 0.16f, 1f));
            Set(style, ImGuiCol.TabHovered, hover);
            Set(style, ImGuiCol.TabSelected, new Color(0.26f, 0.26f, 0.28f, 1f));
            Set(style, ImGuiCol.TabSelectedOverline, light);
            Set(style, ImGuiCol.TabDimmed, new Color(0.13f, 0.13f, 0.14f, 1f));
            Set(style, ImGuiCol.TabDimmedSelected, new Color(0.22f, 0.22f, 0.24f, 1f));
            Set(style, ImGuiCol.TextSelectedBg, A(hover, 0.8f));
            Set(style, ImGuiCol.NavCursor, light);
            Set(style, ImGuiCol.ModalWindowDimBg, new Color(0f, 0f, 0f, 0.45f));
            Set(style, ImGuiCol.TableRowBg, Color.clear);
            Set(style, ImGuiCol.TableRowBgAlt, A(text, 0.03f));
            Set(style, ImGuiCol.PlotHistogram, light);
        }

        internal static NVec4 V(Color c)
        {
            return new NVec4(c.r, c.g, c.b, c.a);
        }

        internal static uint U32(Color c)
        {
            return ImGui.GetColorU32(V(c));
        }

        private static Color A(Color c, float alpha)
        {
            c.a = alpha;
            return c;
        }

        private static void Set(ImGuiStylePtr style, ImGuiCol col, Color color)
        {
            style.Colors[(int)col] = V(color);
        }
    }
}
