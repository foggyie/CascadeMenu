using System;
using System.Collections.Generic;
using System.Globalization;
using NonsenseMenu.UI;
using UnityEngine;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>What a line looks like in a simple menu (Wave, handheld).</summary>
    internal enum LineKind
    {
        Header,  // a section title, not clickable
        Info,    // "TITLE  value", read only
        On,      // a switch that is on
        Off,     // a switch that is off
        Action,  // a button
        Value,   // a value you step through with &lt; &gt; (slider, dropdown, color...)
        Image    // a live picture (ESP preview), shown beside the menu
    }

    /// <summary>One row of a page, flattened for menus that only draw lines.</summary>
    internal sealed class PageLine
    {
        public string Label;
        public Func<string> Value;
        public LineKind Kind;
        public Func<bool> IsOn;   // live state for On/Off lines
        public Action Click;
        public Action Dec;
        public Action Inc;
        public Func<Texture> Image;   // Image lines

        // Choice lines (dropdowns, radio and chip rows): the full option list,
        // so a menu can show a real dropdown instead of stepping with < >.
        public string[] Options;
        public Func<int> Selected;
        public Action<int> Choose;
        public Action<float> Drag;    // Image lines: drag to turn

        // Text lines (only when PageLines.InlineText is on): the menu types
        // into the field itself instead of opening the full view.
        public Func<string> TextGet;
        public Action<string> TextSet;
        public int TextMax = 64;
        public string Placeholder;

        // Sliders and steppers: the real range, so a menu can draw a track you drag.
        public Func<float> SliderGet;
        public Action<float> SliderSet;
        public float Min, Max;
        public bool Whole;            // steppers: whole numbers only

        // Colour wheels: the real colour, so a menu can show a colour picker.
        public Func<Color> ColorGet;
        public Action<Color> ColorSet;

        public string ValueText
        {
            get
            {
                try { return Value != null ? Value() ?? string.Empty : string.Empty; }
                catch { return string.Empty; }
            }
        }

        public bool On
        {
            get
            {
                try { return IsOn != null && IsOn(); }
                catch { return false; }
            }
        }
    }

    /// <summary>
    /// Turns the same pages the Dear ImGui and macOS menus show into simple
    /// lines, so the Wave and handheld menus have exactly the same tabs,
    /// sub-tabs and settings. Sub-tabs are grouped the same way as in Dear
    /// ImGui (a section's Tab, or its title).
    /// </summary>
    internal static class PageLines
    {
        // Pages that read better as one list (no sub-tabs), same as Dear ImGui.
        private static readonly string[] NoSubTabs = { "Players", "Room", "Shop", "Cosmetics" };

        /// <summary>The merged page of main tab <paramref name="tab"/> (SimpleTabs order).</summary>
        internal static NonsensePage TabPage(List<NonsensePage> pages, int tab)
        {
            if (pages == null || tab < 0 || tab >= SimpleTabs.Tabs.Length) return null;
            string name = SimpleTabs.Tabs[tab].Name;
            return pages.Find(p => p != null && !p.HiddenFromSidebar &&
                                   string.Equals(p.Title, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Opens a page in a bigger window beside the simple menu (set by
        /// NonsenseMenuBehaviour). Used for rows these menus cannot show well:
        /// typing, colour pickers, consoles, pictures and long lists.
        /// </summary>
        internal static Action<NonsensePage> PopOut;

        /// <summary>
        /// Set by menus that have their own keyboard (Fateful) while they build
        /// lines: text fields become editable lines instead of a pop-out.
        /// </summary>
        internal static bool InlineText;

        // More lines than this reads badly in a simple menu.
        private const int TooManyLines = 18;

        private static bool IsBig(NonsenseRow row)
        {
            return (!InlineText && row is NonsenseTextFieldRow) || row is NonsenseColorWheelRow || row is NonsenseSwatchRow ||
                   row is NonsenseConsoleRow || row is NonsensePortraitRow || row is NonsensePreviewRow ||
                   row is NonsenseCosmeticRow;
        }

        private static string GroupOf(NonsenseSection section)
        {
            return !string.IsNullOrEmpty(section.Tab) ? section.Tab : section.Title ?? string.Empty;
        }

        /// <summary>The page's sub-tab names in order; empty when it is one list.</summary>
        internal static List<string> Groups(NonsensePage page)
        {
            var groups = new List<string>();
            if (page == null) return groups;
            foreach (string title in NoSubTabs)
                if (string.Equals(page.Title, title, StringComparison.OrdinalIgnoreCase)) return groups;
            foreach (NonsenseSection section in page.Sections)
            {
                if (section == null || section.Rows.Count == 0) continue;
                string name = GroupOf(section);
                if (!groups.Contains(name)) groups.Add(name);
            }
            if (groups.Count < 2) groups.Clear();
            return groups;
        }

        /// <summary>The lines of one sub-tab (or the whole page when <paramref name="group"/> is null).</summary>
        /// <summary>
        /// <see cref="Build"/> with text fields as editable lines (TextGet / TextSet),
        /// for menus that have their own keyboard to type into them.
        /// </summary>
        internal static void BuildEditable(NonsensePage page, string group, List<PageLine> into)
        {
            bool was = InlineText;
            InlineText = true;
            try { Build(page, group, into); }
            finally { InlineText = was; }
        }

        internal static void Build(NonsensePage page, string group, List<PageLine> into)
        {
            if (page == null) return;
            int sections = 0;
            int rows = 0;
            bool big = false;
            foreach (NonsenseSection section in page.Sections)
            {
                if (section == null || section.Rows.Count == 0) continue;
                if (group != null && GroupOf(section) != group) continue;
                sections++;
                rows += section.Rows.Count;
                foreach (NonsenseRow row in section.Rows) big |= IsBig(row);
            }
            _page = page;
            if (PopOut != null && sections > 0 && (big || rows > TooManyLines))
            {
                NonsensePage target = page;
                into.Add(new PageLine
                {
                    Label = "Open full view", Kind = LineKind.Action,
                    Value = () => "OPEN",
                    Click = () => PopOut(target)
                });
            }
            foreach (NonsenseSection section in page.Sections)
            {
                if (section == null || section.Rows.Count == 0) continue;
                if (group != null && GroupOf(section) != group) continue;
                // A title line when several sections share the view.
                if (sections > 1 || group == null)
                    into.Add(new PageLine { Label = Clean(section.Title), Kind = LineKind.Header });
                foreach (NonsenseRow row in section.Rows) AddRow(row, into);
            }
        }

        private static NonsensePage _page;

        private static Action OpenFull()
        {
            NonsensePage target = _page;
            return PopOut != null && target != null ? () => PopOut(target) : (Action)null;
        }

        // Swatch rows have no "current" color: remember the last pick per row.
        private static readonly Dictionary<NonsenseRow, int> SwatchPick = new Dictionary<NonsenseRow, int>();

        private static void AddRow(NonsenseRow row, List<PageLine> into)
        {
            if (row == null) return;
            string title = Clean(row.Title);
            switch (row)
            {
                case NonsenseSubheaderRow _:
                    into.Add(new PageLine { Label = title, Kind = LineKind.Header });
                    return;

                case NonsenseLabelRow label:
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Info,
                        Value = () => Clean(label.GetValue != null ? label.GetValue() : label.Value)
                    });
                    return;

                case NonsenseHeroRow hero:
                    into.Add(new PageLine { Label = title, Kind = LineKind.Info, Value = () => Clean(hero.Value) });
                    return;

                case NonsenseToggleRow toggle:
                    if (!toggle.Enabled || toggle.Set == null)
                    {
                        into.Add(new PageLine { Label = title, Kind = LineKind.Info, Value = () => toggle.Get != null && toggle.Get() ? "ON" : "OFF" });
                        return;
                    }
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Off,
                        IsOn = () => toggle.Get != null && toggle.Get(),
                        Click = () => toggle.Set(!(toggle.Get != null && toggle.Get()))
                    });
                    return;

                case NonsenseModRow mod:
                    if (mod.IsToggle)
                    {
                        into.Add(new PageLine
                        {
                            Label = title, Kind = LineKind.Off,
                            IsOn = () => mod.GetEnabled != null && mod.GetEnabled(),
                            Click = () => mod.SetEnabled?.Invoke(!(mod.GetEnabled != null && mod.GetEnabled()))
                        });
                    }
                    else
                    {
                        into.Add(new PageLine
                        {
                            Label = title, Kind = LineKind.Action,
                            Value = () => mod.GetActionLabel != null ? Clean(mod.GetActionLabel()) : "RUN",
                            Click = mod.Activate
                        });
                    }
                    return;

                case NonsenseSliderRow slider:
                {
                    float step = Mathf.Max(0.0001f, (slider.Max - slider.Min) / 20f);
                    Func<float> get = () => slider.Get != null ? slider.Get() : slider.Min;
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Value,
                        Value = () => slider.Format != null ? Clean(slider.Format(get())) : get().ToString("0.##", CultureInfo.InvariantCulture),
                        Dec = () => slider.Set?.Invoke(Mathf.Clamp(get() - step, slider.Min, slider.Max)),
                        Inc = () => slider.Set?.Invoke(Mathf.Clamp(get() + step, slider.Min, slider.Max)),
                        Click = () => slider.Set?.Invoke(get() + step > slider.Max + step * 0.5f ? slider.Min : Mathf.Clamp(get() + step, slider.Min, slider.Max)),
                        SliderGet = get,
                        SliderSet = slider.Set != null ? v => slider.Set(Mathf.Clamp(v, slider.Min, slider.Max)) : (Action<float>)null,
                        Min = slider.Min, Max = slider.Max
                    });
                    return;
                }

                case NonsenseStepperRow stepper:
                {
                    Func<int> get = () => stepper.Get != null ? stepper.Get() : stepper.Min;
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Value,
                        Value = () => stepper.Format != null ? Clean(stepper.Format(get())) : get().ToString(CultureInfo.InvariantCulture),
                        Dec = () => stepper.Set?.Invoke(Mathf.Clamp(get() - 1, stepper.Min, stepper.Max)),
                        Inc = () => stepper.Set?.Invoke(Mathf.Clamp(get() + 1, stepper.Min, stepper.Max)),
                        Click = () => stepper.Set?.Invoke(get() >= stepper.Max ? stepper.Min : get() + 1),
                        SliderGet = () => get(),
                        SliderSet = stepper.Set != null ? v => stepper.Set(Mathf.Clamp(Mathf.RoundToInt(v), stepper.Min, stepper.Max)) : (Action<float>)null,
                        Min = stepper.Min, Max = stepper.Max, Whole = true
                    });
                    return;
                }

                case NonsenseDropdownRow dropdown:
                    AddChoice(title, dropdown.Options, dropdown.Get, dropdown.Set, into);
                    return;

                case NonsenseRadioRow radio:
                    AddChoice(title, radio.Options, radio.Get, radio.Set, into);
                    return;

                case NonsenseChipRow chips:
                    AddChoice(title, chips.Options, chips.Get, chips.Set, into);
                    return;

                case NonsenseButtonRow button:
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Action,
                        Value = () => Clean(button.ButtonText),
                        Click = button.Click
                    });
                    return;

                case NonsenseDualButtonRow dual:
                    into.Add(new PageLine { Label = title, Kind = LineKind.Action, Value = () => Clean(dual.PrimaryText), Click = dual.Primary });
                    into.Add(new PageLine { Label = title, Kind = LineKind.Action, Value = () => Clean(dual.SecondaryText), Click = dual.Secondary });
                    return;

                case NonsensePresetRow preset:
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Off,
                        IsOn = () => preset.IsSelected != null && preset.IsSelected(),
                        Click = preset.Apply
                    });
                    return;

                case NonsenseCosmeticRow cosmetic:
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Action,
                        Value = () => cosmetic.Owned ? "WEAR" : "TRY ON",
                        Click = cosmetic.Available ? cosmetic.TryOn : null
                    });
                    return;

                case NonsensePlayerRow player:
                    if (!NonsenseMenu.Mods.Player.PlayerRoster.Contains(player.UserId)) return;
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Action,
                        Value = () => player.IsMuted != null && player.IsMuted() ? "MUTED" : "MUTE",
                        Click = player.ToggleMute
                    });
                    return;

                case NonsenseTextFieldRow field when InlineText:
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Action,
                        Value = () => field.Get != null ? field.Get() ?? string.Empty : string.Empty,
                        TextGet = () => field.Get != null ? field.Get() ?? string.Empty : string.Empty,
                        TextSet = field.Set,
                        TextMax = field.MaxLength,
                        Placeholder = field.Placeholder
                    });
                    return;

                case NonsenseTextFieldRow field:
                    // No keyboard in these menus: clicking opens the full view to type there.
                    into.Add(new PageLine
                    {
                        Label = title, Kind = OpenFull() != null ? LineKind.Action : LineKind.Info,
                        Click = OpenFull(),
                        Value = () =>
                        {
                            string text = field.Get != null ? field.Get() : string.Empty;
                            return string.IsNullOrEmpty(text) ? "-" : Clean(text);
                        }
                    });
                    return;

                case NonsenseSwatchRow swatch:
                {
                    if (swatch.Colors == null || swatch.Colors.Length == 0 || swatch.Pick == null) return;
                    int count = swatch.Colors.Length;
                    Func<int> get = () =>
                    {
                        int i;
                        return SwatchPick.TryGetValue(swatch, out i) ? i : -1;
                    };
                    Action<int> pick = i =>
                    {
                        i = ((i % count) + count) % count;
                        SwatchPick[swatch] = i;
                        swatch.Pick(i);
                    };
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Value,
                        Value = () => get() < 0 ? "PICK" : "#" + ColorUtility.ToHtmlStringRGB(swatch.Colors[get()]),
                        Dec = () => pick(get() - 1),
                        Inc = () => pick(get() + 1),
                        Click = () => pick(get() + 1)
                    });
                    return;
                }

                case NonsenseColorWheelRow wheel:
                {
                    if (wheel.Get == null || wheel.Set == null) return;
                    Action<float> shift = amount =>
                    {
                        Color c = wheel.Get();
                        float h, s, v;
                        Color.RGBToHSV(c, out h, out s, out v);
                        if (s < 0.05f) s = 0.8f;
                        if (v < 0.05f) v = 0.9f;
                        h = Mathf.Repeat(h + amount, 1f);
                        wheel.Set(Color.HSVToRGB(h, s, v));
                    };
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Value,
                        Value = () => "#" + ColorUtility.ToHtmlStringRGB(wheel.Get()),
                        Dec = () => shift(-1f / 24f),
                        Inc = () => shift(1f / 24f),
                        Click = () => shift(1f / 24f),
                        ColorGet = wheel.Get,
                        ColorSet = wheel.Set
                    });
                    return;
                }

                case NonsenseConsoleRow console:
                    into.Add(new PageLine
                    {
                        Label = title, Kind = OpenFull() != null ? LineKind.Action : LineKind.Info,
                        Click = OpenFull(),
                        Value = () =>
                        {
                            string text = console.GetText != null ? console.GetText() ?? string.Empty : string.Empty;
                            int cut = text.TrimEnd().LastIndexOf('\n');
                            return Clean(cut >= 0 ? text.Substring(cut + 1) : text);
                        }
                    });
                    return;

                case NonsenseImageRow image:
                    into.Add(new PageLine
                    {
                        Label = title, Kind = LineKind.Image,
                        Image = () => image.Texture,
                        Drag = image.Drag
                    });
                    return;

                case NonsensePortraitRow _:
                case NonsensePreviewRow _:
                    // Pictures: shown in the full view.
                    if (OpenFull() != null)
                        into.Add(new PageLine { Label = title, Kind = LineKind.Action, Value = () => "VIEW", Click = OpenFull() });
                    return;

                default:
                    if (!string.IsNullOrEmpty(title)) into.Add(new PageLine { Label = title, Kind = LineKind.Info });
                    return;
            }
        }

        private static void AddChoice(string title, string[] options, Func<int> get, Action<int> set, List<PageLine> into)
        {
            if (options == null || options.Length == 0) return;
            int count = options.Length;
            Func<int> index = () => Mathf.Clamp(get != null ? get() : 0, 0, count - 1);
            Action<int> pick = i => set?.Invoke(((i % count) + count) % count);
            into.Add(new PageLine
            {
                Label = title, Kind = LineKind.Value,
                Value = () => Clean(options[index()]),
                Dec = () => pick(index() - 1),
                Inc = () => pick(index() + 1),
                Click = () => pick(index() + 1),
                Options = options,
                Selected = index,
                Choose = i => pick(i)
            });
        }

        /// <summary>Which dropdown a line menu has open (by its label), or null.</summary>
        internal sealed class OpenChoice
        {
            public string Label;
        }

        /// <summary>
        /// Real dropdowns for menus that draw lines: a choice with at least
        /// <paramref name="minOptions"/> options opens when clicked and lists
        /// every option right under it; clicking one picks it and closes the
        /// list. The menu must rebuild its lines after a click.
        /// </summary>
        internal static void ExpandChoices(List<PageLine> source, List<PageLine> into, OpenChoice state, int minOptions = 3)
        {
            into.Clear();
            foreach (PageLine line in source)
            {
                if (line == null) continue;
                if (line.Options == null || line.Options.Length < minOptions || line.Choose == null || state == null)
                {
                    into.Add(line);
                    continue;
                }
                string key = line.Label;
                PageLine src = line;
                bool open = state.Label == key;
                into.Add(new PageLine
                {
                    Label = line.Label, Kind = LineKind.Value, Value = line.Value, Dec = line.Dec, Inc = line.Inc,
                    Options = line.Options, Selected = line.Selected, Choose = line.Choose,
                    Click = () => state.Label = state.Label == key ? null : key
                });
                if (!open) continue;
                for (int k = 0; k < src.Options.Length; k++)
                {
                    int idx = k;
                    into.Add(new PageLine
                    {
                        Label = "      " + Clean(src.Options[k]), Kind = LineKind.Action,
                        Value = () => IsSelected(src, idx) ? "SELECTED" : "PICK",
                        Click = () => { state.Label = null; try { src.Choose(idx); } catch { } }
                    });
                }
            }
        }

        private static bool IsSelected(PageLine line, int index)
        {
            try { return line.Selected != null && line.Selected() == index; }
            catch { return false; }
        }

        /// <summary>Strips rich-text tags and trims.</summary>
        internal static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new System.Text.StringBuilder(text.Length);
            bool tag = false;
            foreach (char c in text)
            {
                if (c == '<') { tag = true; continue; }
                if (c == '>' && tag) { tag = false; continue; }
                if (!tag) sb.Append(c);
            }
            return sb.ToString().Replace('\n', ' ').Trim();
        }
    }
}
