using System;
using System.Collections.Generic;
using UnityEngine;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;

namespace NonsenseMenu.UI
{
    internal sealed class NonsensePage
    {
        public string Title { get; set; }
        public readonly string Subtitle;
        public readonly NonsenseIcon Icon;
        public readonly List<NonsenseSection> Sections = new List<NonsenseSection>();

        /// <summary>Optional identity used to find/replace dynamic pages.</summary>
        public object Tag;

        /// <summary>
        /// Dynamic pages (cosmetic categories, player pages, module settings)
        /// are opened from a button and never get a sidebar tab, so a rebuild
        /// cannot grow the navigation rail.
        /// </summary>
        public bool HiddenFromSidebar;

        public NonsensePage(string title, string subtitle, NonsenseIcon icon)
        {
            Title = title ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            Icon = icon;
        }

        public NonsenseSection Section(string title, string description = null)
        {
            var section = new NonsenseSection(title, description);
            Sections.Add(section);
            return section;
        }
    }

    internal sealed class NonsenseSection
    {
        public readonly string Title;
        public readonly string Description;
        public readonly List<NonsenseRow> Rows = new List<NonsenseRow>();

        /// <summary>
        /// Optional sub-tab name. Sections that share a tab are shown together
        /// as separate stacked cards on that one sub-tab. Null = own tab.
        /// </summary>
        public string Tab;

        public NonsenseSection(string title, string description)
        {
            Title = title ?? string.Empty;
            Description = description ?? string.Empty;
        }

        /// <summary>Puts this card on a shared sub-tab (see <see cref="Tab"/>).</summary>
        public NonsenseSection InTab(string tab)
        {
            Tab = tab;
            return this;
        }

        /// <summary>Small uppercase caption with a divider line, grouping the rows below it.</summary>
        public NonsenseSection Subheader(string title)
        {
            Rows.Add(new NonsenseSubheaderRow(title));
            return this;
        }

        public NonsenseSection Label(string title, string subtitle, string value)
        {
            Rows.Add(new NonsenseLabelRow(title, subtitle, value));
            return this;
        }

        /// <summary>
        /// A label whose value is polled while the page is visible. Used for
        /// live state such as a mod's Active flag, so the panel does not have to
        /// be rebuilt when a keybind changes it.
        /// </summary>
        public NonsenseSection LiveLabel(string title, string subtitle, Func<string> getValue,
            Func<bool> highlight = null)
        {
            Rows.Add(new NonsenseLabelRow(title, subtitle, getValue, highlight));
            return this;
        }

        public NonsenseSection Hero(string title, string subtitle, string value, NonsenseIcon icon = NonsenseIcon.Layers)
        {
            Rows.Add(new NonsenseHeroRow(title, subtitle, value, icon));
            return this;
        }

        public NonsenseSection Toggle(string title, string subtitle, Func<bool> get, Action<bool> set, bool enabled = true, Action openSettings = null)
        {
            Rows.Add(new NonsenseToggleRow(title, subtitle, get, set, enabled, openSettings));
            return this;
        }

        public NonsenseSection Slider(
            string title,
            string subtitle,
            float min,
            float max,
            Func<float> get,
            Action<float> set,
            Func<float, string> format = null)
        {
            Rows.Add(new NonsenseSliderRow(title, subtitle, min, max, get, set, format ?? (value => value.ToString("0.##"))));
            return this;
        }

        public NonsenseSection Button(string title, string subtitle, string buttonText, Action click, bool primary = true)
        {
            Rows.Add(new NonsenseButtonRow(title, subtitle, buttonText, click, primary));
            return this;
        }

        /// <summary>
        /// One live player entry: name, ID, selected highlight, TAP badge and the
        /// per-player action buttons. All state is polled so joins/leaves and
        /// mute changes do not need a full rebuild.
        /// </summary>
        public NonsenseSection Player(NonsensePlayerRow row)
        {
            Rows.Add(row);
            return this;
        }

        /// <summary>Large live 3D portrait of a player, used on their page.</summary>
        public NonsenseSection Portrait(string title, string subtitle, Func<VRRig> getRig, Func<Color> getColor)
        {
            Rows.Add(new NonsensePortraitRow(title, subtitle, getRig, getColor));
            return this;
        }

