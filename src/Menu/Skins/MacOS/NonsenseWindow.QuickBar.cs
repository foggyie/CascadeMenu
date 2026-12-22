using System;
using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// The same extras as the Dear ImGui menu, for the macOS window:
    /// - a "you" card at the bottom of the sidebar: your live gorilla, name,
    ///   room and an arrow that opens Settings, Appearance, Players, menu
    ///   style, profiles and Close,
    /// - a quick bar on top of every page: config profile list + Save, and your
    ///   pinned (favorite) mods as quick switches,
    /// - a pin button on every mod row.
    /// Profiles and favorites are shared, so both menus always match.
    /// </summary>
    internal sealed partial class NonsenseWindow
    {
        private RectTransform _meCard;
        private TMP_Text _meName;
        private TMP_Text _meRoom;
        private RectTransform _meAvatar;
        private RectTransform _meChevron;
        private int _meMode = -1; // 0 hidden, 1 portrait only, 2 full
        private float _nextMeRefresh;
        private Action _deferredUi;
        private bool _openProfilesNext;
        private bool _quickDirty;

        private readonly List<KeyValuePair<NonsenseButtonView, Mod>> _favoriteButtons = new List<KeyValuePair<NonsenseButtonView, Mod>>();

        private static VRRig LocalRig()
        {
            VRRig rig = VRRig.LocalRig;
            if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
            return rig;
        }

        private static Color LocalColor()
        {
            try
            {
                VRRig rig = LocalRig();
                return rig != null ? rig.playerColor : Color.white;
            }
            catch { return Color.white; }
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
                if (system != null && system.InRoom) return "Room " + system.RoomName + "  ·  " + system.RoomPlayerCount + " players";
            }
            catch { }
            return "Not in a room";
        }

        // -----------------------------------------------------------------
        // Tab badges: how many mods are on in each sidebar tab
        // -----------------------------------------------------------------
        private sealed class TabBadge
        {
            public NonsensePage Page;
            public GameObject Root;
            public TMP_Text Text;
            public int Shown = -1;
        }

        private readonly List<TabBadge> _tabBadges = new List<TabBadge>();
        private float _nextBadges;

        private void AddTabBadge(RectTransform tab, NonsensePage page)
        {
            RectTransform badge = NonsenseUI.Rect("Count", tab);
            badge.anchorMin = badge.anchorMax = new Vector2(1f, 0.5f);
            badge.pivot = new Vector2(1f, 0.5f);
            badge.anchoredPosition = new Vector2(-6f, 0f);
            badge.sizeDelta = new Vector2(22f, 16f);
            Color fill = (Color)Theme.TextPrimary;
            fill.a = 0.16f;
            NonsenseUI.Panel(badge, fill, 8).raycastTarget = false;
            RectTransform label = NonsenseUI.Rect("Text", badge);
            NonsenseUI.Stretch(label);
            TMP_Text text = NonsenseUI.Text(label, string.Empty, 9.5f, Theme.TextPrimary, TextAlignmentOptions.Center, true);
            badge.gameObject.SetActive(false);
            _tabBadges.Add(new TabBadge { Page = page, Root = badge.gameObject, Text = text });
        }

        private void UpdateTabBadges()
        {
            if (Time.unscaledTime < _nextBadges) return;
            _nextBadges = Time.unscaledTime + 0.5f;
            for (int i = 0; i < _tabBadges.Count; i++)
            {
                TabBadge badge = _tabBadges[i];
                if (badge.Root == null) continue;
                int count = PageStats.EnabledCount(badge.Page);
                if (count == badge.Shown) continue;
                badge.Shown = count;
                badge.Root.SetActive(count > 0);
                if (count > 0) badge.Text.text = count > 99 ? "99+" : count.ToString();
            }
        }

        // -----------------------------------------------------------------
        // "You" card
        // -----------------------------------------------------------------
        private const float MeCardHeight = 56f;

        private void BuildMeCard()
        {
            _meCard = NonsenseUI.Rect("MeCard", _sidebar);
            _meCard.anchorMin = new Vector2(0f, 0f);
            _meCard.anchorMax = new Vector2(1f, 0f);
            _meCard.pivot = new Vector2(0.5f, 0f);
            _meCard.offsetMin = new Vector2(8f, 8f);
            _meCard.offsetMax = new Vector2(-8f, 8f + MeCardHeight);
            NonsenseUI.Panel(_meCard, Theme.ToastBg, 10);
            // Keep everything inside the card (no text spilling over the tabs).
            _meCard.gameObject.AddComponent<RectMask2D>();
            RectTransform border = NonsenseUI.Rect("Border", _meCard);
            NonsenseUI.Stretch(border);
            NonsenseUI.Outline(border, Theme.ToastBorder, 10);

            RectTransform hoverRect = NonsenseUI.Rect("Hover", _meCard);
            NonsenseUI.Stretch(hoverRect);
            Image hover = NonsenseUI.Panel(hoverRect, Theme.RowHover, 10);
            hover.gameObject.SetActive(false);

            // Your real gorilla, live.
            RectTransform avatarRect = NonsenseUI.Rect("Avatar", _meCard);
            avatarRect.anchorMin = avatarRect.anchorMax = new Vector2(0f, 0.5f);
            avatarRect.pivot = new Vector2(0f, 0.5f);
            avatarRect.anchoredPosition = new Vector2(8f, 0f);
            avatarRect.sizeDelta = new Vector2(40f, 40f);
            _meAvatar = avatarRect;
            NonsenseUI.Image(avatarRect, NonsenseSprites.Circle(), Theme.AvatarBg, Image.Type.Simple);
            RectTransform faceRect = NonsenseUI.Rect("Face", avatarRect);
            NonsenseUI.Stretch(faceRect, 4f, 4f, 4f, 4f);
            Image face = NonsenseUI.Image(faceRect, NonsenseSprites.GorillaFace(), LocalColor(), Image.Type.Simple);
            RectTransform liveRect = NonsenseUI.Rect("Live", avatarRect);
            NonsenseUI.Stretch(liveRect, 1f, 1f, 1f, 1f);
            var live = liveRect.gameObject.AddComponent<RawImage>();
            live.raycastTarget = false;
            live.color = Color.white;
            avatarRect.gameObject.AddComponent<NonsenseRigPortrait>().Configure(live, face, LocalRig, LocalColor);

            RectTransform nameRect = LineRect("Name", _meCard, 56f, 24f, 9f, 20f);
            _meName = NonsenseUI.Text(nameRect, LocalName(), 12f, Theme.TextPrimary, TextAlignmentOptions.Left, true);
            RectTransform roomRect = LineRect("Room", _meCard, 56f, 24f, 29f, 16f);
            _meRoom = NonsenseUI.Text(roomRect, RoomLine(), 9.5f, Theme.TextSecondary, TextAlignmentOptions.Left);

            RectTransform chevron = NonsenseUI.Rect("Chevron", _meCard);
            AnchorRightCenter(chevron, 10f, 10f, 10f);
            _meChevron = chevron;
            NonsenseUI.Image(chevron, NonsenseIcons.Get(NonsenseIcon.ChevronRight), Theme.TextTertiary, Image.Type.Simple);

            NonsenseInteractable hit = Register(_meCard, NonsenseLayerGroup.Chrome, OpenMeMenu,
                hover: hovered => hover.gameObject.SetActive(hovered));
            hit.TipTitle = "You";
            hit.Tip = "Settings, appearance, players, menu style and profiles";
        }

        /// <summary>
        /// Fits the card to the sidebar's width: full card when wide, just your
        /// portrait (centered) when narrow, hidden while the sidebar is collapsed
        /// or sliding, so it never piles up on the tabs.
        /// </summary>
        private void FitMeCard()
        {
            if (_meCard == null || _sidebar == null) return;
            float width = _sidebar.rect.width;
            int mode = width < 70f ? 0 : width < 160f ? 1 : 2;
            if (mode == _meMode) return;
            _meMode = mode;
            _meCard.gameObject.SetActive(mode != 0);
            bool full = mode == 2;
            if (_meName != null) _meName.gameObject.SetActive(full);
            if (_meRoom != null) _meRoom.gameObject.SetActive(full);
            if (_meChevron != null) _meChevron.gameObject.SetActive(full);
            if (_meAvatar != null)
            {
                _meAvatar.anchorMin = _meAvatar.anchorMax = full ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f);
                _meAvatar.pivot = full ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f);
                _meAvatar.anchoredPosition = full ? new Vector2(8f, 0f) : Vector2.zero;
            }
        }

        private void OpenMeMenu()
        {
            if (_meCard == null) return;
            string profile = ConfigProfiles.Current;
            var options = new[]
            {
                "Settings", "Appearance", "Players", "Menu style...",
                "Profiles...", "Save profile \"" + profile + "\"", "Close menu"
            };
            OpenDropdown(new NonsenseDropdownView
            {
                Root = _meCard,
                Options = options,
                Get = () => -1, // a menu: nothing is "selected"
                Set = index => _deferredUi = () => MeAction(index),
                Theme = Theme
            });
        }

        private void MeAction(int index)
        {
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            switch (index)
            {
                case 0: OpenPageTitled("Settings"); break;
                case 1: if (menu != null) menu.OpenThemesPage(); break;
                case 2: OpenPageTagged(PlayerActions.PlayersTag, "Players"); break;
                case 3: OpenStyleMenu(); break;
                case 4: _openProfilesNext = true; break;
                case 5: SaveProfile(ConfigProfiles.Current); break;
                case 6: CloseRequested?.Invoke(); break;
            }
        }

        /// <summary>Every menu style in one list; pick one to switch.</summary>
        private void OpenStyleMenu()
        {
            if (_meCard == null) return;
            OpenDropdown(new NonsenseDropdownView
            {
                Root = _meCard,
                Options = NonsenseMenu.Menu.MenuStyles.Names,
                Get = () => 0,
                Set = index => _deferredUi = () => { NonsenseMenuBehaviour m = NonsenseMenuBehaviour.Instance; if (m != null && index != 0) m.SetMenuStyle(index); },
                Theme = Theme
            });
        }

        private void OpenPageTitled(string title)
        {
            if (Pages == null) return;
            int index = Pages.FindIndex(p => p.Title == title);
            if (index >= 0) SetPage(index, true);
        }

        private void OpenPageTagged(string tag, string title)
        {
            if (Pages == null) return;
            int index = Pages.FindIndex(p => (p.Tag as string) == tag);
            if (index < 0) index = Pages.FindIndex(p => p.Title == title);
            if (index >= 0) SetPage(index, true);
        }

        /// <summary>Called every frame from Update: live name/room, favorite states, queued actions.</summary>
        private void UpdateQuickUi()
        {
            if (_deferredUi != null)
            {
                Action action = _deferredUi;
                _deferredUi = null;
                try { action(); }
                catch (Exception exception) { Plugin.Log?.LogWarning("Nonsense menu action: " + exception.Message); }
            }
            if (_openProfilesNext && _quickProfileButton != null)
            {
                _openProfilesNext = false;
                OpenProfileList(_quickProfileButton.Root);
            }
            if (_quickDirty)
            {
                _quickDirty = false;
                float scroll = _scroll != null ? _scroll.verticalNormalizedPosition : 1f;
                RebuildContent();
                if (_scroll != null) _scroll.verticalNormalizedPosition = scroll;
            }

            FitMeCard();
            UpdateTabBadges();

            if (Time.unscaledTime < _nextMeRefresh) return;
            _nextMeRefresh = Time.unscaledTime + 0.3f;
            if (_meName != null) _meName.text = LocalName();
            if (_meRoom != null) _meRoom.text = RoomLine();
            for (int i = 0; i < _favoriteButtons.Count; i++)
            {
                NonsenseButtonView view = _favoriteButtons[i].Key;
                Mod mod = _favoriteButtons[i].Value;
                if (view == null || view.Label == null || mod == null) continue;
                bool on = mod.Enabled && (mod.IsActive || !mod.isToggle);
                view.Label.color = on ? (Color)Theme.Accent : (Color)Theme.TextSecondary;
                view.Label.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
            }
        }

        // -----------------------------------------------------------------
        // Quick bar on top of the page: profiles + favorites
        // -----------------------------------------------------------------
        private NonsenseButtonView _quickProfileButton;

        private void BuildQuickBar(float width)
        {
            _favoriteButtons.Clear();
            RectTransform bar = NonsenseUI.Rect("QuickBar", _content);
            var element = bar.gameObject.AddComponent<LayoutElement>();

            const float h = 26f;
            const float gap = 6f;
            float x = 0f, y = 0f;

            string profile = ConfigProfiles.Current;
            _quickProfileButton = PlaceButton(bar, "Profile: " + profile, false, () => OpenProfileList(_quickProfileButton.Root), ref x, ref y, width, h, gap);
            PlaceButton(bar, "Save", true, () => SaveProfile(ConfigProfiles.Current), ref x, ref y, width, h, gap);

            // Divider.
            RectTransform divider = NonsenseUI.Rect("Divider", bar);
            divider.anchorMin = divider.anchorMax = new Vector2(0f, 1f);
            divider.pivot = new Vector2(0f, 1f);
            divider.anchoredPosition = new Vector2(x + 2f, -(y + 4f));
            divider.sizeDelta = new Vector2(1f, h - 8f);
            NonsenseUI.Solid(divider, Theme.Separator);
            x += 12f;

            List<Mod> favorites = Favorites.Mods();
            if (favorites.Count == 0)
            {
                RectTransform hint = NonsenseUI.Rect("Hint", bar);
                hint.anchorMin = hint.anchorMax = new Vector2(0f, 1f);
                hint.pivot = new Vector2(0f, 1f);
                hint.anchoredPosition = new Vector2(x, -y);
                hint.sizeDelta = new Vector2(Mathf.Max(120f, width - x), h);
                NonsenseUI.Text(hint, "Pin a mod (pin button on its row) to add it here", 10.5f, Theme.TextTertiary, TextAlignmentOptions.Left);
            }
            for (int i = 0; i < favorites.Count; i++)
            {
                Mod mod = favorites[i];
                Mod captured = mod;
                NonsenseButtonView button = PlaceButton(bar, mod.Name, false, () =>
                {
                    bool on = captured.Enabled && (captured.IsActive || !captured.isToggle);
                    ModRegistry.SetEffect(captured, !on);
                    _nextMeRefresh = 0f;
                }, ref x, ref y, width, h, gap);
                _favoriteButtons.Add(new KeyValuePair<NonsenseButtonView, Mod>(button, mod));
            }
            _nextMeRefresh = 0f;

            float height = y + h + 4f;
            element.preferredHeight = height;
            element.minHeight = height;
        }

        /// <summary>Places a button left to right, wrapping onto a new line when the row is full.</summary>
        private NonsenseButtonView PlaceButton(RectTransform parent, string text, bool primary, Action click,
            ref float x, ref float y, float width, float h, float gap)
        {
            float w = Mathf.Clamp(text.Length * 6.6f + 26f, 50f, 220f);
            if (x > 0f && x + w > width)
            {
                x = 0f;
                y += h + gap;
            }
            NonsenseButtonView button = NonsenseWidgets.Button(this, parent, text, primary, click);
            RectTransform rect = button.Root;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            x += w + gap;
            return button;
        }

        private void OpenProfileList(RectTransform anchor)
        {
            if (anchor == null) return;
            List<string> profiles = ConfigProfiles.List();
            string current = ConfigProfiles.Current;
            var options = new List<string>(profiles);
            int newIndex = options.Count;
            options.Add("+ Save as new profile");
            int deleteIndex = options.Count;
            options.Add("Delete \"" + current + "\"");

            OpenDropdown(new NonsenseDropdownView
            {
                Root = anchor,
                Options = options.ToArray(),
                Get = () => profiles.FindIndex(p => string.Equals(p, current, StringComparison.OrdinalIgnoreCase)),
                Set = index => _deferredUi = () =>
                {
                    if (index == newIndex) SaveProfile(NextProfileName());
                    else if (index == deleteIndex)
                    {
                        ShowConfirm("Delete profile", "Delete the saved profile \"" + current + "\"? Your current settings stay.", "Delete", () =>
                        {
                            string error;
                            ShowToast("Profiles", ConfigProfiles.Delete(current, out error) ? "Deleted \"" + current + "\"." : "Could not delete: " + error);
                            _quickDirty = true;
                        });
                    }
                    else if (index >= 0 && index < profiles.Count && !string.Equals(profiles[index], current, StringComparison.OrdinalIgnoreCase))
                    {
                        string target = profiles[index];
                        ShowConfirm("Load profile", "Switch to \"" + target + "\"? Your current settings are replaced (press Save first to keep them).", "Load", () =>
                        {
                            string error;
                            if (ConfigProfiles.Load(target, out error))
                            {
                                ShowToast("Profiles", "Loaded \"" + target + "\".");
                                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                                if (menu != null) menu.QueueRebuild();
                            }
                            else ShowToast("Profiles", "Could not load: " + error);
                        });
                    }
                },
                Theme = Theme
            });
        }

        private static string NextProfileName()
        {
            List<string> existing = ConfigProfiles.List();
            for (int n = 1; n < 100; n++)
            {
                string name = "Profile " + n;
                if (!existing.Exists(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase))) return name;
            }
            return "Profile " + DateTime.Now.ToString("HHmmss");
        }

        private void SaveProfile(string name)
        {
            string error;
            bool ok = ConfigProfiles.Save(name, out error);
            ShowToast("Profiles", ok ? "Saved your settings as \"" + name + "\"." : "Could not save: " + error);
            if (ok) _quickDirty = true;
        }

        /// <summary>Pin button on a mod row: adds or removes the mod from the quick bar.</summary>
        private void AddPinButton(RectTransform root, NonsenseModRow row, float right)
        {
            bool pinned = Favorites.Contains(row.Title);
            RectTransform pinRect = null;
            Image icon = null;
            NonsenseButtonView pin = NonsenseWidgets.Button(this, root, string.Empty, false, () =>
            {
                Favorites.Toggle(row.Title);
                bool now = Favorites.Contains(row.Title);
                if (icon != null) icon.color = now ? (Color)Theme.Accent : (Color)Theme.TextTertiary;
                ShowToast("Favorites", now ? row.Title + " pinned to the top bar." : row.Title + " removed from the top bar.");
                _quickDirty = true;
            });
            AnchorRightCenter(pin.Root, right, 26f, 24f);
            if (pin.Label != null) pin.Label.gameObject.SetActive(false);
            pinRect = NonsenseUI.Center("Pin", pin.Root, 0f, 0f, 13f, 13f);
            icon = NonsenseUI.Image(pinRect, NonsenseIcons.Get(NonsenseIcon.Pin), pinned ? (Color)Theme.Accent : (Color)Theme.TextTertiary, Image.Type.Simple);
        }
    }
}
