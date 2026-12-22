using System.Collections.Generic;
using TMPro;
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
    /// <summary>
    /// Tabs inside tabs: pages with several sections get a chip bar at the top
    /// ("All" plus one chip per section). The choice is remembered per page and
    /// survives window rebuilds. Also hosts the sidebar icon mapping.
    /// </summary>
    internal sealed partial class NonsenseWindow
    {
        private const int SubTabAll = -1;
        private const int MinSectionsForSubTabs = 3;

        // Static so the selection survives a rebuilt window.
        private static readonly Dictionary<string, int> SubTabState = new Dictionary<string, int>();

        /// <summary>A section's sub-tab name: its shared <see cref="NonsenseSection.Tab"/> or its own title.</summary>
        private static string TabKey(NonsenseSection section, int index)
        {
            if (section == null) return string.Empty;
            return !string.IsNullOrEmpty(section.Tab) ? section.Tab : SubTabLabel(section, index);
        }

        /// <summary>True when section <paramref name="index"/> is the first one of its tab group.</summary>
        private static bool StartsTab(NonsensePage page, int index)
        {
            string key = TabKey(page.Sections[index], index);
            for (int i = 0; i < index; i++)
            {
                if (TabKey(page.Sections[i], i) == key) return false;
            }
            return true;
        }

        /// <summary>Does section <paramref name="index"/> belong to the tab chosen by <paramref name="subTab"/>?</summary>
        private static bool InSubTab(NonsensePage page, int index, int subTab)
        {
            if (subTab == SubTabAll) return true;
            if (subTab < 0 || subTab >= page.Sections.Count) return true;
            return TabKey(page.Sections[index], index) == TabKey(page.Sections[subTab], subTab);
        }

        private static bool UsesSubTabs(NonsensePage page)
        {
            if (page == null || page.Sections.Count < MinSectionsForSubTabs) return false;

            int tabs = 0;
            for (int i = 0; i < page.Sections.Count; i++) if (StartsTab(page, i)) tabs++;
            if (tabs < 2) return false;

            switch (page.Title)
            {
                // Live or dynamic lists read better as one continuous page.
                case "Players":
                case "Room":
                case "Shop":
                case "Cosmetics":
                    return false;
                default:
                    return true;
            }
        }

        private static int GetSubTab(NonsensePage page)
        {
            int index;
            if (!SubTabState.TryGetValue(page.Title, out index))
            {
                // Settings opens on its first tab (Quick) instead of "All", which is everything at once.
                return page.Title == "Settings" && page.Sections.Count > 0 ? 0 : SubTabAll;
            }
            return index >= 0 && index < page.Sections.Count ? index : SubTabAll;
        }

        private void BuildSubTabBar(NonsensePage page, int selected)
        {
            _activeSubTabLine = null;
            _activeSubTabGlow = null;
            bool pillStyle = _config != null && _config.SubTabStyle.Value == 1;
            bool showIcons = _config == null || _config.SubTabShowIcons.Value;

            float maxWidth = _root.sizeDelta.x
                - (_sidebarExpanded ? NonsenseTheme.SidebarWidth : 0f) - 44f;
            bool compact = maxWidth < 500f;

            RectTransform bar = NonsenseUI.Rect("SubTabs", _content);
            var barLayout = bar.gameObject.AddComponent<VerticalLayoutGroup>();
            barLayout.spacing = pillStyle ? 4f : 2f;
            barLayout.padding = pillStyle ? new RectOffset(2, 2, 0, 2) : new RectOffset(2, 2, 0, 4);
            barLayout.childAlignment = TextAnchor.UpperLeft;
            barLayout.childControlWidth = true;
            barLayout.childControlHeight = true;
            barLayout.childForceExpandWidth = true;
            barLayout.childForceExpandHeight = false;

            RectTransform row = null;
            float used = 0f;
            float spacing = pillStyle ? 5f : (compact ? 7f : 12f);
            float charWidth = compact ? 6.2f : 6.9f;

            for (int i = SubTabAll; i < page.Sections.Count; i++)
            {
                // Cards that share a tab get a single chip (the first card's index).
                if (i != SubTabAll && !StartsTab(page, i)) continue;
                string label = i == SubTabAll ? "All" : TabKey(page.Sections[i], i);
                float iconExtra = (!pillStyle && showIcons) ? (compact ? 17f : 20f) : 0f;
                float padExtra = pillStyle ? 24f : (compact ? 12f : 16f);
                float width = padExtra + iconExtra + label.Length * charWidth;

                if (row == null || used + width > maxWidth)
                {
                    row = NewSubTabRow(bar, pillStyle, spacing);
                    used = 0f;
                }

                if (pillStyle)
                {
                    AddSubTabChip(row, page, i, label, width, i == selected);
                }
                else
                {
                    AddSubTabUnderlineItem(row, page, i, label, width, i == selected, showIcons, compact);
                }
                used += width + spacing;
            }

            if (!pillStyle)
            {
                // Sleek full-width baseline divider beneath the underline sub-tab bar
                RectTransform divider = NonsenseUI.Rect("SubTabDivider", bar);
                var divEl = divider.gameObject.AddComponent<LayoutElement>();
                divEl.preferredHeight = 1f;
                divEl.minHeight = 1f;
                Image divImg = NonsenseUI.Solid(divider, Theme.Separator);
                if (divImg != null) divImg.raycastTarget = false;
            }
        }

        private static string SubTabLabel(NonsenseSection section, int index)
        {
            return string.IsNullOrEmpty(section.Title) ? "Section " + (index + 1) : section.Title;
        }

        private static RectTransform NewSubTabRow(RectTransform bar, bool pillStyle, float spacing)
        {
            RectTransform row = NonsenseUI.Rect("ChipRow", bar);
            var rowLayout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = spacing;
            rowLayout.childAlignment = TextAnchor.LowerLeft;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;

            float height = pillStyle ? 24f : 31f;
            var rowElement = row.gameObject.AddComponent<LayoutElement>();
            rowElement.preferredHeight = height;
            rowElement.minHeight = height;
            return row;
        }

        private void AddSubTabUnderlineItem(
            RectTransform row,
            NonsensePage page,
            int index,
            string label,
            float width,
            bool selected,
            bool showIcons,
            bool compact)
        {
            RectTransform item = NonsenseUI.Rect("SubTab_" + label, row);
            var element = item.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = width;
            element.preferredHeight = 31f;
            element.minHeight = 31f;

            // Subtle hover backdrop
            RectTransform hoverRect = NonsenseUI.Rect("Hover", item);
            NonsenseUI.Stretch(hoverRect, 0f, 0f, 1f, 4f);
            Image hoverBg = NonsenseUI.Image(hoverRect, NonsenseSprites.Rounded(6), Theme.TabHover.WithAlpha(0.45f), Image.Type.Sliced);
            if (hoverBg != null)
            {
                hoverBg.raycastTarget = false;
                hoverBg.gameObject.SetActive(false);
            }

            float textLeft = compact ? 5f : 6f;
            Image iconImage = null;
            if (showIcons)
            {
                float iconSize = compact ? 12f : 13.5f;
                RectTransform iconRect = NonsenseUI.Rect("Icon", item);
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
                iconRect.pivot = new Vector2(0f, 0.5f);
                iconRect.anchoredPosition = new Vector2(compact ? 4f : 6f, 1.5f);
                iconRect.sizeDelta = new Vector2(iconSize, iconSize);
                iconImage = NonsenseUI.Image(
                    iconRect,
                    NonsenseIcons.Get(ResolveSubTabIcon(label, index)),
                    selected ? Theme.TextPrimary : Theme.TextSecondary,
                    Image.Type.Simple);
                if (iconImage != null) iconImage.raycastTarget = false;
                textLeft = compact ? 20f : 24f;
            }

            RectTransform labelRect = NonsenseUI.Rect("Label", item);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(textLeft, 4f);
            labelRect.offsetMax = new Vector2(-3f, -1f);
            TMP_Text text = NonsenseUI.Text(
                labelRect,
                label,
                compact ? 10.2f : 11f,
                selected ? Theme.TextPrimary : Theme.TextSecondary,
                TextAlignmentOptions.Left,
                selected);
            if (text != null)
            {
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.raycastTarget = false;
            }

            // Active color underline bar + soft glow mist right above the line
            if (selected)
            {
                Color barColor = ResolveSubTabLineColor();

                RectTransform glowRect = NonsenseUI.Rect("ActiveLineGlow", item);
                glowRect.anchorMin = new Vector2(0f, 0f);
                glowRect.anchorMax = new Vector2(1f, 0f);
                glowRect.pivot = new Vector2(0.5f, 0f);
                glowRect.offsetMin = new Vector2(-4f, 0f);
                glowRect.offsetMax = new Vector2(4f, 15f);
                Image glowImg = NonsenseUI.Image(glowRect, NonsenseSprites.OrbAura(128), new Color(barColor.r, barColor.g, barColor.b, 0.34f), Image.Type.Simple);
                if (glowImg != null)
                {
                    glowImg.raycastTarget = false;
                    _activeSubTabGlow = glowImg;
                }

                RectTransform lineRect = NonsenseUI.Rect("ActiveLine", item);
                lineRect.anchorMin = new Vector2(0f, 0f);
                lineRect.anchorMax = new Vector2(1f, 0f);
                lineRect.pivot = new Vector2(0.5f, 0f);
                lineRect.offsetMin = new Vector2(2f, 0f);
                lineRect.offsetMax = new Vector2(-2f, 2.5f);

                Image lineImg = NonsenseUI.Image(lineRect, NonsenseSprites.Rounded(2), barColor, Image.Type.Sliced);
                if (lineImg != null)
                {
                    lineImg.raycastTarget = false;
                    _activeSubTabLine = lineImg;
                    UpdateSubTabLineColor(true);
                }
            }

            string pageTitle = page.Title;
            Register(item, NonsenseLayerGroup.Content, () =>
            {
                SubTabState[pageTitle] = index;
                RebuildContent();
            }, hover: hovered =>
            {
                if (selected) return;
                if (hoverBg != null) hoverBg.gameObject.SetActive(hovered);
                Color col = hovered ? (Color)Theme.TextPrimary : (Color)Theme.TextSecondary;
                if (text != null) text.color = col;
                if (iconImage != null) iconImage.color = col;
            });
        }

        private Color ResolveSubTabLineColor()
        {
            bool useAccent = _config == null || _config.SubTabLineUseAccent.Value;
            if (useAccent)
            {
                return Theme != null ? (Color)Theme.Accent : new Color(0.20f, 0.60f, 1f, 1f);
            }

            string hex = _config.SubTabLineColor.Value;
            if (!string.IsNullOrEmpty(hex))
            {
                if (!hex.StartsWith("#")) hex = "#" + hex;
                if (ColorUtility.TryParseHtmlString(hex, out Color parsed))
                {
                    parsed.a = 1f;
                    return parsed;
                }
            }
            return new Color(1f, 0.42f, 0.42f, 1f);
        }

        private void UpdateSubTabLineColor(bool force)
        {
            if (_activeSubTabLine == null) return;

            bool useAccent = _config == null || _config.SubTabLineUseAccent.Value;
            string hex = _config != null ? (_config.SubTabLineColor.Value ?? string.Empty) : string.Empty;
            int themeVer = Theme != null ? Theme.Version : -1;

            if (!force &&
                useAccent == _lastSubTabLineUseAccent &&
                themeVer == _lastSubTabLineThemeVer &&
                string.Equals(hex, _lastSubTabLineHex, System.StringComparison.Ordinal))
            {
                return;
            }

            _lastSubTabLineUseAccent = useAccent;
            _lastSubTabLineThemeVer = themeVer;
            _lastSubTabLineHex = hex;
            Color barCol = ResolveSubTabLineColor();
            _activeSubTabLine.color = barCol;
            if (_activeSubTabGlow != null)
            {
                _activeSubTabGlow.color = new Color(barCol.r, barCol.g, barCol.b, 0.34f);
            }
        }

        private static NonsenseIcon ResolveSubTabIcon(string label, int index)
        {
            if (index == SubTabAll) return NonsenseIcon.Layers;
            if (string.IsNullOrEmpty(label)) return NonsenseIcon.Star;

            string key = label.ToLowerInvariant();
            // World tab sections ("lightning" must win over "light").
            if (key.Contains("lightning") || key.Contains("storm"))
                return NonsenseIcon.Bolt;
            if (key.Contains("time") || key.Contains("date"))
                return NonsenseIcon.Refresh;
            if (key.Contains("weather") || key.Contains("fog") || key.Contains("atmos"))
                return NonsenseIcon.Layers;
            if (key.Contains("lighting") || key.Contains("bloom") || key.Contains("lens"))
                return NonsenseIcon.Sparkle;
            if (key.Contains("shader"))
                return NonsenseIcon.Palette;
            if (key.Contains("general"))
                return NonsenseIcon.Gear;
            if (key.Contains("appear") || key.Contains("theme") || key.Contains("color") || key.Contains("preset"))
                return NonsenseIcon.Palette;
            if (key.Contains("backg") || key.Contains("glass") || key.Contains("wall") || key.Contains("image"))
                return NonsenseIcon.Monitor;
            if (key.Contains("orb") || key.Contains("glow") || key.Contains("aura"))
                return NonsenseIcon.Sparkle;
            if (key.Contains("sub-tab") || key.Contains("subtab") || key.Contains("tab"))
                return NonsenseIcon.Sidebar;
            if (key.Contains("place") || key.Contains("move") || key.Contains("flight") || key.Contains("pos"))
                return NonsenseIcon.Move;
            if (key.Contains("notif") || key.Contains("alert"))
                return NonsenseIcon.Bell;
            if (key.Contains("hud") || key.Contains("visual") || key.Contains("esp") || key.Contains("tag") || key.Contains("preview"))
                return NonsenseIcon.Eye;
            if (key.Contains("talk") || key.Contains("voice") || key.Contains("audio") || key.Contains("sound") || key.Contains("music"))
                return NonsenseIcon.Speaker;
            if (key.Contains("player") || key.Contains("rig") || key.Contains("lobby"))
                return NonsenseIcon.Person;
            if (key.Contains("key") || key.Contains("bind") || key.Contains("control") || key.Contains("input"))
                return NonsenseIcon.Keyboard;
            if (key.Contains("debug") || key.Contains("console") || key.Contains("log"))
                return NonsenseIcon.Terminal;
            if (key.Contains("perf") || key.Contains("stat") || key.Contains("fps") || key.Contains("profil") || key.Contains("status"))
                return NonsenseIcon.Chart;
            if (key.Contains("construct") || key.Contains("sandbox") || key.Contains("block") || key.Contains("prop") || key.Contains("build"))
                return NonsenseIcon.Cube;
            if (key.Contains("config") || key.Contains("bepinex") || key.Contains("backup") || key.Contains("file") || key.Contains("manage"))
                return NonsenseIcon.Folder;
            if (key.Contains("window") || key.Contains("desktop") || key.Contains("screen"))
                return NonsenseIcon.Monitor;
            if (key.Contains("fun") || key.Contains("toy") || key.Contains("quick") || key.Contains("game"))
                return NonsenseIcon.Sparkle;
            if (key.Contains("tool") || key.Contains("util") || key.Contains("gun"))
                return NonsenseIcon.Wrench;
            if (key.Contains("module") || key.Contains("slider") || key.Contains("tune"))
                return NonsenseIcon.Sliders;
            if (key.Contains("safe") || key.Contains("guard") || key.Contains("protect"))
                return NonsenseIcon.Shield;
            if (key.Contains("info") || key.Contains("about"))
                return NonsenseIcon.Info;
            return NonsenseIcon.Gear;
        }

        private void AddSubTabChip(RectTransform row, NonsensePage page, int index, string label, float width, bool selected)
        {
            RectTransform chip = NonsenseUI.Rect("Chip_" + label, row);
            var element = chip.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = width;
            element.preferredHeight = 24f;
            element.minHeight = 24f;

            Image background = NonsenseUI.Image(
                chip,
                NonsenseSprites.Rounded(12),
                selected ? Theme.Accent : Theme.FieldBg,
                Image.Type.Sliced);

            RectTransform labelRect = NonsenseUI.Rect("Label", chip);
            NonsenseUI.Stretch(labelRect, 4f, 4f, 0f, 0f);
            TMP_Text text = NonsenseUI.Text(
                labelRect,
                label,
                10.5f,
                selected ? Theme.SelectionText : Theme.TextSecondary,
                TextAlignmentOptions.Center,
                selected);

            string pageTitle = page.Title;
            Register(chip, NonsenseLayerGroup.Content, () =>
            {
                SubTabState[pageTitle] = index;
                RebuildContent();
            }, hover: hovered =>
            {
                if (selected) return;
                background.color = hovered ? (Color)Theme.TabHover : (Color)Theme.FieldBg;
                text.color = hovered ? (Color)Theme.TextPrimary : (Color)Theme.TextSecondary;
            });
        }

        // -----------------------------------------------------------------
        // Chip row (used by the debug console filters)
        // -----------------------------------------------------------------

        private void BuildChipRow(RectTransform card, NonsenseChipRow row, bool last)
        {
            RectTransform root = NonsenseUI.Rect("ChipsRow", card);
            var element = root.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = row.Height;
            element.minHeight = row.Height;

            if (!last)
            {
                RectTransform separator = NonsenseUI.Rect("Separator", root);
                separator.anchorMin = new Vector2(0f, 0f);
                separator.anchorMax = new Vector2(1f, 0f);
                separator.pivot = new Vector2(0.5f, 0f);
                separator.offsetMin = new Vector2(12f, 0f);
                separator.offsetMax = new Vector2(-12f, 1f);
                NonsenseUI.Solid(separator, Theme.Separator);
            }

            RectTransform titleRect = NonsenseUI.TopLeft("Title", root, 12f, 10f, 74f, 18f);
            NonsenseUI.Text(titleRect, row.Title, 11.5f, Theme.TextPrimary, TextAlignmentOptions.Left);

            RectTransform strip = NonsenseUI.Rect("Chips", root);
            strip.anchorMin = Vector2.zero;
            strip.anchorMax = Vector2.one;
            strip.offsetMin = new Vector2(88f, 6f);
            strip.offsetMax = new Vector2(-10f, -6f);
            var stripLayout = strip.gameObject.AddComponent<HorizontalLayoutGroup>();
            stripLayout.spacing = 4f;
            stripLayout.childAlignment = TextAnchor.MiddleLeft;
            stripLayout.childControlWidth = true;
            stripLayout.childControlHeight = true;
            stripLayout.childForceExpandWidth = false;
            stripLayout.childForceExpandHeight = false;

            int count = row.Options.Length;
            var backgrounds = new Image[count];
            var labels = new TMP_Text[count];
            int selected = row.Get != null ? row.Get() : 0;

            System.Action paint = () =>
            {
                for (int i = 0; i < count; i++)
                {
                    bool on = i == selected;
                    NonsenseTheme.Bind(backgrounds[i], on ? Theme.Accent : Theme.FieldBg);
                    NonsenseTheme.Bind(labels[i], on ? Theme.SelectionText : Theme.TextSecondary);
                    backgrounds[i].color = on ? (Color)Theme.Accent : (Color)Theme.FieldBg;
                    labels[i].color = on ? (Color)Theme.SelectionText : (Color)Theme.TextSecondary;
                }
            };

            for (int i = 0; i < count; i++)
            {
                int index = i;
                string text = row.Options[i];
                float width = 18f + text.Length * 6.2f;

                RectTransform chip = NonsenseUI.Rect("Chip_" + text, strip);
                var chipElement = chip.gameObject.AddComponent<LayoutElement>();
                chipElement.preferredWidth = width;
                chipElement.minWidth = width;
                chipElement.preferredHeight = 22f;
                chipElement.minHeight = 22f;

                backgrounds[i] = NonsenseUI.Image(chip, NonsenseSprites.Rounded(11), Theme.FieldBg, Image.Type.Sliced);

                RectTransform labelRect = NonsenseUI.Rect("Label", chip);
                NonsenseUI.Stretch(labelRect, 3f, 3f, 0f, 0f);
                labels[i] = NonsenseUI.Text(labelRect, text, 10f, Theme.TextSecondary, TextAlignmentOptions.Center, true);

                Register(chip, NonsenseLayerGroup.Content, () =>
                {
                    selected = index;
                    if (row.Set != null) row.Set(index);
                    paint();
                }, hover: hovered =>
                {
                    if (index == selected) return;
                    backgrounds[index].color = hovered ? (Color)Theme.TabHover : (Color)Theme.FieldBg;
                    labels[index].color = hovered ? (Color)Theme.TextPrimary : (Color)Theme.TextSecondary;
                });
            }

            paint();
        }

        // -----------------------------------------------------------------
        // Icons
        // -----------------------------------------------------------------

        /// <summary>The sidebar icon for a page; falls back to the icon the page was created with.</summary>
        private static NonsenseIcon PageIcon(NonsensePage page)
        {
            switch (page.Title)
            {
                case "Home": return NonsenseIcon.Home;
                case "Players":
                case "Player": return NonsenseIcon.Person;
                case "Fun":
                case "Game":
                case "Snake": return NonsenseIcon.Gamepad;
                case "Movement":
                case "Flight": return NonsenseIcon.Bolt;
                case "Acrobatics": return NonsenseIcon.Sparkle;
                case "Visual": return NonsenseIcon.Eye;
                case "Overlays": return NonsenseIcon.Layers;
                case "Desktop": return NonsenseIcon.Sidebar;
                case "Cosmetics": return NonsenseIcon.Sparkle;
                case "Shop": return NonsenseIcon.Bag;
                case "Tools": return NonsenseIcon.Wrench;
                case "Gun": return NonsenseIcon.Recenter;
                case "Performance":
                case "Profiler": return NonsenseIcon.Chart;
                case "Notifications": return NonsenseIcon.Bell;
                case "Themes": return NonsenseIcon.Palette;
                case "Utilities": return NonsenseIcon.Folder;
                case "Debug Console": return NonsenseIcon.Terminal;
                case "Settings": return NonsenseIcon.Gear;
                case "About": return NonsenseIcon.Info;
                case "Controls": return NonsenseIcon.Sliders;
                default: return page.Icon;
            }
        }

        private static NonsenseIcon SectionIcon(string sectionName)
        {
            switch (sectionName)
            {
                case "Main": return NonsenseIcon.Home;
                case "Fun": return NonsenseIcon.Gamepad;
                case "Movement": return NonsenseIcon.Bolt;
                case "Visual": return NonsenseIcon.Eye;
                case "Cosmetics": return NonsenseIcon.Sparkle;
                case "Tools": return NonsenseIcon.Wrench;
                case "Debug": return NonsenseIcon.Terminal;
                default: return NonsenseIcon.Gear;
            }
        }
    }
}
