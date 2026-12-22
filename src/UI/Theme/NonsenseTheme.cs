using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;

namespace NonsenseMenu.UI
{
    /// <summary>Every color role the menu can draw.</summary>
    internal enum NonsenseRole
    {
        None = 0,
        TextPrimary,
        TextSecondary,
        TextTertiary,
        WindowBorder,
        SidebarBg,
        ContentBg,
        TitlebarBg,
        TitlebarHairline,
        ViewBg,
        ViewBorder,
        Separator,
        RowHover,
        TabHover,
        Accent,
        AccentSoft,
        SelectionText,
        ToggleOn,
        ToggleOff,
        ToggleKnob,
        SliderTrack,
        SliderFill,
        SliderThumb,
        SliderThumbBorder,
        ButtonPrimaryTop,
        ButtonPrimaryBottom,
        ButtonSecondaryTop,
        ButtonSecondaryBottom,
        ButtonSecondaryHover,
        ButtonPressed,
        ButtonText,
        ButtonSecondaryText,
        FieldBg,
        FieldBorder,
        FieldFocus,
        Scrollbar,
        TrafficClose,
        TrafficMinimize,
        TrafficZoom,
        TrafficGlyph,
        ToastBg,
        ToastBorder,
        IconNormal,
        IconSelected,
        ShadowColor,
        Active,
        ActiveSoft,
        Danger,
        Warning,
        Success,
        TapBadgeBg,
        TapBadgeText,
        ModalDim,
        Pointer,
        PointerShadow,
        AvatarBg,
        HoverTint,
        PrimaryHoverTint,
        KnobShadow,
        ThumbShadow,
        DisabledToggle,
        LiveBadge,
        Count
    }

    /// <summary>
    /// A color plus the role it came from. Theme properties return this instead
    /// of a bare <see cref="Color"/>, which lets the UI factory remember what to
    /// recolor later without rewriting every widget call site.
    /// </summary>
    internal readonly struct NonsenseColor
    {
        public const float FollowRoleAlpha = -1f;

        public readonly Color Value;
        public readonly NonsenseRole Role;
        public readonly float Alpha;

        public NonsenseColor(Color value, NonsenseRole role, float alpha = FollowRoleAlpha)
        {
            Value = value;
            Role = role;
            Alpha = alpha;
        }

        public float r { get { return Value.r; } }
        public float g { get { return Value.g; } }
        public float b { get { return Value.b; } }
        public float a { get { return Alpha >= 0f ? Alpha : Value.a; } }

        public NonsenseColor WithAlpha(float alpha)
        {
            Color value = Value;
            value.a = alpha;
            return new NonsenseColor(value, Role, alpha);
        }

        public static implicit operator Color(NonsenseColor color)
        {
            Color value = color.Value;
            if (color.Alpha >= 0f) value.a = color.Alpha;
            return value;
        }

        public static implicit operator NonsenseColor(Color color)
        {
            return new NonsenseColor(color, NonsenseRole.None);
        }
    }

    internal sealed class NonsenseGraphicBinding
    {
        public Graphic Graphic;
        public NonsenseRole Role;
        public float Alpha = NonsenseColor.FollowRoleAlpha;
    }

    internal sealed class NonsenseGradientBinding
    {
        public NonsenseGradient Gradient;
        public NonsenseRole TopRole;
        public NonsenseRole BottomRole;
        public float TopAlpha = NonsenseColor.FollowRoleAlpha;
        public float BottomAlpha = NonsenseColor.FollowRoleAlpha;
    }

    /// <summary>
    /// The central color table. One palette is derived into every menu role, so
    /// presets and the custom picker only edit the palette.
    /// </summary>
    internal sealed class NonsenseTheme
    {
        public const float WindowWidth = 850f;
        public const float WindowHeight = 530f;
        public const float SidebarWidth = 200f;
        public const float TitlebarHeight = 52f;
        public const float CornerRadius = 10f;

        private readonly Color[] _colors = new Color[(int)NonsenseRole.Count];

        // A single cached list of color bindings. Recoloring never searches the
        // scene; it walks only the graphics the UI factory already registered.
        private static readonly List<NonsenseGraphicBinding> Bindings = new List<NonsenseGraphicBinding>();
        private static readonly List<NonsenseGradientBinding> GradientBindings = new List<NonsenseGradientBinding>();

