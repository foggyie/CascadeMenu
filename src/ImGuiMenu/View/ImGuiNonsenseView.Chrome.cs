using System;
using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// The menu "chrome" around the pages:
    /// - a toolbar on top: config profile list + Save, and your starred mods
    ///   as quick switches (favorites),
    /// - icons in the sidebar,
    /// - a "you" card at the bottom of the sidebar with your live gorilla, your
    ///   name and a gear that opens Settings, Appearance, menu style,
    ///   profiles and more (one flat list, no fly-out submenus),
    /// - live gorilla portraits (real rigs, moving) for you and the player list.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private Action _deferred;          // runs after the frame (menu style switches, page jumps)
        private bool _openNewProfile;
        private string _newProfileName = string.Empty;

        // -----------------------------------------------------------------
        // Icons
        // -----------------------------------------------------------------
        private void Icon(ImDrawListPtr draw, NonsenseIcon icon, NVec2 min, float size, uint color)
        {
            Sprite sprite = NonsenseIcons.Get(icon);
            if (sprite == null || sprite.texture == null) return;
            Rect r = sprite.textureRect;
            float w = sprite.texture.width, h = sprite.texture.height;
            // Unity textures start at the bottom row; ImGui's UV 0 is the top.
            var uv0 = new NVec2(r.xMin / w, r.yMax / h);
            var uv1 = new NVec2(r.xMax / w, r.yMin / h);
            draw.AddImage(_host.TextureId(sprite.texture), min, new NVec2(min.X + size, min.Y + size), uv0, uv1, color);
        }

        /// <summary>Draws a Unity sprite (cosmetic picture) inside a square, keeping its shape.</summary>
        private void DrawSprite(ImDrawListPtr draw, Sprite sprite, NVec2 min, float size, float padding)
        {
            if (sprite == null || sprite.texture == null) return;
            Rect r = sprite.textureRect;
            float tw = sprite.texture.width, th = sprite.texture.height;
            if (tw <= 0f || th <= 0f || r.width <= 0f || r.height <= 0f) return;
            float inner = size - padding * 2f;
            float aspect = r.width / r.height;
            float w = aspect >= 1f ? inner : inner * aspect;
            float h = aspect >= 1f ? inner / aspect : inner;
            var a = new NVec2(min.X + (size - w) * 0.5f, min.Y + (size - h) * 0.5f);
            var b = new NVec2(a.X + w, a.Y + h);
            // Unity textures start at the bottom row; ImGui's UV 0 is the top.
            draw.AddImage(_host.TextureId(sprite.texture), a, b,
                new NVec2(r.xMin / tw, r.yMax / th), new NVec2(r.xMax / tw, r.yMin / th));
        }

        private uint TextColor(float alpha = 1f)
        {
            NVec4 t = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
            return ImGuiStyleBuilder.U32(new Color(t.X, t.Y, t.Z, t.W * alpha));
        }

        /// <summary>A roomy sidebar / menu row: icon, label, accent bar when selected.</summary>
        private bool IconRow(string id, NonsenseIcon icon, string label, bool selected, float heightScale = 1.25f, int count = 0)
        {
            float h = Mathf.Round(ImGui.GetFrameHeight() * heightScale);
            bool clicked = ImGui.Selectable(id, selected, ImGuiSelectableFlags.None, new NVec2(0f, h));
            NVec2 min = ImGui.GetItemRectMin();
            NVec2 max = ImGui.GetItemRectMax();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            Color accent = ImGuiStyleBuilder.Accent(_config);
            if (selected)
                draw.AddRectFilled(new NVec2(min.X, min.Y + 5f), new NVec2(min.X + 3f, max.Y - 5f), ImGuiStyleBuilder.U32(accent), 2f);
            float iconSize = Mathf.Round(ImGui.GetFontSize() * 1.05f);
            uint iconColor = selected ? ImGuiStyleBuilder.U32(accent) : TextColor(0.72f);
            Icon(draw, icon, new NVec2(min.X + 11f, min.Y + (h - iconSize) * 0.5f), iconSize, iconColor);
            draw.AddText(new NVec2(min.X + 20f + iconSize, min.Y + (h - ImGui.GetFontSize()) * 0.5f),
                selected ? TextColor() : TextColor(0.88f), label);
            if (count > 0)
            {
                // How many mods are on in this tab.
                string number = count.ToString();
                float small = ImGui.GetFontSize() * 0.82f;
                float tw = ImGui.CalcTextSize(number).X * 0.82f;
                float bh = small + 4f;
                float bw = Mathf.Max(bh, tw + 10f);
                var b0 = new NVec2(max.X - bw - 8f, min.Y + (h - bh) * 0.5f);
                draw.AddRectFilled(b0, new NVec2(b0.X + bw, b0.Y + bh), ImGuiStyleBuilder.U32(new Color(accent.r, accent.g, accent.b, 0.85f)), bh * 0.5f);
                draw.AddText(ImGui.GetFont(), small, new NVec2(b0.X + (bw - tw) * 0.5f, b0.Y + 2f), 0xFFFFFFFF, number);
            }
            return clicked;
        }

        private void RunDeferred()
        {
            Action action = _deferred;
            _deferred = null;
            if (action == null) return;
            try { action(); }
            catch (Exception exception) { Plugin.Log?.LogWarning("Dear ImGui menu action: " + exception.Message); }
        }

        // -----------------------------------------------------------------
        // Live gorilla portraits
        // -----------------------------------------------------------------
        private sealed class Portrait
        {
            public NonsenseRigPortrait View;
            public float LastUsed;
        }

        private readonly Dictionary<string, Portrait> _portraits = new Dictionary<string, Portrait>();
        private float _nextPortraitPrune;

        private static VRRig LocalRig()
        {
            VRRig rig = VRRig.LocalRig;
            if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
            return rig;
        }

        private static Color RigColor(VRRig rig)
        {
            try { return rig != null ? rig.playerColor : new Color(0.5f, 0.5f, 0.55f); }
            catch { return new Color(0.5f, 0.5f, 0.55f); }
        }

        /// <summary>A round live portrait of a rig (falls back to a colored disc).</summary>
        private void DrawPortrait(string key, Func<VRRig> getRig, Color color, NVec2 min, float size)
        {
            Portrait portrait;
            if (!_portraits.TryGetValue(key, out portrait) || portrait.View == null)
            {
                portrait = new Portrait { View = NonsenseRigPortrait.CreateHeadless(getRig) };
                _portraits[key] = portrait;
            }
            portrait.LastUsed = Time.unscaledTime;

            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float r = size * 0.5f;
            var center = new NVec2(min.X + r, min.Y + r);
            draw.AddCircleFilled(center, r, ImGuiStyleBuilder.U32(new Color(color.r * 0.45f, color.g * 0.45f, color.b * 0.45f, 0.9f)), 32);
            Texture texture = portrait.View.Texture;
            if (texture != null)
            {
                draw.AddImageRounded(_host.TextureId(texture), min, new NVec2(min.X + size, min.Y + size),
                    new NVec2(0f, 1f), new NVec2(1f, 0f), 0xFFFFFFFF, r);
            }
            draw.AddCircle(center, r, ImGuiStyleBuilder.U32(new Color(color.r, color.g, color.b, 0.95f)), 32, 2f);
        }

        /// <summary>Frees portraits nobody has shown for a few seconds.</summary>
        private void PrunePortraits()
        {
            if (Time.unscaledTime < _nextPortraitPrune) return;
            _nextPortraitPrune = Time.unscaledTime + 2f;
            List<string> dead = null;
            foreach (KeyValuePair<string, Portrait> pair in _portraits)
            {
                if (pair.Value.View != null && Time.unscaledTime - pair.Value.LastUsed < 4f) continue;
                if (dead == null) dead = new List<string>();
                dead.Add(pair.Key);
            }
            if (dead == null) return;
            for (int i = 0; i < dead.Count; i++)
            {
                Portrait portrait = _portraits[dead[i]];
                if (portrait.View != null) UnityEngine.Object.Destroy(portrait.View.gameObject);
                _portraits.Remove(dead[i]);
            }
        }

        // -----------------------------------------------------------------
        // Toolbar: profiles + favorites
        // -----------------------------------------------------------------
        private void DrawToolbar()
        {
            ImGuiStylePtr style = ImGui.GetStyle();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float frame = ImGui.GetFrameHeight();

            // Top / bottom / row tab layouts have no sidebar: your card sits at the
            // right end of the toolbar as a chip (same menu as the sidebar card).
            int tabs = _config != null ? _config.ImGuiTabs.Value : 1;
            _chipReserve = 0f;
            if (tabs != 1)
            {
                NVec2 cursor = ImGui.GetCursorPos();
                float avail = ImGui.GetContentRegionAvail().X;
                string me = LocalName();
                float chipWidth = Mathf.Min(frame + 14f + ImGui.CalcTextSize(me).X + 26f, Mathf.Max(120f, avail * 0.35f));
                ImGui.SetCursorPos(new NVec2(cursor.X + avail - chipWidth, cursor.Y));
                DrawMeChip(chipWidth, me);
                ImGui.SetCursorPos(cursor);
                _chipReserve = chipWidth + 10f;
            }

            // Profile list + Save.
            NVec2 p = ImGui.GetCursorScreenPos();
            float iconSize = Mathf.Round(ImGui.GetFontSize());
            Icon(draw, NonsenseIcon.Folder, new NVec2(p.X, p.Y + (frame - iconSize) * 0.5f), iconSize, TextColor(0.7f));
            ImGui.Dummy(new NVec2(iconSize + 4f, frame));
            ImGui.SameLine();
            string current = ConfigProfiles.Current;
            ImGui.SetNextItemWidth(Mathf.Clamp(ImGui.CalcTextSize(current).X + 60f, 130f, 220f));
            if (ImGui.BeginCombo("##profile", current))
            {
                List<string> profiles = ConfigProfiles.List();
                for (int i = 0; i < profiles.Count; i++)
                {
                    string name = profiles[i];
                    bool on = string.Equals(name, current, StringComparison.OrdinalIgnoreCase);
                    if (ImGui.Selectable(name + "##prof" + i, on) && !on)
                    {
                        string target = name;
                        Confirm("Load profile", "Switch to \"" + target + "\"? Your current settings are replaced (press Save first to keep them).",
                            "Load", () => LoadProfile(target));
                    }
                }
                ImGui.Separator();
                if (ImGui.Selectable("+ New profile...")) _openNewProfile = true;
                if (ImGui.Selectable("Delete \"" + current + "\""))
                {
                    string target = current;
                    Confirm("Delete profile", "Delete the saved profile \"" + target + "\"? Your current settings stay as they are.",
                        "Delete", () =>
                        {
                            string error;
                            ModKit.Notify("Profiles", ConfigProfiles.Delete(target, out error) ? "Deleted \"" + target + "\"." : "Could not delete: " + error);
                        });
                }
                ImGui.EndCombo();
            }
            Tip("Config profile", "Switch between saved setups: mods, binds, look and layout");
            ImGui.SameLine();
            if (ImGui.Button("Save##profsave"))
            {
                string error;
                ModKit.Notify("Profiles", ConfigProfiles.Save(current, out error) ? "Saved \"" + current + "\"." : "Could not save: " + error);
            }
            Tip("Save", "Save all your settings to the profile \"" + current + "\"");

            // Divider, then favorites.
            ImGui.SameLine(0f, 12f);
            NVec2 d = ImGui.GetCursorScreenPos();
            NVec4 sep = style.Colors[(int)ImGuiCol.Separator];
            draw.AddLine(new NVec2(d.X, d.Y + 3f), new NVec2(d.X, d.Y + frame - 3f), ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W)), 1f);
            ImGui.Dummy(new NVec2(1f, frame));
            ImGui.SameLine(0f, 12f);

            List<Mod> favorites = Favorites.Mods();
            if (favorites.Count == 0)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextDisabled("☆ Star a mod to pin it here");
                Tip("Favorites", "Press the star next to any mod and it shows up here as a quick switch");
            }
            else
            {
                float startX = ImGui.GetCursorPosX();
                Color accent = ImGuiStyleBuilder.Accent(_config);
                NVec4 frameBg = style.Colors[(int)ImGuiCol.FrameBg];
                ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, frame * 0.5f);
                for (int i = 0; i < favorites.Count; i++)
                {
                    Mod mod = favorites[i];
                    bool on = mod.Enabled && (mod.IsActive || !mod.isToggle);
                    string label = mod.Name;
                    float w = ImGui.CalcTextSize(label).X + style.FramePadding.X * 2f;
                    if (i > 0)
                    {
                        ImGui.SameLine();
                        if (ImGui.GetContentRegionAvail().X - _chipReserve < w) { ImGui.NewLine(); ImGui.SetCursorPosX(startX); }
                    }
                    if (on)
                    {
                        ImGui.PushStyleColor(ImGuiCol.Button, ImGuiStyleBuilder.V(accent));
                        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGuiStyleBuilder.V(Color.Lerp(accent, Color.white, 0.12f)));
                        ImGui.PushStyleColor(ImGuiCol.Text, new NVec4(1f, 1f, 1f, 1f));
                    }
                    else
                    {
                        ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(frameBg.X, frameBg.Y, frameBg.Z, Mathf.Max(0.5f, frameBg.W)));
                        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, style.Colors[(int)ImGuiCol.FrameBgHovered]);
                        ImGui.PushStyleColor(ImGuiCol.Text, style.Colors[(int)ImGuiCol.Text]);
                    }
                    Mod captured = mod;
                    if (ImGui.Button(label + "##fav" + i))
                    {
                        bool next = !on;
                        Run(() => ModRegistry.SetEffect(captured, next));
                    }
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) Favorites.Toggle(captured.Name);
                    ImGui.PopStyleColor(3);
                    Tip(mod.Name, (on ? "On" : "Off") + "  ·  click to switch  ·  right-click to unstar");
                }
                ImGui.PopStyleVar();
            }

            // New-profile popup (opened from the list).
            if (_openNewProfile)
            {
                _openNewProfile = false;
                _newProfileName = string.Empty;
                ImGui.OpenPopup("##newprofile");
            }
            if (ImGui.BeginPopup("##newprofile"))
            {
                ImGui.TextUnformatted("New profile");
                ImGui.SetNextItemWidth(200f);
                if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
                bool enter = ImGui.InputTextWithHint("##npname", "Name, e.g. Tag or Chill", ref _newProfileName, 32, ImGuiInputTextFlags.EnterReturnsTrue);
                if (ImGui.Button("Save##npsave") || enter)
                {
                    string error;
                    string name = ConfigProfiles.Clean(_newProfileName);
                    bool ok = ConfigProfiles.Save(name, out error);
                    ModKit.Notify("Profiles", ok ? "Saved your settings as \"" + name + "\"." : "Could not save: " + error);
                    if (ok) ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel##npcancel")) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            // A line under the toolbar, with breathing room.
            ImGui.Dummy(new NVec2(1f, 2f));
            NVec2 line = ImGui.GetCursorScreenPos();
            draw.AddLine(line, new NVec2(line.X + ImGui.GetContentRegionAvail().X, line.Y),
                ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W * 0.7f)), 1f);
            ImGui.Dummy(new NVec2(1f, 6f));
        }

        private void LoadProfile(string name)
        {
            string error;
            if (ConfigProfiles.Load(name, out error))
            {
                ModKit.Notify("Profiles", "Loaded \"" + name + "\".");
                Rebuild();
            }
            else
            {
                ModKit.Notify("Profiles", "Could not load: " + error);
            }
        }

        // -----------------------------------------------------------------
        // "You" card at the bottom of the sidebar
        // -----------------------------------------------------------------
        private float MeCardHeight
        {
            get { return Mathf.Round(ImGui.GetFrameHeight() * 2.2f) + 16f; }
        }

        private static string LocalName()
        {
            try
            {
                string name = PlayerActions.SafeName(PlayerActions.LocalPlayer());
                if (!string.IsNullOrEmpty(name)) return SpoofState.ApplyName(name);
            }
            catch { }
            return SpoofState.ApplyName("You");
        }

        private static string RoomLine()
        {
            try
            {
                NetworkSystem system = NetworkSystem.Instance;
                if (system != null && system.InRoom)
                    return "Room " + system.RoomName + "  ·  " + system.RoomPlayerCount + " players";
            }
            catch { }
            return "Not in a room";
        }

        private void DrawMeCard(float width)
        {
            float height = MeCardHeight;
            NVec4 card = ImGui.GetStyle().Colors[(int)ImGuiCol.ChildBg];
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 10f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(8f, 8f));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, new NVec4(card.X, card.Y, card.Z, Mathf.Max(0.35f, card.W)));
            ImGui.BeginChild("##me", new NVec2(width, height), ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            ImGui.PopStyleColor();
            ImGui.PopStyleVar(2);

            NVec2 p = ImGui.GetCursorScreenPos();
            float avail = ImGui.GetContentRegionAvail().X;
            float inner = height - 16f;
            bool clicked = ImGui.InvisibleButton("##mebtn", new NVec2(avail, inner));
            bool hovered = ImGui.IsItemHovered();
            Tip(LocalName(), "Settings, appearance, menu style and profiles");
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            if (hovered) draw.AddRectFilled(new NVec2(p.X - 4f, p.Y - 4f), new NVec2(p.X + avail + 4f, p.Y + inner + 4f),
                ImGuiStyleBuilder.U32(new Color(1f, 1f, 1f, 0.05f)), 8f);

            VRRig rig = LocalRig();
            DrawPortrait("local", LocalRig, RigColor(rig), p, inner);

            float textX = p.X + inner + 10f;
            float lineH = ImGui.GetFontSize();
            ImFontPtr bold = _host.FontBold;
            string name = LocalName();
            draw.PushClipRect(new NVec2(textX, p.Y), new NVec2(p.X + avail - 18f, p.Y + inner), true);
            draw.AddText(bold, lineH, new NVec2(textX, p.Y + inner * 0.5f - lineH - 1f), TextColor(), name);
            draw.AddText(new NVec2(textX, p.Y + inner * 0.5f + 2f), TextColor(0.55f), RoomLine());
            draw.PopClipRect();
            // A gear, not an arrow: it opens a menu, it doesn't go to another page.
            float gear = Mathf.Round(lineH * 0.95f);
            Icon(draw, NonsenseIcon.Gear, new NVec2(p.X + avail - gear, p.Y + (inner - gear) * 0.5f), gear, TextColor(hovered ? 0.9f : 0.6f));

            if (clicked) ImGui.OpenPopup("##memenu");
            DrawMeMenu(name);
            ImGui.EndChild();
        }

        private float _chipReserve;

        /// <summary>A compact "you" pill: live gorilla, name, arrow. Opens the same menu as the card.</summary>
        private void DrawMeChip(float width, string name)
        {
            float h = ImGui.GetFrameHeight();
            NVec2 p = ImGui.GetCursorScreenPos();
            bool clicked = ImGui.InvisibleButton("##mechip", new NVec2(width, h));
            bool hovered = ImGui.IsItemHovered();
            Tip(name, "Settings, appearance, menu style and profiles");
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            NVec4 frame = ImGui.GetStyle().Colors[hovered ? (int)ImGuiCol.FrameBgHovered : (int)ImGuiCol.FrameBg];
            draw.AddRectFilled(p, new NVec2(p.X + width, p.Y + h),
                ImGuiStyleBuilder.U32(new Color(frame.X, frame.Y, frame.Z, Mathf.Max(0.55f, frame.W))), h * 0.5f);
            VRRig rig = LocalRig();
            DrawPortrait("local", LocalRig, RigColor(rig), new NVec2(p.X + 2f, p.Y + 2f), h - 4f);
            float textX = p.X + h + 6f;
            float chevron = Mathf.Round(ImGui.GetFontSize() * 0.8f);
            draw.PushClipRect(new NVec2(textX, p.Y), new NVec2(p.X + width - chevron - 10f, p.Y + h), true);
            draw.AddText(new NVec2(textX, p.Y + (h - ImGui.GetFontSize()) * 0.5f), TextColor(), name);
            draw.PopClipRect();
            Icon(draw, NonsenseIcon.Gear, new NVec2(p.X + width - chevron - 8f, p.Y + (h - chevron) * 0.5f), chevron, TextColor(hovered ? 0.9f : 0.6f));
            if (clicked) ImGui.OpenPopup("##memenu");
            DrawMeMenu(name);
        }

        private void DrawMeMenu(string name)
        {
            ImGui.SetNextWindowSizeConstraints(new NVec2(230f, 0f), new NVec2(360f, 600f));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(8f, 8f));
            bool open = ImGui.BeginPopup("##memenu");
            ImGui.PopStyleVar();
            if (!open) return;

            ImGui.PushFont(_host.FontBold);
            ImGui.TextUnformatted(name);
            ImGui.PopFont();
            ImGui.TextDisabled(Esc(RoomLine()));
            ImGui.Separator();
            ImGui.Spacing();

            if (IconRow("##mm_settings", NonsenseIcon.Gear, "Settings", false, 1.1f))
            {
                _deferred = () => OpenPageNamed(null, "Settings");
                ImGui.CloseCurrentPopup();
            }
            if (IconRow("##mm_look", NonsenseIcon.Palette, "Appearance", false, 1.1f))
            {
                _deferred = () => _menu.OpenThemesPage();
                ImGui.CloseCurrentPopup();
            }
            if (IconRow("##mm_players", NonsenseIcon.Person, "Players", false, 1.1f))
            {
                _deferred = () => OpenPageNamed(PlayerActions.PlayersTag, "Players");
                ImGui.CloseCurrentPopup();
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            // Flat sections instead of fly-out submenus: no arrows inside arrows.
            ImGui.TextDisabled("MENU STYLE");
            {
                string[] styles = { "Nonsense Window (macOS)", "Glass Handheld", "Dear ImGui", "Wave", "Fateful", "Flow", "Sketch", "Click GUI", "Aura", "Orbit", "Template", "Synapse", "Onyx" };
                int current = _config != null ? _config.MenuStyle.Value : 2;
                for (int i = 0; i < styles.Length; i++)
                {
                    int index = i;
                    if (ImGui.MenuItem(styles[i] + "##ms" + i, null, current == i) && current != i)
                        _deferred = () => _menu.SetMenuStyle(index);
                }
            }

            ImGui.Spacing();
            ImGui.TextDisabled("PROFILES");
            {
                string current = ConfigProfiles.Current;
                List<string> profiles = ConfigProfiles.List();
                for (int i = 0; i < profiles.Count; i++)
                {
                    string profile = profiles[i];
                    bool on = string.Equals(profile, current, StringComparison.OrdinalIgnoreCase);
                    if (ImGui.MenuItem(profile + "##mp" + i, null, on) && !on)
                    {
                        string target = profile;
                        Confirm("Load profile", "Switch to \"" + target + "\"? Your current settings are replaced (press Save first to keep them).",
                            "Load", () => LoadProfile(target));
                    }
                }
                if (ImGui.MenuItem("Save to \"" + current + "\""))
                {
                    string error;
                    ModKit.Notify("Profiles", ConfigProfiles.Save(current, out error) ? "Saved \"" + current + "\"." : "Could not save: " + error);
                }
                if (ImGui.MenuItem("Save as new...")) _openNewProfile = true;
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            if (IconRow("##mm_reset", NonsenseIcon.Recenter, "Reset window", false, 1.1f))
            {
                ImGuiBridge.ResetWindow = true;
                ImGui.CloseCurrentPopup();
            }
            if (IconRow("##mm_close", NonsenseIcon.Close, "Close menu", false, 1.1f))
            {
                _deferred = () => _menu.CloseImGuiMenu();
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }

        private void OpenPageNamed(string tag, string title)
        {
            NonsensePage page = Find(tag, title);
            if (page == null) return;
            _search = string.Empty;
            Go(page, true);
        }
    }
}
