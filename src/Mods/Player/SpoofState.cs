using System;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Two very different layers, kept here so the UI can be honest about which
    /// one a row uses:
    ///
    /// - Network: your real Photon player. A nickname other clients read from
    ///   the room's actor properties, and the "mothershipId" custom property
    ///   that Gorilla Tag's own <c>NetworkSystemPUN.GetPlayerMothershipId</c>
    ///   reads live from every player. These are visible to everyone in the
    ///   room, are not saved to your account, and reset when the game closes.
    ///
    /// - Display: menu-only labels. Nothing is sent anywhere.
    ///
    /// Nothing here writes to Mothership, PlayFab or Steam: the account, the
    /// token and the entitlements stay yours. The Mothership ID other players
    /// see can be a label, but your requests always use the real token.
    /// </summary>
    internal static class SpoofState
    {
        internal const int NameMax = 24;
        internal const int IdMax = 64;

        // ───────────────────────── network ─────────────────────────

        /// <summary>Photon nickname applied to the local player. Empty = real name.</summary>
        internal static string NetworkNickname = string.Empty;

        /// <summary>Text being typed on the Network page, before Apply is pressed.</summary>
        internal static string NicknameDraft = string.Empty;

        private static string _realNickname;

        /// <summary>True while the mothershipId custom property is published.</summary>
        internal static bool ShareIdToRoom;

        private static string _sharedId = string.Empty;

        internal static bool NicknameActive { get { return NetworkNickname.Length > 0; } }

        internal static string PendingId
        {
            get { return ShareIdToRoom ? _sharedId : string.Empty; }
        }

        internal static bool NicknameDraftActive { get { return NicknameDraft.Length > 0; } }

        internal static void SetNicknameDraft(string value)
        {
            NicknameDraft = Clean(value, NameMax);
        }

        /// <summary>Applies the typed nickname to the Photon player (visible to the room).</summary>
        internal static bool ApplyNicknameDraft()
        {
            if (NicknameDraft.Length == 0) return false;
            NetworkNickname = NicknameDraft;
            return PushNickname(NetworkNickname);
        }

        internal static void RestoreNickname()
        {
            NetworkNickname = string.Empty;
            NicknameDraft = string.Empty;
            try
            {
                Photon.Realtime.Player local = PhotonNetwork.LocalPlayer;
                if (local == null) return;
                string real = _realNickname;
                if (string.IsNullOrEmpty(real))
                {
                    try { real = PlayerPrefs.GetString("playerName", string.Empty); }
                    catch { }
                }
                if (!string.IsNullOrEmpty(real)) local.NickName = real;
            }
            catch { }
        }

        private static bool PushNickname(string name)
        {
            try
            {
                Photon.Realtime.Player local = PhotonNetwork.LocalPlayer;
                if (local == null) return false;
                if (string.IsNullOrEmpty(_realNickname)) _realNickname = local.NickName;
                local.NickName = name;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Publishes the ID as the player's "mothershipId" custom property. The
        /// game reads that key live for every player, so the room (and any
        /// NonsenseMenu roster) sees it without a join scan.
        /// </summary>
        internal static bool PublishId(string id)
        {
            ShareIdToRoom = true;
            _sharedId = Clean(id, IdMax);
            return PushId();
        }

        internal static void StopPublishingId()
        {
            ShareIdToRoom = false;
            PushId();
        }

        /// <summary>Re-sends the property; call after joining a room. Safe to repeat.</summary>
        internal static bool RepublishId()
        {
            if (!ShareIdToRoom) return false;
            return PushId();
        }

        private static bool PushId()
        {
            try
            {
                if (!PhotonNetwork.InRoom) return false;
                Photon.Realtime.Player local = PhotonNetwork.LocalPlayer;
                if (local == null) return false;
                var properties = new Hashtable();
                properties["mothershipId"] =
                    ShareIdToRoom && _sharedId.Length > 0 ? (object)_sharedId : null;
                PhotonNetwork.SetPlayerCustomProperties(properties);
                return true;
            }
            catch { return false; }
        }

        private static float _nextSync;

        /// <summary>
        /// Keeps the network spoofs applied: Photon resets player properties on
        /// room changes, and the game can rewrite the nickname from its profile.
        /// Cheap: at most once a second, and only while something is on.
        /// </summary>
        internal static void Tick()
        {
            if (!NicknameActive && !ShareIdToRoom) return;
            float now = Time.unscaledTime;
            if (now < _nextSync) return;
            _nextSync = now + 1f;

            try
            {
                Photon.Realtime.Player local = PhotonNetwork.LocalPlayer;
                if (local == null) return;

                if (NicknameActive && local.NickName != NetworkNickname)
                    local.NickName = NetworkNickname;

                if (ShareIdToRoom && _sharedId.Length > 0 && PhotonNetwork.InRoom)
                {
                    Hashtable properties = local.CustomProperties;
                    object current = null;
                    if (properties == null ||
                        !properties.TryGetValue("mothershipId", out current) ||
                        !(current is string) ||
                        (string)current != _sharedId)
                        PushId();
                }
            }
            catch { }
        }

        // ───────────────────────── display only ─────────────────────────

        /// <summary>Shown instead of your real name in the menu chrome. Empty = off.</summary>
        internal static string DisplayName = string.Empty;

        /// <summary>Shown instead of your real Mothership ID on the tab. Empty = off.</summary>
        internal static string MothershipIdDisplay = string.Empty;

        /// <summary>Makes the tab describe an "everything owned" account. Label only.</summary>
        internal static bool PreviewAllOwned;

        internal static bool NameActive { get { return DisplayName.Length > 0; } }
        internal static bool IdActive { get { return MothershipIdDisplay.Length > 0; } }

        /// <summary>What the menu should print for you: the spoof when set, else the real name.</summary>
        internal static string ApplyName(string real)
        {
            if (DisplayName.Length > 0) return DisplayName;
            return string.IsNullOrEmpty(real) ? "You" : real;
        }

        internal static void SetName(string value)
        {
            DisplayName = Clean(value, NameMax);
        }

        internal static void ClearName()
        {
            DisplayName = string.Empty;
        }

        internal static void SetMothershipId(string value)
        {
            MothershipIdDisplay = Clean(value, IdMax);
        }

        internal static void ClearMothershipId()
        {
            MothershipIdDisplay = string.Empty;
        }

        /// <summary>Name shown on the Spoof page when nothing is spoofed.</summary>
        internal static string NameLine
        {
            get
            {
                if (DisplayName.Length == 0) return "off (showing your real name)";
                return DisplayName + " (menu only)";
            }
        }

        internal static string IdLine
        {
            get
            {
                if (MothershipIdDisplay.Length == 0) return "off (showing your real ID)";
                return MothershipIdDisplay + " (menu only)";
            }
        }

        internal static string NicknameLine
        {
            get
            {
                if (NetworkNickname.Length == 0) return "real name";
                return NetworkNickname + (PhotonNetwork.InRoom ? " (live in this room)" : " (applies on join)");
            }
        }

        /// <summary>
        /// Keeps a spoofed label to one line and strips rich-text angle brackets,
        /// so a name cannot inject markup into the macOS window's TMP labels.
        /// </summary>
        private static string Clean(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            string text = value.Replace('<', ' ').Replace('>', ' ').Replace('\n', ' ').Replace('\r', ' ');
            text = text.Trim();
            if (text.Length > max) text = text.Substring(0, max);
            return text;
        }
    }
}