        public string Name = "Default";
        public bool IsCustom;
        public bool IsDark = true;
        public bool ContrastAdjusted;

        /// <summary>Increments after a theme is applied so live widgets can refresh.</summary>
        public int Version { get; private set; }

        /// <summary>The theme currently built into the menu. Bindings resolve against it.</summary>
        public static NonsenseTheme Active;

        public static Color Hex(string hex, float alpha = 1f)
        {
            Color color;
            if (!ColorUtility.TryParseHtmlString(hex, out color)) color = Color.white;
            color.a = alpha;
            return color;
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        // -----------------------------------------------------------------
        // Role accessors. These keep the existing `theme.TextPrimary` call
        // sites working while carrying the role metadata.
        // -----------------------------------------------------------------
        private NonsenseColor Role(NonsenseRole role)
        {
            return new NonsenseColor(_colors[(int)role], role);
        }

        public NonsenseColor TextPrimary { get { return Role(NonsenseRole.TextPrimary); } }
        public NonsenseColor TextSecondary { get { return Role(NonsenseRole.TextSecondary); } }
        public NonsenseColor TextTertiary { get { return Role(NonsenseRole.TextTertiary); } }
        public NonsenseColor WindowBorder { get { return Role(NonsenseRole.WindowBorder); } }
        public NonsenseColor SidebarBg { get { return Role(NonsenseRole.SidebarBg); } }
        public NonsenseColor ContentBg { get { return Role(NonsenseRole.ContentBg); } }
        public NonsenseColor TitlebarBg { get { return Role(NonsenseRole.TitlebarBg); } }
        public NonsenseColor TitlebarHairline { get { return Role(NonsenseRole.TitlebarHairline); } }
        public NonsenseColor ViewBg { get { return Role(NonsenseRole.ViewBg); } }
        public NonsenseColor ViewBorder { get { return Role(NonsenseRole.ViewBorder); } }
        public NonsenseColor Separator { get { return Role(NonsenseRole.Separator); } }
        public NonsenseColor RowHover { get { return Role(NonsenseRole.RowHover); } }
        public NonsenseColor TabHover { get { return Role(NonsenseRole.TabHover); } }
        public NonsenseColor Accent { get { return Role(NonsenseRole.Accent); } }
        public NonsenseColor AccentSoft { get { return Role(NonsenseRole.AccentSoft); } }
        public NonsenseColor SelectionText { get { return Role(NonsenseRole.SelectionText); } }
        public NonsenseColor ToggleOn { get { return Role(NonsenseRole.ToggleOn); } }
        public NonsenseColor ToggleOff { get { return Role(NonsenseRole.ToggleOff); } }
        public NonsenseColor ToggleKnob { get { return Role(NonsenseRole.ToggleKnob); } }
        public NonsenseColor SliderTrack { get { return Role(NonsenseRole.SliderTrack); } }
        public NonsenseColor SliderFill { get { return Role(NonsenseRole.SliderFill); } }
        public NonsenseColor SliderThumb { get { return Role(NonsenseRole.SliderThumb); } }
        public NonsenseColor SliderThumbBorder { get { return Role(NonsenseRole.SliderThumbBorder); } }
        public NonsenseColor ButtonPrimaryTop { get { return Role(NonsenseRole.ButtonPrimaryTop); } }
        public NonsenseColor ButtonPrimaryBottom { get { return Role(NonsenseRole.ButtonPrimaryBottom); } }
        public NonsenseColor ButtonSecondaryTop { get { return Role(NonsenseRole.ButtonSecondaryTop); } }
        public NonsenseColor ButtonSecondaryBottom { get { return Role(NonsenseRole.ButtonSecondaryBottom); } }
        public NonsenseColor ButtonSecondaryHover { get { return Role(NonsenseRole.ButtonSecondaryHover); } }
        public NonsenseColor ButtonPressed { get { return Role(NonsenseRole.ButtonPressed); } }
        public NonsenseColor ButtonText { get { return Role(NonsenseRole.ButtonText); } }
        public NonsenseColor ButtonSecondaryText { get { return Role(NonsenseRole.ButtonSecondaryText); } }
        public NonsenseColor FieldBg { get { return Role(NonsenseRole.FieldBg); } }
        public NonsenseColor FieldBorder { get { return Role(NonsenseRole.FieldBorder); } }
        public NonsenseColor FieldFocus { get { return Role(NonsenseRole.FieldFocus); } }
        public NonsenseColor Scrollbar { get { return Role(NonsenseRole.Scrollbar); } }
        public NonsenseColor TrafficClose { get { return Role(NonsenseRole.TrafficClose); } }
        public NonsenseColor TrafficMinimize { get { return Role(NonsenseRole.TrafficMinimize); } }
        public NonsenseColor TrafficZoom { get { return Role(NonsenseRole.TrafficZoom); } }
        public NonsenseColor TrafficGlyph { get { return Role(NonsenseRole.TrafficGlyph); } }
        public NonsenseColor ToastBg { get { return Role(NonsenseRole.ToastBg); } }
        public NonsenseColor ToastBorder { get { return Role(NonsenseRole.ToastBorder); } }
        public NonsenseColor IconNormal { get { return Role(NonsenseRole.IconNormal); } }
        public NonsenseColor IconSelected { get { return Role(NonsenseRole.IconSelected); } }
        public NonsenseColor ShadowColor { get { return Role(NonsenseRole.ShadowColor); } }
        public NonsenseColor ActiveColor { get { return Role(NonsenseRole.Active); } }
        public NonsenseColor ActiveSoft { get { return Role(NonsenseRole.ActiveSoft); } }
        public NonsenseColor Danger { get { return Role(NonsenseRole.Danger); } }
        public NonsenseColor Warning { get { return Role(NonsenseRole.Warning); } }
        public NonsenseColor Success { get { return Role(NonsenseRole.Success); } }
        public NonsenseColor TapBadgeBg { get { return Role(NonsenseRole.TapBadgeBg); } }
        public NonsenseColor TapBadgeText { get { return Role(NonsenseRole.TapBadgeText); } }
        public NonsenseColor ModalDim { get { return Role(NonsenseRole.ModalDim); } }
        public NonsenseColor Pointer { get { return Role(NonsenseRole.Pointer); } }
        public NonsenseColor PointerShadow { get { return Role(NonsenseRole.PointerShadow); } }
        public NonsenseColor AvatarBg { get { return Role(NonsenseRole.AvatarBg); } }
        public NonsenseColor HoverTint { get { return Role(NonsenseRole.HoverTint); } }
        public NonsenseColor PrimaryHoverTint { get { return Role(NonsenseRole.PrimaryHoverTint); } }
        public NonsenseColor KnobShadow { get { return Role(NonsenseRole.KnobShadow); } }
        public NonsenseColor ThumbShadow { get { return Role(NonsenseRole.ThumbShadow); } }
        public NonsenseColor DisabledToggle { get { return Role(NonsenseRole.DisabledToggle); } }
        public NonsenseColor LiveBadge { get { return Role(NonsenseRole.LiveBadge); } }

        // Friendly aliases used by the Themes tab. They point at the same roles
        // the menu actually draws with.
        public NonsenseColor Background { get { return ContentBg; } }
        public NonsenseColor Panel { get { return SidebarBg; } }
        public NonsenseColor Header { get { return TitlebarBg; } }
        public NonsenseColor Text { get { return TextPrimary; } }
        public NonsenseColor SecondaryText { get { return TextSecondary; } }
        public NonsenseColor Border { get { return WindowBorder; } }

        // -----------------------------------------------------------------
        // Binding registry
        // -----------------------------------------------------------------

        public static void Bind(Graphic graphic, NonsenseColor color)
        {
            if (graphic == null || color.Role == NonsenseRole.None) return;
            Bind(graphic, color.Role, color.Alpha);
        }

        public static void Bind(Graphic graphic, NonsenseRole role, float alpha = NonsenseColor.FollowRoleAlpha)
        {
            if (graphic == null || role == NonsenseRole.None) return;

            for (int i = 0; i < Bindings.Count; i++)
            {
                NonsenseGraphicBinding existing = Bindings[i];
                if (existing.Graphic == graphic)
                {
                    existing.Role = role;
                    existing.Alpha = alpha;
                    return;
                }
            }

            Bindings.Add(new NonsenseGraphicBinding
            {
                Graphic = graphic,
                Role = role,
                Alpha = alpha
            });
        }

        public static void Bind(NonsenseGradient gradient)
        {
            if (gradient == null) return;

            for (int i = 0; i < GradientBindings.Count; i++)
            {
                if (GradientBindings[i].Gradient == gradient)
                {
                    UpdateGradientBinding(GradientBindings[i], gradient);
                    return;
                }
            }

            var binding = new NonsenseGradientBinding { Gradient = gradient };
            UpdateGradientBinding(binding, gradient);
            GradientBindings.Add(binding);
        }

        private static void UpdateGradientBinding(NonsenseGradientBinding binding, NonsenseGradient gradient)
        {
            binding.TopRole = gradient.Top.Role;
            binding.BottomRole = gradient.Bottom.Role;
            binding.TopAlpha = gradient.Top.Alpha;
            binding.BottomAlpha = gradient.Bottom.Alpha;
        }

        /// <summary>
        /// Applies a role color now and keeps the graphic in the recolor cache,
        /// so a later theme switch repaints it without rebuilding the page.
        /// </summary>
        public static void SetGraphicColor(Graphic graphic, NonsenseColor color)
        {
            if (graphic == null) return;
            graphic.color = color;
            Bind(graphic, color);
        }

        /// <summary>Applies a raw color without registering a role binding.</summary>
        public static void SetGraphicColor(Graphic graphic, Color color)
        {
            if (graphic == null) return;
            graphic.color = color;
        }

        /// <summary>Keeps a binding's alpha in sync when a widget fades a graphic.</summary>
        public static void UpdateAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null) return;
            for (int i = 0; i < Bindings.Count; i++)
            {
                if (Bindings[i].Graphic == graphic)
                {
                    Bindings[i].Alpha = alpha;
                    return;
                }
            }
        }

