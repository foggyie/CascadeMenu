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
    /// Rows and widgets for the skins. Two row layouts:
    ///
    ///   check first (Primordial, Astral, VGUI, Skeet) control right (Neverlose, Panorama)
    ///   [■] Enable                       ⋮ ☆        Enable                     ⋮ ☆ (●  )
    ///   FOV [90]                                    Field of view     ━━━━●──── [ 90 ]
    ///   ━━━━━━━━━━━●──────────                      Target            [ Closest   ⌄ ]
    ///   Target
    ///   [ Closest                ⌄ ]
    ///
    /// The switch, slider and value box take the skin's look (box / pill /
    /// white box / tick, thin / gradient / track / rail / ticks).
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private bool DrawPRow(NonsenseRow row)
        {
            ImGuiSkin k = Sk;
            switch (row)
            {
                case NonsenseToggleRow toggle:
                {
                    bool value = toggle.Get != null && toggle.Get();
                    if (k.ControlRight)
                    {
                        RowLabel(toggle.Title, toggle.Subtitle);
                        float cw = SkinCheckWidth();
                        float dotsW = toggle.OpenSettings != null ? ImGui.GetFrameHeight() * 0.8f + 4f : 0f;
                        RightAlign(cw + dotsW);
                        if (toggle.OpenSettings != null)
                        {
                            PRightDotsInline("##pts", toggle.OpenSettings, dotsW - 4f);
                            ImGui.SameLine(0f, 4f);
                        }
                        if (!toggle.Enabled) ImGui.BeginDisabled();
                        if (PCheck("##pt", ref value) && toggle.Set != null)
                        {
                            bool set = value;
                            Run(() => toggle.Set(set));
                        }
                        if (!toggle.Enabled) ImGui.EndDisabled();
                        return true;
                    }
                    if (!toggle.Enabled) ImGui.BeginDisabled();
                    if (PCheck("##pt", ref value) && toggle.Set != null)
                    {
                        bool set = value;
                        Run(() => toggle.Set(set));
                    }
                    if (!toggle.Enabled) ImGui.EndDisabled();
                    PLabelAfterCheck(toggle.Title, value, toggle.Subtitle);
                    DescriptionColumn(toggle.Subtitle);
                    if (toggle.OpenSettings != null) PRightDots("##pts", toggle.OpenSettings);
                    return true;
                }

                case NonsenseModRow mod:
                {
                    bool starred = Favorites.Contains(mod.Title);
                    if (k.ControlRight)
                    {
                        RowLabel(mod.Title, null);
                        if (mod.IsToggle)
                        {
                            bool enabled = mod.GetEnabled != null && mod.GetEnabled();
                            bool active = mod.GetActive != null && mod.GetActive();
                            string key = mod.GetKeyLabel != null ? mod.GetKeyLabel() : "None";
                            Tip(mod.Title, ModTip(mod, enabled ? (active ? "On (running)" : "On") : "Off", key));
                        }
                        else Tip(mod.Title, mod.Subtitle);
                        PModRight(mod, starred, mod.IsToggle);
                        return true;
                    }
                    if (mod.IsToggle)
                    {
                        bool enabled = mod.GetEnabled != null && mod.GetEnabled();
                        if (PCheck("##pm", ref enabled) && mod.SetEnabled != null)
                        {
                            bool set = enabled;
                            Run(() => mod.SetEnabled(set));
                        }
                        bool active = mod.GetActive != null && mod.GetActive();
                        PLabelAfterCheck(mod.Title, enabled, null);
                        string key = mod.GetKeyLabel != null ? mod.GetKeyLabel() : "None";
                        Tip(mod.Title, ModTip(mod, enabled ? (active ? "On (running)" : "On") : "Off", key));
                        DescriptionColumn(mod.Subtitle);
                    }
                    else
                    {
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextUnformatted(Clean(mod.Title));
                        Tip(mod.Title, mod.Subtitle);
                    }
                    PModRight(mod, starred, false);
                    return true;
                }

                case NonsenseSliderRow slider:
                {
                    float value = slider.Get != null ? slider.Get() : slider.Min;
                    string shown = Clean(slider.Format != null ? slider.Format(value) : value.ToString("0.##"));
                    bool changed;
                    if (k.ControlRight)
                    {
                        // Label left; track + value box on the right.
                        RowLabel(slider.Title, slider.Subtitle);
                        float avail = ImGui.GetContentRegionAvail().X;
                        float boxW = Mathf.Max(ImGui.CalcTextSize(shown).X + 18f, 46f * PScale);
                        float barW = Mathf.Clamp(avail * 0.42f, 80f, 260f * PScale);
                        RightAlign(barW + 8f + boxW);
                        NVec2 start = ImGui.GetCursorScreenPos();
                        changed = SkinSliderBar("##ps", ref value, slider.Min, slider.Max, barW, true);
                        // Back to the row's top so the box lines up with the label (the bar was centered lower).
                        ImGui.SameLine(0f, 8f);
                        ImGui.SetCursorScreenPos(new NVec2(start.X + barW + 8f, start.Y));
                        ValueBox(shown, boxW);
                    }
                    else if (k.Slider == SkinSlider.Skeet)
                    {
                        // Label in line with the check labels; bar below; value at the fill's end.
                        float indent = SkeetIndent();
                        ImGui.Indent(indent);
                        ImGui.TextUnformatted(Clean(slider.Title));
                        Tip(slider.Title, slider.Subtitle);
                        changed = SkinSliderBar("##ps", ref value, slider.Min, slider.Max, Mathf.Max(40f, ImGui.GetContentRegionAvail().X - 12f * PScale), false);
                        SkeetSliderValue(shown, Mathf.Clamp01((value - slider.Min) / Mathf.Max(0.0001f, slider.Max - slider.Min)));
                        ImGui.Unindent(indent);
                    }
                    else if (k.Slider == SkinSlider.Ticks)
                    {
                        // Label above; ticked rail + value box.
                        ImGui.TextUnformatted(Clean(slider.Title));
                        Tip(slider.Title, slider.Subtitle);
                        float boxW = Mathf.Max(ImGui.CalcTextSize(shown).X + 22f, 60f * PScale);
                        float barW = Mathf.Max(40f, ImGui.GetContentRegionAvail().X - boxW - 30f * PScale);
                        changed = SkinSliderBar("##ps", ref value, slider.Min, slider.Max, barW, true);
                        ImGui.SameLine(0f, 30f * PScale);
                        ValueBox(shown, boxW);
                    }
                    else
                    {
                        // Label + value chip, full-width slider below.
                        ImGui.PushFont(_host.FontBold);
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextUnformatted(Clean(slider.Title));
                        ImGui.PopFont();
                        Tip(slider.Title, slider.Subtitle);
                        ImGui.SameLine(0f, 8f);
                        PValueChip(shown);
                        changed = SkinSliderBar("##ps", ref value, slider.Min, slider.Max, ImGui.GetContentRegionAvail().X, false);
                    }
                    if (changed && slider.Set != null)
                    {
                        float set = value;
                        Run(() => slider.Set(set));
                    }
                    return true;
                }

                case NonsenseDropdownRow dropdown:
                {
                    int selected = dropdown.Get != null ? dropdown.Get() : 0;
                    string preview = selected >= 0 && selected < dropdown.Options.Length ? Clean(dropdown.Options[selected]) : "-";
                    if (k.ControlRight || k.Frame == SkinFrame.Vgui)
                    {
                        RowLabel(dropdown.Title, dropdown.Subtitle);
                        float w = Mathf.Clamp(ImGui.GetContentRegionAvail().X * (k.Frame == SkinFrame.Vgui ? 0.68f : 0.46f), 110f, 340f * PScale);
                        RightAlign(w);
                        ImGui.SetNextItemWidth(w);
                    }
                    else if (k.Frame == SkinFrame.Skeet)
                    {
                        float indent = SkeetIndent();
                        ImGui.Indent(indent);
                        ImGui.TextUnformatted(Clean(dropdown.Title));
                        Tip(dropdown.Title, dropdown.Subtitle);
                        ImGui.SetNextItemWidth(Mathf.Max(60f, ImGui.GetContentRegionAvail().X - 12f * PScale));
                        // While the combo is open its popup is ImGui's current window, so
                        // the indent comes off only after EndCombo: unindenting in between
                        // shifted the popup's items left and clipped their first letters.
                        if (ImGui.BeginCombo("##pd", preview))
                        {
                            for (int i = 0; i < dropdown.Options.Length; i++)
                            {
                                int index = i;
                                bool isSelected = i == selected;
                                if (isSelected) ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(SkAccent));
                                if (ImGui.Selectable(Clean(dropdown.Options[i]) + "##" + i, isSelected)) Run(() => dropdown.Set(index));
                                if (isSelected) ImGui.PopStyleColor();
                                if (isSelected) ImGui.SetItemDefaultFocus();
                            }
                            ImGui.EndCombo();
                        }
                        ImGui.Unindent(indent);
                        return true;
                    }
                    else
                    {
                        ImGui.PushFont(_host.FontBold);
                        ImGui.TextUnformatted(Clean(dropdown.Title));
                        ImGui.PopFont();
                        Tip(dropdown.Title, dropdown.Subtitle);
                        ImGui.SetNextItemWidth(-1f);
                    }
                    if (ImGui.BeginCombo("##pd", preview))
                    {
                        for (int i = 0; i < dropdown.Options.Length; i++)
                        {
                            int index = i;
                            bool isSelected = i == selected;
                            if (ImGui.Selectable(Clean(dropdown.Options[i]) + "##" + i, isSelected)) Run(() => dropdown.Set(index));
                            if (isSelected) ImGui.SetItemDefaultFocus();
                        }
                        ImGui.EndCombo();
                    }
                    return true;
                }

                case NonsenseButtonRow button:
                {
                    string text = Clean(string.IsNullOrEmpty(button.ButtonText) ? button.Title : button.ButtonText);
                    bool same = string.Equals(text, Clean(button.Title), StringComparison.OrdinalIgnoreCase);
                    if (!same && k.ControlRight)
                    {
                        RowLabel(button.Title, button.Subtitle);
                        float w = Mathf.Max(ButtonWidth(text), 90f * PScale);
                        RightAlign(w);
                        if (ImGui.Button(text + "##pb", new NVec2(w, 0f))) Run(button.Click);
                        Tip(button.Title, button.Subtitle);
                        return true;
                    }
                    if (k.Frame == SkinFrame.Skeet)
                    {
                        float indent = SkeetIndent();
                        ImGui.Indent(indent);
                        if (!same) ImGui.TextUnformatted(Clean(button.Title));
                        bool clicked = ImGui.Button(text + "##pb", new NVec2(Mathf.Max(60f, ImGui.GetContentRegionAvail().X - 12f * PScale), 0f));
                        Tip(button.Title, button.Subtitle);
                        ImGui.Unindent(indent);
                        if (clicked) Run(button.Click);
                        return true;
                    }
                    if (!same)
                    {
                        ImGui.PushFont(_host.FontBold);
                        ImGui.TextUnformatted(Clean(button.Title));
                        ImGui.PopFont();
                    }
                    if (ImGui.Button(text + "##pb", new NVec2(-1f, 0f))) Run(button.Click);
                    Tip(button.Title, button.Subtitle);
                    return true;
                }

                default:
                    return false;
            }
        }

        /// <summary>Row title on the left (control-right layout).</summary>
        private void RowLabel(string title, string tip)
        {
            ImGui.AlignTextToFramePadding();
            if (Sk.Frame == SkinFrame.Panorama)
            {
                ImGui.TextUnformatted(Clean(title));
            }
            else
            {
                ImGui.PushFont(_host.FontBold);
                ImGui.TextUnformatted(Clean(title));
                ImGui.PopFont();
            }
            if (!string.IsNullOrEmpty(tip)) Tip(title, tip);
        }

        /// <summary>Puts the cursor so <paramref name="total"/> pixels end at the row's right edge.</summary>
        private void RightAlign(float total)
        {
            ImGui.SameLine();
            NVec2 cur = ImGui.GetCursorScreenPos();
            float right = cur.X + ImGui.GetContentRegionAvail().X;
            ImGui.SetCursorScreenPos(new NVec2(Mathf.Max(cur.X + 6f, right - total), cur.Y));
        }

        /// <summary>VGUI: the row's description in a dim second column (wide panels only).</summary>
        private void DescriptionColumn(string text)
        {
            if (Sk.Frame != SkinFrame.Vgui || string.IsNullOrEmpty(text)) return;
            float colX = ImGui.GetWindowPos().X + ImGui.GetWindowWidth() * 0.5f;
            float right = ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X - ImGui.GetFrameHeight() * 2f;
            NVec2 last = ImGui.GetItemRectMax();
            if (last.X + 12f > colX || right - colX < 60f) return;
            ImGui.SameLine();
            ImGui.SetCursorScreenPos(new NVec2(colX, ImGui.GetCursorScreenPos().Y));
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ImGuiStyleBuilder.V(Sk.TextDim), Fit(Clean(FirstSentence(text)), right - colX));
        }

        private static string FirstSentence(string text)
        {
            int dot = text.IndexOfAny(new[] { '.', '(', ';' });
            return dot > 8 ? text.Substring(0, dot).Trim() : text;
        }

        /// <summary>The label to the right of a check box: dim when off, bright (or accent) when on.</summary>
        private void PLabelAfterCheck(string title, bool on, string tip)
        {
            ImGui.SameLine(0f, Sk.Check == SkinCheck.Tick || Sk.Check == SkinCheck.Skeet ? 10f * PScale : 8f);
            ImGui.AlignTextToFramePadding();
            bool bold = Sk.Frame != SkinFrame.Vgui && Sk.Frame != SkinFrame.Skeet;
            if (bold) ImGui.PushFont(_host.FontBold);
            ImGui.TextColored(ImGuiStyleBuilder.V(on ? Sk.TextOn : Sk.LabelOff), Clean(title));
            if (bold) ImGui.PopFont();
            if (!string.IsNullOrEmpty(tip)) Tip(title, tip);
        }

        /// <summary>A small "value box" next to a slider's label.</summary>
        private void PValueChip(string text)
        {
            NVec2 ts = ImGui.CalcTextSize(text);
            float h = ImGui.GetFrameHeight();
            NVec2 p = ImGui.GetCursorScreenPos();
            float ch = ts.Y + 6f;
            var min = new NVec2(p.X, p.Y + (h - ch) * 0.5f);
            var max = new NVec2(min.X + ts.X + 14f, min.Y + ch);
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(min, max, U(Sk.Button), Mathf.Min(4f, Sk.FrameRound + 1f));
            draw.AddText(new NVec2(min.X + 7f, min.Y + 3f), U(Color.Lerp(Sk.TextDim, Sk.Text, 0.4f)), text);
            ImGui.Dummy(new NVec2(max.X - min.X, h));
        }

        /// <summary>A framed box with the value centered (right of a slider).</summary>
        private void ValueBox(string text, float w)
        {
            float h = ImGui.GetFrameHeight();
            NVec2 min = ImGui.GetCursorScreenPos();
            var max = new NVec2(min.X + w, min.Y + h);
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            ImGuiSkin k = Sk;
            float r = k.FrameRound;
            draw.AddRectFilled(min, max, U(k.FrameBg), r);
            if (k.Frame == SkinFrame.Vgui)
            {
                // Sunken bevel.
                draw.AddLine(min, new NVec2(max.X, min.Y), U(k.Edge));
                draw.AddLine(min, new NVec2(min.X, max.Y), U(k.Edge));
                draw.AddLine(new NVec2(min.X, max.Y - 1f), new NVec2(max.X, max.Y - 1f), U(k.Border));
                draw.AddLine(new NVec2(max.X - 1f, min.Y), new NVec2(max.X - 1f, max.Y), U(k.Border));
            }
            else draw.AddRect(min, max, U(k.Border), r);
            string shown = Fit(text, w - 6f);
            NVec2 ts = ImGui.CalcTextSize(shown);
            draw.AddText(new NVec2(min.X + (w - ts.X) * 0.5f, min.Y + (h - ts.Y) * 0.5f), U(k.Text), shown);
            ImGui.Dummy(new NVec2(w, h));
        }

        /// <summary>The slider bar in the skin's look. <paramref name="center"/>: vertically centered on a frame-high row.</summary>
        private bool SkinSliderBar(string id, ref float value, float min, float max, float w, bool center)
        {
            ImGuiSkin k = Sk;
            float frame = ImGui.GetFrameHeight();
            float h = k.Slider == SkinSlider.Ticks ? frame
                : k.Slider == SkinSlider.Skeet ? Mathf.Round(Mathf.Max(7f, 8f * PScale))
                : Mathf.Round(frame * (k.Slider == SkinSlider.Rail ? 0.9f : 0.7f));
            if (center && h < frame)
            {
                NVec2 c = ImGui.GetCursorScreenPos();
                ImGui.SetCursorScreenPos(new NVec2(c.X, c.Y + (frame - h) * 0.5f));
            }
            NVec2 pos = ImGui.GetCursorScreenPos();
            ImGui.InvisibleButton(id, new NVec2(w, h));
            bool active = ImGui.IsItemActive();
            bool hovered = ImGui.IsItemHovered();
            bool changed = false;
            float range = Mathf.Max(0.0001f, max - min);
            if (active)
            {
                float t = Mathf.Clamp01((ImGui.GetIO().MousePos.X - pos.X) / Mathf.Max(1f, w));
                float next = min + t * range;
                if (Mathf.Abs(next - value) > range * 0.0005f)
                {
                    value = next;
                    changed = true;
                }
            }
            float frac = Mathf.Clamp01((value - min) / range);
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float cy = pos.Y + h * 0.5f;
            float fillX = pos.X + w * frac;

            // Each skin draws its own slider (Skins/<Name>/).
            switch (k.Slider)
            {
                case SkinSlider.Gradient: AstralSlider(draw, pos, w, h, cy, fillX, frac, active, hovered); break;
                case SkinSlider.Track: NeverloseSlider(draw, pos, w, h, cy, fillX, frac, active, hovered); break;
                case SkinSlider.Rail: PanoramaSlider(draw, pos, w, h, cy, fillX, frac, active, hovered); break;
                case SkinSlider.Ticks: VguiSlider(draw, pos, w, h, cy, fillX, frac, active, hovered); break;
                case SkinSlider.Skeet: SkeetSlider(draw, pos, w, h, cy, fillX, frac, active, hovered); break;
                default: PrimordialSlider(draw, pos, w, h, cy, fillX, frac, active, hovered); break;
            }
            return changed;
        }

        /// <summary>
        /// Right side of a mod row: key bind, run button, settings dots, star, and
        /// (control-right skins) the switch at the very end.
        /// </summary>
        private void PModRight(NonsenseModRow mod, bool starred, bool trailingCheck)
        {
            float frame = ImGui.GetFrameHeight();
            string key = mod.GetKeyLabel != null ? mod.GetKeyLabel() : "None";
            string keyText = string.IsNullOrEmpty(key) || key == "None" ? string.Empty : "[" + key + "]";
            float starW = frame * 0.9f, dotsW = mod.OpenSettings != null ? frame * 0.8f : 0f;
            float runW = !mod.IsToggle ? Mathf.Max(ButtonWidth(Clean(mod.GetActionLabel != null ? mod.GetActionLabel() : "Run")), 56f) + 6f : 0f;
            float keyW = keyText.Length > 0 && mod.Rebind != null ? ImGui.CalcTextSize(keyText).X + 10f : 0f;
            float checkW = trailingCheck ? SkinCheckWidth() + 6f : 0f;
            RightAlign(starW + dotsW + runW + keyW + checkW);

            if (keyW > 0f)
            {
                PushQuietButton();
                if (ImGui.Button(keyText + "##pkey", new NVec2(keyW - 4f, frame))) Run(mod.Rebind);
                PopQuietButton();
                Tip("Keyboard bind", "Click to change. Controller binds are in the mod's settings (...)");
                ImGui.SameLine(0f, 4f);
            }
            if (!mod.IsToggle)
            {
                string action = Clean(mod.GetActionLabel != null ? mod.GetActionLabel() : "Run");
                if (ImGui.Button(action + "##prun", new NVec2(runW - 6f, frame))) Run(mod.Activate);
                ImGui.SameLine(0f, 6f);
            }
            if (mod.OpenSettings != null)
            {
                PRightDotsInline("##pmset", mod.OpenSettings, dotsW);
                ImGui.SameLine(0f, 0f);
            }
            PushQuietButton();
            ImGui.PushStyleColor(ImGuiCol.Text, ImGuiStyleBuilder.V(starred ? SkAccent : Color.Lerp(Sk.TextDim, Sk.Bg, 0.35f)));
            if (ImGui.Button((starred ? "★" : "☆") + "##pstar", new NVec2(starW, frame))) Favorites.Toggle(mod.Title);
            ImGui.PopStyleColor();
            PopQuietButton();
            Tip(starred ? "Unstar" : "Star", starred ? "Remove from favorites" : "Pin to the favorites row");

            if (trailingCheck)
            {
                ImGui.SameLine(0f, 6f);
                bool enabled = mod.GetEnabled != null && mod.GetEnabled();
                if (PCheck("##pm", ref enabled) && mod.SetEnabled != null)
                {
                    bool set = enabled;
                    Run(() => mod.SetEnabled(set));
                }
            }
        }

        /// <summary>"⋮" settings button pinned to the row's right edge.</summary>
        private void PRightDots(string id, Action open)
        {
            float w = ImGui.GetFrameHeight() * 0.8f;
            RightAlign(w);
            PRightDotsInline(id, open, w);
        }

        private void PRightDotsInline(string id, Action open, float w)
        {
            float frame = ImGui.GetFrameHeight();
            NVec2 p = ImGui.GetCursorScreenPos();
            PushQuietButton();
            if (ImGui.Button(id, new NVec2(w, frame))) Run(open);
            PopQuietButton();
            Tip("Settings");
            uint c = ImGui.IsItemHovered() ? U(PText) : U(PTextDim);
            float r = Mathf.Max(1.5f, frame * 0.07f);
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            for (int d = -1; d <= 1; d++) draw.AddCircleFilled(new NVec2(p.X + w * 0.5f, p.Y + frame * 0.5f + d * r * 3f), r, c, 8);
        }

        /// <summary>Width of the skin's switch.</summary>
        private float SkinCheckWidth()
        {
            float h = ImGui.GetFrameHeight();
            switch (Sk.Check)
            {
                case SkinCheck.Pill: return Mathf.Round(h * 1.5f);
                case SkinCheck.WhiteBox: return Mathf.Round(h * 0.8f);
                case SkinCheck.Tick: return Mathf.Round(h * 0.56f);
                case SkinCheck.Skeet: return Mathf.Round(Mathf.Max(8f, 9f * PScale));
                default: return Mathf.Round(h * 0.66f);
            }
        }

        /// <summary>The skin's on/off switch (also used by the regular switch rows while a skin is on).</summary>
        private bool PCheck(string id, ref bool value)
        {
            float h = ImGui.GetFrameHeight();
            float w = SkinCheckWidth();
            NVec2 pos = ImGui.GetCursorScreenPos();
            bool pressed = ImGui.InvisibleButton(id, new NVec2(w, h));
            if (pressed) value = !value;
            bool hovered = ImGui.IsItemHovered();
            uint key = ImGui.GetID(id);
            float t;
            if (!_switchAnim.TryGetValue(key, out t)) t = value ? 1f : 0f;
            t = Mathf.MoveTowards(t, value ? 1f : 0f, ImGui.GetIO().DeltaTime * 10f);
            _switchAnim[key] = t;
            float e = t * t * (3f - 2f * t); // smoothstep

            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            // Each skin draws its own switch (Skins/<Name>/).
            switch (Sk.Check)
            {
                case SkinCheck.BoxLight: AstralCheck(draw, pos, w, h, t, e, hovered); break;
                case SkinCheck.Pill: NeverloseCheck(draw, pos, w, h, t, e, hovered); break;
                case SkinCheck.WhiteBox: PanoramaCheck(draw, pos, w, h, t, e, hovered); break;
                case SkinCheck.Tick: VguiCheck(draw, pos, w, h, t, e, hovered); break;
                case SkinCheck.Skeet: SkeetCheck(draw, pos, w, h, t, e, hovered); break;
                default: PrimordialCheck(draw, pos, w, h, t, e, hovered); break;
            }
            return pressed;
        }

        /// <summary>A check mark inside a box at <paramref name="min"/> of size <paramref name="box"/>.</summary>
        private static void CheckMark(ImDrawListPtr draw, NVec2 min, float box, uint color, float thickness, float scale)
        {
            float c = box * 0.5f;
            var center = new NVec2(min.X + c, min.Y + c);
            float m = box * 0.28f * scale;
            draw.AddLine(new NVec2(center.X - m, center.Y), new NVec2(center.X - m * 0.25f, center.Y + m * 0.75f), color, thickness);
            draw.AddLine(new NVec2(center.X - m * 0.25f, center.Y + m * 0.75f), new NVec2(center.X + m, center.Y - m * 0.8f), color, thickness);
        }
    }
}
