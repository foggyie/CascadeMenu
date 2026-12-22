using System;
using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Clean header (Settings → Dear ImGui → Layout → Clean header): one
    /// slim row instead of the info line + toolbar.
    ///   Nonsense · Room ABCD · 7/10           [‹] [ Search ] [⚙] [Leave]
    /// The full info line is a tooltip on the title; text size, profiles and
    /// Settings live in the ⚙ menu; favorites get their own row only when
    /// something is starred. Pages get a clear title + subtitle on top.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private bool CleanHeader
        {
            get { return _config == null || (_config.ImGuiCleanHeader.Value && !Simple); }
        }

        private void DrawCleanHeader()
        {
            ImGuiStylePtr style = ImGui.GetStyle();
            float frame = ImGui.GetFrameHeight();
            float left = ImGui.GetCursorPosX();
            float right = left + ImGui.GetContentRegionAvail().X;
            bool world = _host.WorldMode;
            float gap = style.ItemSpacing.X;
            float searchW = Mathf.Clamp(ImGui.GetContentRegionAvail().X * 0.28f, 120f, 260f);
            float leaveW = ImGui.CalcTextSize("Leave").X + style.FramePadding.X * 2f;
            float rightW = searchW + gap + frame + gap + leaveW +
                           (_history.Count > 0 ? frame + gap : 0f) +
                           (world ? 2f * (frame + gap) : 0f);

            // Left: title + a short status (room · players). Hover for everything else.
            ImGui.AlignTextToFramePadding();
            ImGui.PushFont(_host.FontBold);
            ImGui.TextUnformatted(TitleText());
            ImGui.PopFont();
            if (Time.unscaledTime >= _nextInfo)
            {
                _nextInfo = Time.unscaledTime + 0.25f;
                _infoCache = InfoText();
            }
            if (!string.IsNullOrEmpty(_infoCache)) Tip(TitleText(), _infoCache);
            string status = ShortStatus();
            float statusW = ImGui.CalcTextSize(status).X;
            ImGui.SameLine(0f, 10f);
            if (ImGui.GetCursorPosX() + statusW + 16f < right - rightW)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextDisabled(status);
                ImGui.SameLine();
            }

            // Right: back · search · (VR: recenter, keyboard) · ⚙ · Leave.
            ImGui.SetCursorPosX(Mathf.Max(ImGui.GetCursorPosX(), right - rightW));
            if (_history.Count > 0)
            {
                if (ImGui.ArrowButton("##back", ImGuiDir.Left)) Back();
                Tip("Back", "Go to the page you were on before");
                ImGui.SameLine();
            }
            if (world)
            {
                if (FieldButton("##search", string.IsNullOrEmpty(_search) ? "Search" : _search, searchW,
                        _kbOpen && _kbTarget == SearchTarget, string.IsNullOrEmpty(_search)))
                    OpenKeyboard(SearchTarget, _search);
            }
            else
            {
                ImGui.SetNextItemWidth(searchW);
                ImGui.InputTextWithHint("##search", "Search mods and settings", ref _search, 64);
            }
            if (world)
            {
                ImGui.SameLine();
                if (ImGui.Button("◎##recenter", new NVec2(frame, frame))) _host.RecenterAndForget();
                Tip("Recenter", "Bring the menu back in front of you");
                ImGui.SameLine();
                if (ImGui.Button("⌨##kb", new NVec2(frame, frame))) OpenKeyboard(SearchTarget, _search);
                Tip("Keyboard", "Type a search with the on-screen keyboard");
            }

            ImGui.SameLine();
            if (ImGui.Button("⚙##menu", new NVec2(frame, frame))) ImGui.OpenPopup("##headermenu");
            Tip("Menu", "Text size, profiles and settings");
            DrawHeaderMenu();

            ImGui.SameLine();
            if (ImGui.Button("Leave##leave", new NVec2(leaveW, 0f))) AskDisconnect();
            Tip("Leave lobby", "Disconnect from this lobby (asks first)");

            DrawNewProfilePopup();

            // Favorites only when there are some: no empty hint taking a row.
            List<Mod> favorites = Favorites.Mods();
            if (favorites.Count > 0)
            {
                ImGui.Dummy(new NVec2(1f, 2f));
                DrawFavoriteChips(favorites);
            }

            // A quiet line under the header with some air.
            ImGui.Dummy(new NVec2(1f, 4f));
            NVec2 p = ImGui.GetCursorScreenPos();
            NVec4 sep = style.Colors[(int)ImGuiCol.Separator];
            ImGui.GetWindowDrawList().AddLine(new NVec2(ImGui.GetWindowPos().X + style.WindowPadding.X, p.Y),
                new NVec2(ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - style.WindowPadding.X, p.Y),
                ImGuiStyleBuilder.U32(new Color(sep.X, sep.Y, sep.Z, sep.W * 0.6f)), 1f);
            ImGui.Dummy(new NVec2(1f, 8f));
        }

        /// <summary>"Room ABCD · 7/10" or "Not in a room".</summary>
        private static string ShortStatus()
        {
            NetworkSystem network = null;
            try { network = NetworkSystem.Instance; } catch { }
            if (network == null || !network.InRoom) return "Not in a room";
            int max = 0;
            try { if (network.CurrentRoom != null) max = network.CurrentRoom.MaxPlayers; } catch { }
            return "Room " + (network.RoomName ?? "?") + "  ·  " + network.RoomPlayerCount + (max > 0 ? "/" + max : string.Empty);
        }

        /// <summary>The ⚙ menu: text size, profiles, settings.</summary>
        private void DrawHeaderMenu()
        {
            if (!ImGui.BeginPopup("##headermenu")) return;

            ImGui.TextDisabled("Text size");
            if (ImGui.Button("A-##smaller")) ChangeScale(-0.1f);
            ImGui.SameLine();
            float scale = _config != null ? _config.ImGuiScale.Value : 1f;
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Mathf.RoundToInt(scale * 100f) + "%");
            ImGui.SameLine();
            if (ImGui.Button("A+##bigger")) ChangeScale(0.1f);

            ImGui.Separator();
            ImGui.TextDisabled("PROFILES");
            {
                string current = ConfigProfiles.Current;
                List<string> profiles = ConfigProfiles.List();
                for (int i = 0; i < profiles.Count; i++)
                {
                    string name = profiles[i];
                    bool on = string.Equals(name, current, StringComparison.OrdinalIgnoreCase);
                    if (ImGui.MenuItem(name + "##lp" + i, null, on) && !on)
                    {
                        string target = name;
                        Confirm("Load profile", "Switch to \"" + target + "\"? Your current settings are replaced (save first to keep them).",
                            "Load", () => LoadProfile(target));
                    }
                }
            }
            if (ImGui.MenuItem("Save profile"))
            {
                string error;
                string current = ConfigProfiles.Current;
                ModKit.Notify("Profiles", ConfigProfiles.Save(current, out error) ? "Saved \"" + current + "\"." : "Could not save: " + error);
            }
            if (ImGui.MenuItem("New profile...")) _openNewProfile = true;

            ImGui.Separator();
            if (ImGui.MenuItem("Settings"))
            {
                for (int i = 0; i < _pages.Count; i++)
                {
                    if (_pages[i].Title != "Settings") continue;
                    _search = string.Empty;
                    Go(_pages[i], true);
                    break;
                }
            }
            ImGui.EndPopup();
        }

        private void DrawNewProfilePopup()
        {
            if (_openNewProfile)
            {
                _openNewProfile = false;
                _newProfileName = string.Empty;
                ImGui.OpenPopup("##newprofile2");
            }
            if (!ImGui.BeginPopup("##newprofile2")) return;
            ImGui.TextUnformatted("New profile");
            ImGui.SetNextItemWidth(200f);
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            bool enter = ImGui.InputTextWithHint("##npname2", "Name, e.g. Tag or Chill", ref _newProfileName, 32, ImGuiInputTextFlags.EnterReturnsTrue);
            if (ImGui.Button("Save##npsave2") || enter)
            {
                string error;
                string name = ConfigProfiles.Clean(_newProfileName);
                bool ok = ConfigProfiles.Save(name, out error);
                ModKit.Notify("Profiles", ok ? "Saved your settings as \"" + name + "\"." : "Could not save: " + error);
                if (ok) ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel##npcancel2")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        /// <summary>Starred mods as rounded quick switches (click: on/off, right-click: unstar).</summary>
        private void DrawFavoriteChips(List<Mod> favorites)
        {
            ImGuiStylePtr style = ImGui.GetStyle();
            float frame = ImGui.GetFrameHeight();
            float startX = ImGui.GetCursorPosX();
            Color accent = ImGuiStyleBuilder.Accent(_config);
            NVec4 frameBg = style.Colors[(int)ImGuiCol.FrameBg];
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, frame * 0.5f);
            for (int i = 0; i < favorites.Count; i++)
            {
                Mod mod = favorites[i];
                bool on = mod.Enabled && (mod.IsActive || !mod.isToggle);
                string label = "★ " + mod.Name;
                float w = ImGui.CalcTextSize(label).X + style.FramePadding.X * 2f;
                if (i > 0)
                {
                    ImGui.SameLine();
                    if (ImGui.GetContentRegionAvail().X < w) { ImGui.NewLine(); ImGui.SetCursorPosX(startX); }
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

        /// <summary>Top-level pages: a clear title and subtitle above the tabs.</summary>
        private void DrawPageHeading(NonsensePage page)
        {
            ImGui.PushFont(_host.FontTitle);
            ImGui.TextUnformatted(Clean(page.Title));
            ImGui.PopFont();
            if (!string.IsNullOrEmpty(page.Subtitle)) ImGui.TextDisabled(Esc(Clean(page.Subtitle)));
            ImGui.Dummy(new NVec2(1f, 6f));
        }
    }
}