        // -----------------------------------------------------------------
        // Palette application
        // -----------------------------------------------------------------

        public bool Apply(NonsenseThemePreset preset)
        {
            if (preset == null) preset = NonsenseThemePreset.Default;

            Name = preset.Name;
            IsCustom = string.Equals(Name, "Custom", System.StringComparison.Ordinal);
            IsDark = preset.Dark;
            NonsenseThemePalette p = preset.Palette;

            Color background = p[(int)NonsensePaletteIndex.Background];
            Color panel = p[(int)NonsensePaletteIndex.Panel];
            Color header = p[(int)NonsensePaletteIndex.Header];
            Color button = p[(int)NonsensePaletteIndex.Button];
            Color buttonHover = p[(int)NonsensePaletteIndex.ButtonHover];
            Color buttonPressed = p[(int)NonsensePaletteIndex.ButtonPressed];
            Color toggleOn = p[(int)NonsensePaletteIndex.ToggleOn];
            Color toggleOff = p[(int)NonsensePaletteIndex.ToggleOff];
            Color text = p[(int)NonsensePaletteIndex.Text];
            Color secondary = p[(int)NonsensePaletteIndex.SecondaryText];
            Color accent = p[(int)NonsensePaletteIndex.Accent];
            Color border = p[(int)NonsensePaletteIndex.Border];
            Color active = p[(int)NonsensePaletteIndex.Active];
            Color field = p[(int)NonsensePaletteIndex.Field];
            Color danger = p[(int)NonsensePaletteIndex.Danger];
            Color warning = p[(int)NonsensePaletteIndex.Warning];
            Color success = p[(int)NonsensePaletteIndex.Success];

            float textRatio = ContrastRatio(text, background);
            ContrastAdjusted = textRatio < 3f;
            if (ContrastAdjusted) text = IsLight(background) ? Color.black : Color.white;

            if (ContrastRatio(secondary, background) < 1.8f)
                secondary = IsLight(background) ? Color.black : Color.white;

            Color selection = IsLight(accent) ? Hex("#111111") : Color.white;
            bool dark = IsDark;
            float normalAlpha = dark ? 0.94f : 0.92f;
            float secondaryAlpha = dark ? 0.68f : 0.62f;

            Set(NonsenseRole.TextPrimary, WithAlpha(text, normalAlpha));
            Set(NonsenseRole.TextSecondary, WithAlpha(secondary, secondaryAlpha));
            Set(NonsenseRole.TextTertiary, WithAlpha(text, dark ? 0.40f : 0.38f));

            Set(NonsenseRole.ContentBg, WithAlpha(Darken(background, dark ? 0.04f : 0f), dark ? 0.76f : 0.82f));
            Set(NonsenseRole.SidebarBg, WithAlpha(panel, dark ? 0.62f : 0.72f));
            Set(NonsenseRole.TitlebarBg, WithAlpha(header, dark ? 0.74f : 0.82f));
            Set(NonsenseRole.ViewBg, WithAlpha(dark ? Lighten(panel, 0.05f) : panel, dark ? 0.62f : 0.86f));
            Set(NonsenseRole.WindowBorder, WithAlpha(dark ? Color.white : border, dark ? 0.36f : 0.28f));
            Set(NonsenseRole.TitlebarHairline, dark ? Hex("#FFFFFF", 0.16f) : Hex("#000000", 0.10f));
            Set(NonsenseRole.ViewBorder, WithAlpha(dark ? Color.white : border, dark ? 0.18f : 0.16f));
            Set(NonsenseRole.Separator, WithAlpha(dark ? Color.white : border, dark ? 0.15f : 0.14f));
            Set(NonsenseRole.RowHover, dark ? Hex("#FFFFFF", 0.09f) : WithAlpha(border, 0.06f));
            Set(NonsenseRole.TabHover, dark ? Hex("#FFFFFF", 0.12f) : WithAlpha(border, 0.08f));
            Set(NonsenseRole.HoverTint, dark ? Hex("#FFFFFF", 0.12f) : WithAlpha(border, 0.08f));

            Set(NonsenseRole.Accent, accent);
            Set(NonsenseRole.AccentSoft, toggleOn);
            Set(NonsenseRole.ToggleOn, toggleOn);
            Set(NonsenseRole.ToggleOff, WithAlpha(toggleOff, dark ? 0.60f : 0.09f));
            Set(NonsenseRole.ToggleKnob, Color.white);
            Set(NonsenseRole.SelectionText, selection);
            Set(NonsenseRole.ButtonText, selection);
            Set(NonsenseRole.ButtonSecondaryText, WithAlpha(text, dark ? 0.92f : 0.86f));
            Set(NonsenseRole.IconSelected, selection);

            Set(NonsenseRole.SliderTrack, dark ? Lighten(panel, 0.07f) : WithAlpha(Color.black, 0.09f));
            Set(NonsenseRole.SliderFill, toggleOn);
            Set(NonsenseRole.SliderThumb, Color.white);
            Set(NonsenseRole.SliderThumbBorder, dark ? WithAlpha(Color.black, 0.20f) : WithAlpha(Color.black, 0.06f));

            Set(NonsenseRole.ButtonPrimaryTop, dark ? Lighten(accent, 0.18f) : Lighten(accent, 0.08f));
            Set(NonsenseRole.ButtonPrimaryBottom, dark ? Darken(accent, 0.10f) : accent);
            Set(NonsenseRole.ButtonSecondaryTop, button);
            Set(NonsenseRole.ButtonSecondaryBottom, dark ? Darken(button, 0.03f) : Darken(button, 0.02f));
            Set(NonsenseRole.ButtonSecondaryHover, buttonHover);
            Set(NonsenseRole.ButtonPressed, buttonPressed);

            Set(NonsenseRole.FieldBg, dark ? Hex("#FFFFFF", 0.08f) : WithAlpha(field, 0.04f));
            Set(NonsenseRole.FieldBorder, dark ? Hex("#FFFFFF", 0.20f) : WithAlpha(border, 0.10f));
            Set(NonsenseRole.FieldFocus, accent);
            Set(NonsenseRole.Scrollbar, WithAlpha(border, dark ? 0.26f : 0.28f));

            Set(NonsenseRole.TrafficClose, Hex("#FF5F57"));
            Set(NonsenseRole.TrafficMinimize, Hex("#FEBC2E"));
            Set(NonsenseRole.TrafficZoom, Hex("#28C840"));
            Set(NonsenseRole.TrafficGlyph, Hex("#000000", 0.55f));

            Set(NonsenseRole.ToastBg, WithAlpha(panel, dark ? 0.76f : 0.84f));
            Set(NonsenseRole.ToastBorder, WithAlpha(border, 0.30f));
            Set(NonsenseRole.IconNormal, WithAlpha(text, dark ? 0.55f : 0.50f));
            Set(NonsenseRole.ShadowColor, WithAlpha(Color.black, dark ? 0.55f : 0.35f));

            Set(NonsenseRole.Active, active);
            Set(NonsenseRole.ActiveSoft, WithAlpha(active, 0.16f));
            Set(NonsenseRole.Danger, danger);
            Set(NonsenseRole.Warning, warning);
            Set(NonsenseRole.Success, success);
            Set(NonsenseRole.TapBadgeBg, WithAlpha(warning, 0.22f));
            Set(NonsenseRole.TapBadgeText, Lighten(warning, 0.12f));
            Set(NonsenseRole.ModalDim, Hex("#000000", 0.62f));
            Set(NonsenseRole.Pointer, accent);
            Set(NonsenseRole.PointerShadow, Hex("#000000", 0.62f));
            Set(NonsenseRole.AvatarBg, WithAlpha(border, dark ? 0.11f : 0.08f));
            Set(NonsenseRole.PrimaryHoverTint, Hex("#FFFFFF", 0.14f));
            Set(NonsenseRole.KnobShadow, Hex("#000000", 0.20f));
            Set(NonsenseRole.ThumbShadow, Hex("#000000", 0.18f));
            Set(NonsenseRole.DisabledToggle, dark ? Lighten(panel, 0.12f) : Darken(panel, 0.22f));
            Set(NonsenseRole.LiveBadge, Hex("#000000", 0.56f));

            Version++;
            Active = this;
            RecolorAll();
            return ContrastAdjusted;
        }