        /// <summary>One row with two compact actions (shop try-on + cart).</summary>
        public NonsenseSection AddDual(
            string title,
            string subtitle,
            string primaryText,
            string secondaryText,
            Action primary,
            Action secondary,
            bool primaryAccent = true)
        {
            Rows.Add(new NonsenseDualButtonRow(
                title, subtitle, primaryText, secondaryText, primary, secondary, primaryAccent));
            return this;
        }

        /// <summary>
        /// A cosmetic card: icon on the left (with an owned dot), name and
        /// subtitle, plus "Try on" and cart buttons. Used by the Cosmetics tab.
        /// </summary>
        public NonsenseSection Cosmetic(
            string title,
            string subtitle,
            Sprite icon,
            bool owned,
            bool inCart,
            bool available,
            Action tryOn,
            Action cart)
        {
            Rows.Add(new NonsenseCosmeticRow(title, subtitle, icon, owned, inCart, available, tryOn, cart));
            return this;
        }

        public NonsenseSection Stepper(
            string title,
            string subtitle,
            int min,
            int max,
            Func<int> get,
            Action<int> set,
            Func<int, string> format = null)
        {
            Rows.Add(new NonsenseStepperRow(title, subtitle, min, max, get, set, format ?? (value => value.ToString())));
            return this;
        }

        public NonsenseSection Radio(string title, string subtitle, string[] options, Func<int> get, Action<int> set)
        {
            Rows.Add(new NonsenseRadioRow(title, subtitle, options, get, set));
            return this;
        }

        public NonsenseSection Dropdown(string title, string subtitle, string[] options, Func<int> get, Action<int> set)
        {
            Rows.Add(new NonsenseDropdownRow(title, subtitle, options, get, set));
            return this;
        }

        /// <summary>Adds a live scrolling console panel (for the debug log view).</summary>
        public NonsenseSection Console(Func<string> getText)
        {
            Rows.Add(new NonsenseConsoleRow(getText));
            return this;
        }

        /// <summary>A labelled row of pill chips, one of which is selected.</summary>
        public NonsenseSection Chips(string title, string[] options, Func<int> get, Action<int> set)
        {
            Rows.Add(new NonsenseChipRow(title, options, get, set));
            return this;
        }

        /// <summary>
        /// One auto-generated mod row: a live state line, an Enabled toggle and
        /// an optional settings gear. Keybind, press type and Active controls
        /// live on the gear page, not in the row.
        /// </summary>
        public NonsenseSection Mod(
            string title,
            string subtitle,
            Func<bool> getEnabled,
            Action<bool> setEnabled,
            Func<bool> getActive,
            Func<string> getKeyLabel,
            Action rebind,
            Func<string> getPressLabel,
            Action cyclePress,
            Func<string> getActionLabel,
            Action activate,
            bool isToggle,
            Action openSettings = null)
        {
            Rows.Add(new NonsenseModRow(
                title,
                subtitle,
                getEnabled,
                setEnabled,
                getActive,
                getKeyLabel,
                rebind,
                getPressLabel,
                cyclePress,
                getActionLabel,
                activate,
                isToggle,
                openSettings));
            return this;
        }

        /// <summary>Adds one preset theme with a live swatch preview.</summary>
        public NonsenseSection ThemePreset(
            string name,
            string subtitle,
            Color[] swatch,
            Func<bool> selected,
            Action apply)
        {
            Rows.Add(new NonsensePresetRow(name, subtitle, swatch, selected, apply));
            return this;
        }

        /// <summary>One editable line of text (hex color input).</summary>
        public NonsenseSection TextField(
            string title,
            string subtitle,
            string placeholder,
            int maxLength,
            Func<string> get,
            Action<string> set)
        {
            Rows.Add(new NonsenseTextFieldRow(title, subtitle, placeholder, maxLength, get, set));
            return this;
        }

        /// <summary>A row of quick-pick color swatches.</summary>
        public NonsenseSection Swatches(string title, string subtitle, Color[] colors, Action<int> pick)
        {
            Rows.Add(new NonsenseSwatchRow(title, subtitle, colors, pick));
            return this;
        }

        /// <summary>Interactive circular HSV/RGB color wheel with brightness bar.</summary>
        public NonsenseSection ColorWheel(
            string title,
            string subtitle,
            Func<Color> get,
            Action<Color> set,
            Func<string> getRoleLabel = null)
        {
            Rows.Add(new NonsenseColorWheelRow(title, subtitle, get, set, getRoleLabel));
            return this;
        }

        /// <summary>A live preview of the current theme, built from the theme roles.</summary>
        /// <summary>
        /// A live picture (for example the ESP preview camera). <paramref name="getTexture"/>
        /// is called every frame the row is on screen; <paramref name="drag"/> gets the
        /// horizontal drag in pixels where the menu supports dragging.
        /// </summary>
        public NonsenseSection Image(string title, string subtitle, Func<Texture> getTexture, float aspect, Action<float> drag = null)
        {
            Rows.Add(new NonsenseImageRow(title, subtitle, getTexture, aspect, drag));
            return this;
        }

        public NonsenseSection ThemePreview(string title, string subtitle)
        {
            Rows.Add(new NonsensePreviewRow(title, subtitle));
            return this;
        }
    }

    internal abstract class NonsenseRow
    {
        public readonly string Title;
        public readonly string Subtitle;

        protected NonsenseRow(string title, string subtitle)
        {
            Title = title ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
        }

        public abstract float Height { get; }

        public virtual string SearchText
        {
            get { return Title + " " + Subtitle; }
        }
    }

    /// <summary>A caption like "TIME &amp; EXPOSURE" followed by a hairline.</summary>
    internal sealed class NonsenseSubheaderRow : NonsenseRow
    {
        public NonsenseSubheaderRow(string title) : base(title, string.Empty) { }

        public override float Height
        {
            get { return 26f; }
        }
    }

    internal sealed class NonsenseLabelRow : NonsenseRow
    {
        public readonly string Value;

        /// <summary>When set, the rendered value is polled instead of frozen.</summary>
        public readonly Func<string> GetValue;

        /// <summary>Optional emphasis (for example, Active ON) applied to the value.</summary>
        public readonly Func<bool> IsHighlighted;

        public NonsenseLabelRow(string title, string subtitle, string value) : base(title, subtitle)
        {
            Value = value ?? string.Empty;
        }

        public NonsenseLabelRow(string title, string subtitle, Func<string> getValue,
            Func<bool> isHighlighted = null) : base(title, subtitle)
        {
            Value = string.Empty;
            GetValue = getValue;
            IsHighlighted = isHighlighted;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 42f : 50f; }
        }