        private void Set(NonsenseRole role, Color color)
        {
            _colors[(int)role] = color;
        }

        private Color RoleColor(NonsenseRole role, float alpha)
        {
            Color color = _colors[(int)role];
            if (alpha >= 0f) color.a = alpha;
            return color;
        }

        /// <summary>Repaints only registered graphics, and only when their target changed.</summary>
        public void RecolorAll()
        {
            Active = this;

            for (int i = Bindings.Count - 1; i >= 0; i--)
            {
                NonsenseGraphicBinding binding = Bindings[i];
                if (binding.Graphic == null)
                {
                    Bindings.RemoveAt(i);
                    continue;
                }

                Color target = RoleColor(binding.Role, binding.Alpha);
                if (binding.Graphic.color != target) binding.Graphic.color = target;
            }

            for (int i = GradientBindings.Count - 1; i >= 0; i--)
            {
                NonsenseGradientBinding binding = GradientBindings[i];
                if (binding.Gradient == null)
                {
                    GradientBindings.RemoveAt(i);
                    continue;
                }

                if (binding.TopRole != NonsenseRole.None)
                    binding.Gradient.Top = new NonsenseColor(
                        RoleColor(binding.TopRole, binding.TopAlpha), binding.TopRole, binding.TopAlpha);
                if (binding.BottomRole != NonsenseRole.None)
                    binding.Gradient.Bottom = new NonsenseColor(
                        RoleColor(binding.BottomRole, binding.BottomAlpha), binding.BottomRole, binding.BottomAlpha);

                binding.Gradient.Refresh();
            }
        }

        /// <summary>
        /// Ultra-fast live RGB accent mutation (zero allocations) used when
        /// RGB Rainbow Mode is enabled. Mode 0 = Accent + Glow + Sub-Tab Bar,
        /// Mode 1 = Full Neon (Accent + Borders + Active Dots),
        /// Mode 2 = Subtle (Accent + Glow + Sub-Tab Bar softly tinted).
        /// </summary>
        public void ApplyRgbAccent(Color rgb, int mode)
        {
            rgb.a = 1f;
            Color soft = new Color(rgb.r, rgb.g, rgb.b, 0.90f);
            Color top = Lighten(rgb, 0.14f);
            Color bottom = Darken(rgb, 0.14f);

            _colors[(int)NonsenseRole.Accent] = rgb;
            _colors[(int)NonsenseRole.AccentSoft] = soft;
            _colors[(int)NonsenseRole.Pointer] = rgb;

            if (mode != 2)
            {
                _colors[(int)NonsenseRole.SliderFill] = rgb;
                _colors[(int)NonsenseRole.ToggleOn] = rgb;
                _colors[(int)NonsenseRole.ButtonPrimaryTop] = top;
                _colors[(int)NonsenseRole.ButtonPrimaryBottom] = bottom;
                _colors[(int)NonsenseRole.FieldFocus] = rgb;
            }

            if (mode == 1)
            {
                _colors[(int)NonsenseRole.WindowBorder] = new Color(rgb.r, rgb.g, rgb.b, 0.65f);
                _colors[(int)NonsenseRole.ViewBorder] = new Color(rgb.r, rgb.g, rgb.b, 0.42f);
                _colors[(int)NonsenseRole.Active] = rgb;
                _colors[(int)NonsenseRole.ActiveSoft] = new Color(rgb.r, rgb.g, rgb.b, 0.22f);
            }

            Version++;
            RecolorAll();
        }