        public override string SearchText
        {
            get { return base.SearchText + " " + Value; }
        }
    }

    internal sealed class NonsenseHeroRow : NonsenseRow
    {
        public readonly string Value;
        public readonly NonsenseIcon Icon;

        public NonsenseHeroRow(string title, string subtitle, string value, NonsenseIcon icon) : base(title, subtitle)
        {
            Value = value ?? string.Empty;
            Icon = icon;
        }

        public override float Height
        {
            get { return 76f; }
        }
    }

    internal sealed class NonsenseToggleRow : NonsenseRow
    {
        public readonly Func<bool> Get;
        public readonly Action<bool> Set;
        public readonly bool Enabled;

        /// <summary>When set, a small gear button opens this module's settings page.</summary>
        public readonly Action OpenSettings;

        public NonsenseToggleRow(string title, string subtitle, Func<bool> get, Action<bool> set, bool enabled = true, Action openSettings = null) : base(title, subtitle)
        {
            Get = get;
            Set = set;
            Enabled = enabled;
            OpenSettings = openSettings;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 44f : 52f; }
        }
    }

    internal sealed class NonsenseSliderRow : NonsenseRow
    {
        public readonly float Min;
        public readonly float Max;
        public readonly Func<float> Get;
        public readonly Action<float> Set;
        public readonly Func<float, string> Format;

        public NonsenseSliderRow(
            string title,
            string subtitle,
            float min,
            float max,
            Func<float> get,
            Action<float> set,
            Func<float, string> format) : base(title, subtitle)
        {
            Min = min;
            Max = Mathf.Max(min + 0.0001f, max);
            Get = get;
            Set = set;
            Format = format;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 58f : 68f; }
        }
    }

    internal sealed class NonsenseButtonRow : NonsenseRow
    {
        public readonly string ButtonText;
        public readonly Action Click;
        public readonly bool Primary;

        public NonsenseButtonRow(string title, string subtitle, string buttonText, Action click, bool primary) : base(title, subtitle)
        {
            ButtonText = buttonText;
            Click = click;
            Primary = primary;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 46f : 52f; }
        }
    }

    /// <summary>
    /// A row with two compact actions (for example "Try on" + "Cart"). Used by
    /// the cosmetic shop, where a single button would force an extra page per
    /// catalog item.
    /// </summary>
    internal sealed class NonsenseDualButtonRow : NonsenseRow
    {
        public readonly string PrimaryText;
        public readonly string SecondaryText;
        public readonly Action Primary;
        public readonly Action Secondary;
        public readonly bool PrimaryAccent;

        public NonsenseDualButtonRow(
            string title,
            string subtitle,
            string primaryText,
            string secondaryText,
            Action primary,
            Action secondary,
            bool primaryAccent = true) : base(title, subtitle)
        {
            PrimaryText = primaryText ?? string.Empty;
            SecondaryText = secondaryText ?? string.Empty;
            Primary = primary;
            Secondary = secondary;
            PrimaryAccent = primaryAccent;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 46f : 54f; }
        }
    }

    /// <summary>
    /// One cosmetic card row: icon, owned dot, name, subtitle and two actions.
    /// </summary>
    internal sealed class NonsenseCosmeticRow : NonsenseRow
    {
        public readonly Sprite Icon;
        public readonly bool Owned;
        public readonly bool InCart;
        public readonly bool Available;
        public readonly Action TryOn;
        public readonly Action Cart;

        public NonsenseCosmeticRow(
            string title,
            string subtitle,
            Sprite icon,
            bool owned,
            bool inCart,
            bool available,
            Action tryOn,
            Action cart) : base(title, subtitle)
        {
            Icon = icon;
            Owned = owned;
            InCart = inCart;
            Available = available;
            TryOn = tryOn;
            Cart = cart;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 60f : 68f; }
        }
    }

    /// <summary>
    /// A live player entry rendered by <see cref="NonsenseWindow"/>. Every value is
    /// exposed as a delegate so the row reflects mute/selection/tap state without
    /// rebuilding the page.
    /// </summary>
    internal sealed class NonsensePlayerRow : NonsenseRow
    {
        public readonly string UserId;
        public readonly string IdDisplay;
        public readonly Func<bool> IsSelected;
        public readonly Func<bool> IsTapping;
        public readonly Func<bool> IsMuted;
        public readonly Action Open;
        public readonly Action ToggleMute;
        public readonly Action Report;
        public readonly Action CopyId;
        public readonly Action CopyName;

        /// <summary>Live gorilla tint used by the avatar swatch in the list.</summary>
        public readonly Func<Color> GetColor;

        /// <summary>Live rig used by the 3D portrait (null until the rig spawns).</summary>
        public readonly Func<VRRig> GetRig;

        public NonsensePlayerRow(
            string title,
            string subtitle,
            string userId,
            string idDisplay,
            Func<bool> isSelected,
            Func<bool> isTapping,
            Func<bool> isMuted,
            Action open,
            Action toggleMute,
            Action report,
            Action copyId,
            Action copyName,
            Func<Color> getColor = null,
            Func<VRRig> getRig = null) : base(title, subtitle)
        {
            UserId = userId ?? string.Empty;
            IdDisplay = idDisplay ?? string.Empty;
            IsSelected = isSelected;
            IsTapping = isTapping;
            IsMuted = isMuted;
            Open = open;
            ToggleMute = toggleMute;
            Report = report;
            CopyId = copyId;
            CopyName = copyName;
            GetColor = getColor;
            GetRig = getRig;
        }

        public override float Height
        {
            get { return 62f; }
        }

        public override string SearchText
        {
            get { return base.SearchText + " " + IdDisplay; }
        }
    }

    /// <summary>
    /// Large live portrait of one player's actual gorilla, shown at the top of
    /// their page. Rendered by <see cref="NonsenseRigPortrait"/>.
    /// </summary>
    internal sealed class NonsensePortraitRow : NonsenseRow
    {
        public readonly Func<VRRig> GetRig;
        public readonly Func<Color> GetColor;

        public NonsensePortraitRow(
            string title,
            string subtitle,
            Func<VRRig> getRig,
            Func<Color> getColor) : base(title, subtitle)
        {
            GetRig = getRig;
            GetColor = getColor;
        }

        public override float Height
        {
            get { return 156f; }
        }
    }

    internal sealed class NonsenseStepperRow : NonsenseRow
    {
        public readonly int Min;
        public readonly int Max;
        public readonly Func<int> Get;
        public readonly Action<int> Set;
        public readonly Func<int, string> Format;

        public NonsenseStepperRow(
            string title,
            string subtitle,
            int min,
            int max,
            Func<int> get,
            Action<int> set,
            Func<int, string> format) : base(title, subtitle)
        {
            Min = min;
            Max = max;
            Get = get;
            Set = set;
            Format = format;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 46f : 52f; }
        }
    }

    internal sealed class NonsenseRadioRow : NonsenseRow
    {
        public readonly string[] Options;
        public readonly Func<int> Get;
        public readonly Action<int> Set;

        public NonsenseRadioRow(string title, string subtitle, string[] options, Func<int> get, Action<int> set) : base(title, subtitle)
        {
            Options = options ?? new string[0];
            Get = get;
            Set = set;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 50f : 56f; }
        }
    }

    internal sealed class NonsenseDropdownRow : NonsenseRow
    {
        public readonly string[] Options;
        public readonly Func<int> Get;
        public readonly Action<int> Set;

        public NonsenseDropdownRow(string title, string subtitle, string[] options, Func<int> get, Action<int> set) : base(title, subtitle)
        {
            Options = options ?? new string[0];
            Get = get;
            Set = set;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 48f : 54f; }
        }
    }

    /// <summary>
    /// The generated row for one <c>Mod</c>. All live values are polled by
    /// <see cref="NonsenseModView"/>, so pressing a keybind updates the Active
    /// indicator without rebuilding the page.
    /// </summary>
    internal sealed class NonsenseModRow : NonsenseRow
    {
        public readonly Func<bool> GetEnabled;
        public readonly Action<bool> SetEnabled;
        public readonly Func<bool> GetActive;
        public readonly Func<string> GetKeyLabel;
        public readonly Action Rebind;
        public readonly Func<string> GetPressLabel;
        public readonly Action CyclePress;
        public readonly Func<string> GetActionLabel;
        public readonly Action Activate;
        public readonly bool IsToggle;
        public readonly Action OpenSettings;

        public NonsenseModRow(
            string title,
            string subtitle,
            Func<bool> getEnabled,
            Action<bool> setEnabled,
            Func<bool> getActive,
            Func<string> getKeyLabel,
            Action rebind,
            Func<string> getPressLabel,
            Action cyclePress,
            Func<string> getActionLabel,
            Action activate,
            bool isToggle,
            Action openSettings = null) : base(title, subtitle)
        {
            GetEnabled = getEnabled;
            SetEnabled = setEnabled;
            GetActive = getActive;
            GetKeyLabel = getKeyLabel;
            Rebind = rebind;
            GetPressLabel = getPressLabel;
            CyclePress = cyclePress;
            GetActionLabel = getActionLabel;
            Activate = activate;
            IsToggle = isToggle;
            OpenSettings = openSettings;
        }

        public override float Height
        {
            get { return 52f; }
        }

        public override string SearchText
        {
            get
            {
                string key = GetKeyLabel != null ? GetKeyLabel() : string.Empty;
                string press = GetPressLabel != null ? GetPressLabel() : string.Empty;
                return base.SearchText + " keybind " + key + " " + press + " active";
            }
        }
    }

    /// <summary>
    /// One preset theme row. The swatch strip is a miniature of the theme so
    /// picking a season is visual instead of a list of names.
    /// </summary>
    internal sealed class NonsensePresetRow : NonsenseRow
    {
        public readonly Color[] Swatch;
        public readonly Func<bool> IsSelected;
        public readonly Action Apply;

        public NonsensePresetRow(string title, string subtitle, Color[] swatch, Func<bool> selected, Action apply)
            : base(title, subtitle)
        {
            Swatch = swatch ?? new Color[0];
            IsSelected = selected;
            Apply = apply;
        }

        public override float Height
        {
            get { return 54f; }
        }
    }

    /// <summary>A row that edits one short string (the hex color box).</summary>
    internal sealed class NonsenseTextFieldRow : NonsenseRow
    {
        public readonly string Placeholder;
        public readonly int MaxLength;
        public readonly Func<string> Get;
        public readonly Action<string> Set;

        public NonsenseTextFieldRow(
            string title,
            string subtitle,
            string placeholder,
            int maxLength,
            Func<string> get,
            Action<string> set) : base(title, subtitle)
        {
            Placeholder = placeholder ?? string.Empty;
            MaxLength = Mathf.Max(1, maxLength);
            Get = get;
            Set = set;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 48f : 56f; }
        }
    }

    /// <summary>A row of quick-pick color chips used by the custom picker.</summary>
    internal sealed class NonsenseSwatchRow : NonsenseRow
    {
        public readonly Color[] Colors;
        public readonly Action<int> Pick;

        public NonsenseSwatchRow(string title, string subtitle, Color[] colors, Action<int> pick)
            : base(title, subtitle)
        {
            Colors = colors ?? new Color[0];
            Pick = pick;
        }

        public override float Height
        {
            get { return string.IsNullOrEmpty(Subtitle) ? 44f : 52f; }
        }
    }

    /// <summary>Live scrolling text console (debug log output).</summary>
    internal sealed class NonsenseConsoleRow : NonsenseRow
    {
        /// <summary>Called to get the current rich-text log content.</summary>
        public readonly Func<string> GetText;

        public NonsenseConsoleRow(Func<string> getText) : base("Console", string.Empty)
        {
            GetText = getText ?? (() => string.Empty);
        }

        public override float Height { get { return 240f; } }
    }

    /// <summary>A title with a row of pill chips; exactly one chip is selected.</summary>
    internal sealed class NonsenseChipRow : NonsenseRow
    {
        public readonly string[] Options;
        public readonly Func<int> Get;
        public readonly Action<int> Set;

        public NonsenseChipRow(string title, string[] options, Func<int> get, Action<int> set)
            : base(title, string.Empty)
        {
            Options = options ?? new string[0];
            Get = get;
            Set = set;
        }

        public override float Height { get { return 38f; } }
    }

    /// <summary>Interactive circular HSV/RGB color wheel + vertical brightness bar.</summary>
    internal sealed class NonsenseColorWheelRow : NonsenseRow
    {
        public readonly Func<Color> Get;
        public readonly Action<Color> Set;
        public readonly Func<string> GetRoleLabel;

        public NonsenseColorWheelRow(
            string title,
            string subtitle,
            Func<Color> get,
            Action<Color> set,
            Func<string> getRoleLabel = null) : base(title, subtitle)
        {
            Get = get;
            Set = set;
            GetRoleLabel = getRoleLabel;
        }

        public override float Height
        {
            get { return 174f; }
        }
    }

    /// <summary>Live preview of every important color role in the current theme.</summary>
    internal sealed class NonsensePreviewRow : NonsenseRow
    {
        public NonsensePreviewRow(string title, string subtitle) : base(title, subtitle) { }

        public override float Height
        {
            get { return 96f; }
        }
    }

    /// <summary>A live picture row (render texture), e.g. the ESP preview.</summary>
    internal sealed class NonsenseImageRow : NonsenseRow
    {
        public readonly Func<Texture> GetTexture;
        public readonly float Aspect;
        public readonly Action<float> Drag;

        public NonsenseImageRow(string title, string subtitle, Func<Texture> getTexture, float aspect, Action<float> drag)
            : base(title, subtitle)
        {
            GetTexture = getTexture;
            Aspect = aspect > 0.1f ? aspect : 1.333f;
            Drag = drag;
        }

        public Texture Texture
        {
            get
            {
                try { return GetTexture != null ? GetTexture() : null; }
                catch { return null; }
            }
        }

        public override float Height
        {
            get { return 240f; }
        }
    }
}