        // -----------------------------------------------------------------
        // Config helpers
        // -----------------------------------------------------------------

        /// <summary>
        /// Builds the startup theme from the config. Auto mode picks the theme
        /// whose date range matches today. Returns one theme instance that the
        /// menu keeps and mutates for live edits.
        /// </summary>
        public static NonsenseTheme FromConfig(MenuConfig config)
        {
            var theme = new NonsenseTheme();

            NonsenseThemePalette custom = NonsenseThemePalette.Parse(config.CustomPalette.Value);
            NonsenseThemePreset preset = null;
            bool auto = config.ThemeAuto.Value;

            if (auto)
            {
                preset = NonsenseThemePreset.ForDate(System.DateTime.Now);
                if (preset == null) preset = NonsenseThemePreset.Default;
            }
            else
            {
                string selected = config.ThemePreset.Value;
                if (string.Equals(selected, "Custom", System.StringComparison.OrdinalIgnoreCase) && custom != null)
                {
                    preset = new NonsenseThemePreset("Custom", IsLight(custom[(int)NonsensePaletteIndex.Background]) == false,
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Background]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Panel]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Header]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Button]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.ButtonHover]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.ButtonPressed]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.ToggleOn]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.ToggleOff]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Text]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.SecondaryText]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Accent]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Border]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Active]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Field]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Danger]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Warning]),
                        NonsenseThemePalette.ToHex(custom[(int)NonsensePaletteIndex.Success]));
                }
                else
                {
                    preset = NonsenseThemePreset.Find(selected);
                }
            }

            if (preset == null) preset = NonsenseThemePreset.Default;
            theme.Apply(preset);
            return theme;
        }

        /// <summary>Builds a preset backed by an edited palette.</summary>
        public static NonsenseThemePreset CustomPreset(NonsenseThemePalette palette)
        {
            if (palette == null) palette = NonsenseThemePreset.DefaultPalette.Clone();
            bool dark = !IsLight(palette[(int)NonsensePaletteIndex.Background]);

            return new NonsenseThemePreset("Custom", dark,
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Background]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Panel]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Header]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Button]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.ButtonHover]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.ButtonPressed]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.ToggleOn]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.ToggleOff]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Text]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.SecondaryText]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Accent]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Border]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Active]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Field]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Danger]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Warning]),
                NonsenseThemePalette.ToHex(palette[(int)NonsensePaletteIndex.Success]));
        }

        // -----------------------------------------------------------------
        // Color math
        // -----------------------------------------------------------------

        public static bool IsLight(Color color)
        {
            return Luminance(color) > 0.55f;
        }

        public static float Luminance(Color color)
        {
            return 0.2126f * Channel(color.r) + 0.7152f * Channel(color.g) + 0.0722f * Channel(color.b);
        }

        private static float Channel(float value)
        {
            return value <= 0.03928f ? value / 12.92f : Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);
        }

        public static float ContrastRatio(Color a, Color b)
        {
            float first = Luminance(a);
            float second = Luminance(b);
            float bright = Mathf.Max(first, second);
            float dark = Mathf.Min(first, second);
            return (bright + 0.05f) / (dark + 0.05f);
        }

        public static Color Lighten(Color color, float amount)
        {
            return Color.Lerp(color, Color.white, Mathf.Clamp01(amount));
        }

        public static Color Darken(Color color, float amount)
        {
            return Color.Lerp(color, Color.black, Mathf.Clamp01(amount));
        }
    }
}
