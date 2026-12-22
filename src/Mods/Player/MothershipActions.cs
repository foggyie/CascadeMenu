using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using NonsenseMenu.Mods.Core;
using GorillaNetworking;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Thin, guarded wrapper around Gorilla Tag's own backend SDK
    /// (AA.Mothership.dll). Everything here is read-only until the player presses
    /// a write button: the SDK is the game's live account service, so a bad call
    /// can disturb whatever the game is doing.
    ///
    /// The calls are asynchronous; each one drops its result into a string that
    /// the Mothership page polls with LiveLabel. Callbacks arrive on the main
    /// thread (MothershipClientApiUnity.Tick), but they are locked anyway.
    /// </summary>
    internal static class MothershipActions
    {
        private static readonly object Gate = new object();

        private static string _status = "Not queried yet.";
        private static string _inventory = "Not fetched yet.";
        private static string _merged = "Not fetched yet.";
        private static string _subscriptions = "Not fetched yet.";
        private static string _roomSubscriptions = "Not fetched yet.";
        private static string _tracks = "Not fetched yet.";
        private static string _trees = "Not fetched yet.";
        private static string _userData = "Not fetched yet.";
        private static string _notifications = "No notifications yet.";
        private static readonly List<string> _writes = new List<string>();
        private static int _notificationCount;
        private static bool _listening;

        // Inputs owned by the page.
        internal static string UserDataKey = string.Empty;
        internal static string UserDataTarget = string.Empty;
        internal static string UserDataNewValue = string.Empty;
        internal static string MergedTarget = string.Empty;

        // ───────────────────────── account ─────────────────────────

        internal static bool Enabled
        {
            get
            {
                try { return MothershipClientApiUnity.IsEnabled(); }
                catch { return false; }
            }
        }

        internal static bool LoggedIn
        {
            get
            {
                try { return MothershipClientContext.IsClientLoggedIn(); }
                catch { return false; }
            }
        }

        internal static string AccountId
        {
            get
            {
                try
                {
                    string id = MothershipClientContext.MothershipId;
                    return string.IsNullOrEmpty(id) ? "not signed in" : id;
                }
                catch { return "unavailable"; }
            }
        }

        /// <summary>
        /// What the tab shows for "your ID": the real one, or the local spoof
        /// with the real one still visible so it cannot be mistaken for it.
        /// Requests and the Copy button always use <see cref="AccountId"/>.
        /// </summary>
        internal static string AccountIdDisplay
        {
            get
            {
                string real = AccountId;
                if (!SpoofState.IdActive) return real;
                if (!LoggedIn) return real;
                return SpoofState.MothershipIdDisplay + " (local) · real " + PlayerActions.ShortId(real);
            }
        }

        internal static string AccountLine
        {
            get { return Enabled ? (LoggedIn ? "signed in" : "signed out") : "disabled"; }
        }

        internal static string BuildLine
        {
            get
            {
                try
                {
                    return "title " + Field(MothershipClientApiUnity.TitleId) +
                           " · env " + Field(MothershipClientApiUnity.EnvironmentId) +
                           " · deploy " + Field(MothershipClientApiUnity.DeploymentId);
                }
                catch { return "unavailable"; }
            }
        }

        internal static string SessionLine
        {
            get
            {
                try { return Field(MothershipClientApiUnity.SessionId); }
                catch { return "unavailable"; }
            }
        }

        internal static string EndpointLine
        {
            get
            {
                try { return Field(MothershipClientApiUnity.MothershipBaseUrl); }
                catch { return "unavailable"; }
            }
        }

        /// <summary>
        /// What the room roster publishes. GT sets your own ID locally, but for
        /// other players it can only read the "mothershipId" custom property, so
        /// an empty value here means that client never sent one.
        /// </summary>
        private static string _roomText;
        private static float _roomTextAt = -10f;

        internal static string RoomPlayersText
        {
            get
            {
                // The row is polled every frame; the roster read builds and sorts a
                // list, so cache it for half a second.
                float now = Time.unscaledTime;
                if (_roomText != null && now - _roomTextAt < 0.5f) return _roomText;
                _roomTextAt = now;

                List<NetPlayer> players = PlayerActions.GetPlayers();
                if (players.Count == 0) return _roomText = "Not in a room.";

                var lines = new List<string>();
                int published = 0;
                for (int i = 0; i < players.Count; i++)
                {
                    string id = null;
                    try { id = players[i].MothershipId; }
                    catch { }
                    if (!string.IsNullOrEmpty(id)) published++;
                    if (i < 3)
                        lines.Add(PlayerActions.SafeName(players[i]) + ": " +
                                  (string.IsNullOrEmpty(id) ? "no ID" : PlayerActions.ShortId(id)));
                }
                string more = players.Count > 3 ? " · +" + (players.Count - 3) + " more" : string.Empty;
                return _roomText = published + "/" + players.Count + " published · " +
                                   string.Join(" · ", lines.ToArray()) + more;
            }
        }

        internal static string StatusText { get { lock (Gate) return _status; } }

        internal static string InventoryText
        {
            get
            {
                if (SpoofState.PreviewAllOwned) return "Local preview: every entitlement owned (server data not shown)";
                lock (Gate) return _inventory;
            }
        }

        internal static string MergedText { get { lock (Gate) return _merged; } }

        internal static string SubscriptionsText
        {
            get
            {
                if (SpoofState.PreviewAllOwned) return "Local preview: every subscription active (server data not shown)";
                lock (Gate) return _subscriptions;
            }
        }

        internal static string RoomSubscriptionsText { get { lock (Gate) return _roomSubscriptions; } }

        internal static string TracksText
        {
            get
            {
                if (SpoofState.PreviewAllOwned) return "Local preview: every track maxed (server data not shown)";
                lock (Gate) return _tracks;
            }
        }

        internal static string TreesText
        {
            get
            {
                if (SpoofState.PreviewAllOwned) return "Local preview: every tree node unlocked (server data not shown)";
                lock (Gate) return _trees;
            }
        }

        internal static string UserDataText { get { lock (Gate) return _userData; } }
        internal static string NotificationsText { get { lock (Gate) return _notifications; } }
        internal static bool Listening { get { lock (Gate) return _listening; } }

        internal static string WriteHistoryText
        {
            get
            {
                lock (Gate)
                {
                    if (_writes.Count == 0) return "No writes from this menu yet.";
                    return string.Join(" · ", _writes.ToArray());
                }
            }
        }

        // ───────────────────────── cosmetic spoof ─────────────────────────

        /// <summary>The existing "Spoof All Cosmetics" mod, exposed here as a switch.</summary>
        internal static bool CosmeticSpoof
        {
            get
            {
                try
                {
                    Mod mod = ModRegistry.FindByTypeName("CosmeticSpoofMod");
                    return mod != null && mod.Enabled && mod.IsActive;
                }
                catch { return false; }
            }
        }

        internal static void SetCosmeticSpoof(bool value)
        {
            Mod mod = null;
            try { mod = ModRegistry.FindByTypeName("CosmeticSpoofMod"); }
            catch { }
            if (mod == null)
            {
                SetStatus("The cosmetic spoof mod is not loaded.");
                return;
            }
            try
            {
                ModRegistry.SetEffect(mod, value);
                bool on = mod.Enabled && mod.IsActive;
                if (value && !on) SetStatus("Cosmetic spoof was refused in this room.");
                else SetStatus(on
                    ? "Cosmetic spoof on: every item is unlocked in your wardrobe."
                    : "Cosmetic spoof off: your real wardrobe is back.");
            }
            catch (Exception exception)
            {
                SetStatus("Cosmetic spoof failed: " + exception.Message);
            }
        }

        // ───────────────────────── network ─────────────────────────

        /// <summary>
        /// The Photon nickname everyone in the room reads. Sent by Photon as an
        /// actor property, so it is real network state, not a menu label. It is
        /// not written to your account and resets when the game exits.
        /// </summary>
        internal static string NetworkNicknameLine { get { return SpoofState.NicknameLine; } }

        internal static void ApplyNetworkNickname()
        {
            if (!SpoofState.NicknameDraftActive)
            {
                SetStatus("Type a nickname first.");
                return;
            }
            if (SpoofState.ApplyNicknameDraft())
                SetStatus(PhotonNetwork.InRoom
                    ? "Nickname is now " + SpoofState.NetworkNickname + " in this room."
                    : "Nickname stored: Photon sends it when you join a room.");
            else
                SetStatus("Could not set the nickname: the Photon client is not ready.");
        }

        internal static void RestoreNetworkNickname()
        {
            SpoofState.RestoreNickname();
            SetStatus("Nickname restored to your real one.");
        }

        /// <summary>
        /// Publishes your Mothership ID as the "mothershipId" Photon player
        /// property. Gorilla Tag's NetworkSystemPUN reads that key live from
        /// every player, so the whole room (not just this menu) can see it.
        /// </summary>
        internal static void SetShareId(bool value)
        {
            if (!value)
            {
                SpoofState.StopPublishingId();
                SetStatus("Stopped publishing your Mothership ID.");
                return;
            }

            // A display ID can be published without a login; the real ID needs one.
            string id;
            if (SpoofState.IdActive) id = SpoofState.MothershipIdDisplay;
            else if (LoggedIn) id = AccountId;
            else id = string.Empty;

            if (string.IsNullOrEmpty(id) || id == "not signed in")
            {
                SetStatus("No ID to publish: set a display ID on Spoof, or wait for Mothership sign-in.");
                return;
            }

            if (!BanWarning.Confirmed("Publish to room"))
            {
                SetStatus("Ban risk: turn it on again within 10 seconds to publish anyway.");
                return;
            }
            bool ok = SpoofState.PublishId(id);
            SetStatus(ok
                ? "Published " + id + " to this room as your mothershipId."
                : "Will publish " + id + " when you join a room (Photon is offline).");
        }

        internal static void RepublishShareId()
        {
            if (!SpoofState.ShareIdToRoom)
            {
                SetStatus("Sharing is off: turn it on first.");
                return;
            }
            SetStatus(SpoofState.RepublishId()
                ? "Republished your Mothership ID to this room."
                : "Join a room first, then publish.");
        }

        internal static string ShareIdLine
        {
            get
            {
                if (!SpoofState.ShareIdToRoom) return "off";
                string id = SpoofState.PendingId;
                return PhotonNetwork.InRoom
                    ? id + " (published in this room)"
                    : id + " (waiting for a room)";
            }
        }

        /// <summary>
        /// Sends the outfit the local rig is wearing through the game's own
        /// RPC. Other clients validate the packed shape only, so an item the
        /// cosmetic spoof unlocked is drawn on their copy of you too.
        /// </summary>
        internal static void BroadcastOutfit()
        {
            try
            {
                CosmeticsController controller = CosmeticsController.instance;
                if (controller == null)
                {
                    SetStatus("Cosmetics are not loaded yet.");
                    return;
                }
                if (!PhotonNetwork.InRoom)
                {
                    SetStatus("Join a room first: there is nobody to send the outfit to.");
                    return;
                }
                controller.UpdateWornCosmetics(true, false);
                SetStatus("Sent your worn outfit to the room.");
            }
            catch (Exception exception)
            {
                SetStatus("Could not send the outfit: " + exception.Message);
            }
        }

        // ───────────────────────── actions ─────────────────────────

        internal static void CopyAccountId()
        {
            string id = AccountId;
            if (!LoggedIn || string.IsNullOrEmpty(id) || id == "not signed in")
            {
                SetStatus("No Mothership ID yet: the game has not signed in.");
                return;
            }
            PlayerActions.Copy(id);
            SetStatus("Copied Mothership ID: " + id);
        }

        /// <summary>
        /// Copies the live environment. Useful for a bug report or for someone
        /// re-launching the game with a different deployment; this menu cannot
        /// re-point the already-built client.
        /// </summary>
        internal static void CopyEnvironment()
        {
            try
            {
                string text = "title=" + Field(MothershipClientApiUnity.TitleId) +
                              " env=" + Field(MothershipClientApiUnity.EnvironmentId) +
                              " deploy=" + Field(MothershipClientApiUnity.DeploymentId) +
                              " url=" + Field(MothershipClientApiUnity.MothershipBaseUrl);
                PlayerActions.Copy(text);
                SetStatus("Copied environment: " + text);
            }
            catch (Exception exception)
            {
                SetStatus("Could not copy the environment: " + exception.Message);
            }
        }

        internal static void RefreshAll()
        {
            if (!Ready("refresh")) return;
            RefreshInventory();
            RefreshSubscriptions();
            RefreshProgression();
            RefreshRoomSubscriptions();
        }

        internal static void RefreshInventory()
        {
            if (!Ready("inventory")) return;
            SetStatus("Fetching inventory...");
            try
            {
                if (!MothershipClientApiUnity.GetUserInventory(OnInventory, Fail("inventory")))
                    SetStatus("Inventory request was rejected.");
            }
            catch (Exception exception)
            {
                SetStatus("Inventory request failed: " + exception.Message);
            }
        }

        internal static void RefreshMergedInventory()
        {
            if (!Ready("player inventory")) return;
            string target = (MergedTarget ?? string.Empty).Trim();
            if (target.Length == 0)
            {
                SetStatus("Type a player's Mothership ID first.");
                return;
            }
            SetStatus("Fetching that player's inventory...");
            try
            {
                if (!MothershipClientApiUnity.GetUserInventory(target, OnMergedInventory, Fail("player inventory")))
                    SetStatus("Player inventory request was rejected.");
            }
            catch (Exception exception)
            {
                SetStatus("Player inventory request failed: " + exception.Message);
            }
        }

        internal static void RefreshSubscriptions()
        {
            if (!Ready("subscriptions")) return;
            SetStatus("Fetching subscriptions...");
            try
            {
                if (!MothershipClientApiUnity.GetAndRefreshMySubscriptions(OnSubscriptions, Fail("subscriptions")))
                    SetStatus("Subscriptions request was rejected.");
            }
            catch (Exception exception)
            {
                SetStatus("Subscriptions request failed: " + exception.Message);
            }
        }

        internal static void RefreshProgression()
        {
            if (!Ready("progression")) return;
            SetStatus("Fetching progression...");
            try
            {
                if (!MothershipClientApiUnity.GetPlayerProgressionData(OnTracks, Fail("progression")))
                    SetStatus("Progression request was rejected.");
                MothershipClientApiUnity.GetPlayerProgressionTreesData(OnTrees, Fail("progression trees"));
            }
            catch (Exception exception)
            {
                SetStatus("Progression request failed: " + exception.Message);
            }
        }

        internal static void RefreshRoomSubscriptions()
        {
            if (!Ready("room subscriptions")) return;

            var ids = new List<string>();
            List<NetPlayer> players = PlayerActions.GetPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                string id = null;
                try { id = players[i].MothershipId; }
                catch { }
                if (!string.IsNullOrEmpty(id) && !ids.Contains(id)) ids.Add(id);
            }

            if (ids.Count == 0)
            {
                SetRoomSubscriptions("No player in this room has published a Mothership ID.");
                return;
            }

            SetStatus("Fetching room subscriptions for " + ids.Count + " player(s)...");
            try
            {
                if (!MothershipClientApiUnity.GetRoomPlayerSubscriptions(ids.ToArray(), OnRoomSubscriptions, Fail("room subscriptions")))
                    SetStatus("Room subscriptions request was rejected.");
            }
            catch (Exception exception)
            {
                SetStatus("Room subscriptions request failed: " + exception.Message);
            }
        }

        internal static void FetchUserData()
        {
            if (!Ready("user data")) return;
            string key = (UserDataKey ?? string.Empty).Trim();
            if (key.Length == 0)
            {
                SetStatus("Type a user data key first.");
                return;
            }
            SetUserData("Reading " + key + "...");
            try
            {
                string target = (UserDataTarget ?? string.Empty).Trim();
                if (!MothershipClientApiUnity.GetUserDataValue(key, OnUserData,
                        Fail("user data"), target.Length == 0 ? null : target))
                    SetStatus("User data request was rejected.");
            }
            catch (Exception exception)
            {
                SetStatus("User data request failed: " + exception.Message);
            }
        }

        internal static void WriteUserData()
        {
            if (!Ready("user data")) return;
            string key = (UserDataKey ?? string.Empty).Trim();
            if (key.Length == 0)
            {
                SetStatus("Type a user data key first.");
                return;
            }
            SetUserData("Writing " + key + "...");
            try
            {
                // Writes are always to your own account: passing a target would let
                // a button modify someone else's data.
                if (!MothershipClientApiUnity.SetUserDataValue(key, UserDataNewValue ?? string.Empty,
                        OnUserDataWritten, Fail("write user data"), null))
                    SetStatus("User data write was rejected.");
            }
            catch (Exception exception)
            {
                SetStatus("User data write failed: " + exception.Message);
            }
        }

        /// <summary>
        /// Sets one of the keys Gorilla Tag itself uses, so the page can read the
        /// same value the game stores. Keys live in private fields, so read them
        /// reflectively; if the game has not filled one in yet, say so.
        /// </summary>
        internal static void UseOutfitsKey()
        {
            try
            {
                CosmeticsController controller = CosmeticsController.instance;
                if (controller == null)
                {
                    SetStatus("Cosmetics are not loaded yet: try again after logging in.");
                    return;
                }
                FieldInfo configField = typeof(CosmeticsController).GetField("outfitSystemConfig",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                object config = configField != null ? configField.GetValue(controller) : null;
                string key = null;
                if (config != null)
                {
                    FieldInfo keyField = config.GetType().GetField("mothershipKey",
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    key = keyField != null ? keyField.GetValue(config) as string : null;
                }
                ApplyGameKey(key, "saved outfits");
            }
            catch (Exception exception)
            {
                SetStatus("Could not read the outfits key: " + exception.Message);
            }
        }

        internal static void UseRewardsKey()
        {
            UseControllerString("mothershipRewardsGrantedKey", "daily rewards");
        }

        internal static void UseBundleKey()
        {
            UseControllerString("gtfcBundleGrantedKey", "supporter bundle");
        }

        private static void UseControllerString(string field, string label)
        {
            try
            {
                CosmeticsController controller = CosmeticsController.instance;
                if (controller == null)
                {
                    SetStatus("Cosmetics are not loaded yet: try again after logging in.");
                    return;
                }
                FieldInfo info = typeof(CosmeticsController).GetField(field,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                string key = info != null ? info.GetValue(controller) as string : null;
                ApplyGameKey(key, label);
            }
            catch (Exception exception)
            {
                SetStatus("Could not read the " + label + " key: " + exception.Message);
            }
        }

        private static void ApplyGameKey(string key, string label)
        {
            if (string.IsNullOrEmpty(key))
            {
                SetStatus("The game has not set its " + label + " key yet.");
                return;
            }
            UserDataKey = key;
            SetStatus("Key set to the game's " + label + " key: " + key);
        }

        internal static void ToggleNotifications()
        {
            bool listening = Listening;
            if (listening)
            {
                try { MothershipClientApiUnity.OnMessageNotificationSocket -= OnNotification; }
                catch { }
                lock (Gate) _listening = false;
                SetStatus("Stopped listening for notifications.");
                return;
            }

            if (!Ready("notifications")) return;
            try
            {
                MothershipClientApiUnity.OnMessageNotificationSocket += OnNotification;
                MothershipClientApiUnity.OpenNotificationsSocket();
                lock (Gate) _listening = true;
                SetStatus("Listening for Mothership notifications.");
            }
            catch (Exception exception)
            {
                try { MothershipClientApiUnity.OnMessageNotificationSocket -= OnNotification; }
                catch { }
                SetStatus("Notifications failed: " + exception.Message);
            }
        }

        // ───────────────────────── callbacks ─────────────────────────

        private static void OnInventory(MothershipGetInventoryResponse response)
        {
            try
            {
                UserInventoryMap map = response != null ? response.Results : null;
                SetInventory(SummariseInventory(map));
                SetStatus("Inventory updated.");
            }
            catch (Exception exception)
            {
                SetStatus("Inventory read failed: " + exception.Message);
            }
        }

        private static void OnMergedInventory(MothershipGetMergedInventoryResponse response)
        {
            try
            {
                InventoryItemSummaryVector items = response != null ? response.Results : null;
                SetMerged(SummariseItems(items));
                SetStatus("Player inventory updated.");
            }
            catch (Exception exception)
            {
                SetStatus("Player inventory read failed: " + exception.Message);
            }
        }

        private static void OnSubscriptions(GetMySubscriptionsResponse response)
        {
            try
            {
                SubscriptionsVector subs = response != null ? response.Results : null;
                SetSubscriptions(SummariseSubscriptions(subs));
                SetStatus("Subscriptions updated.");
            }
            catch (Exception exception)
            {
                SetStatus("Subscriptions read failed: " + exception.Message);
            }
        }

        private static void OnRoomSubscriptions(BulkGetSubscriptionsResponse response)
        {
            try
            {
                SubscriptionsByPlayerMap map = response != null ? response.Results : null;
                SetRoomSubscriptions(SummariseRoomSubscriptions(map));
                SetStatus("Room subscriptions updated.");
            }
            catch (Exception exception)
            {
                SetStatus("Room subscriptions read failed: " + exception.Message);
            }
        }

        private static void OnTracks(GetProgressionTrackValuesForPlayerResponse response)
        {
            try
            {
                UserHydratedProgressionTrackVector tracks = response != null ? response.Results : null;
                SetTracks(SummariseTracks(tracks));
            }
            catch (Exception exception)
            {
                SetStatus("Progression read failed: " + exception.Message);
            }
        }

        private static void OnTrees(GetProgressionTreesForPlayerResponse response)
        {
            try
            {
                UserHydratedProgressionTreeVector trees = response != null ? response.Results : null;
                SetTrees(SummariseTrees(trees));
            }
            catch (Exception exception)
            {
                SetStatus("Progression trees read failed: " + exception.Message);
            }
        }

        private static void OnUserData(MothershipUserData data)
        {
            try
            {
                if (data == null)
                {
                    SetUserData("That key has no value for this account.");
                    return;
                }
                SetUserData((string.IsNullOrEmpty(data.key_name) ? "value" : data.key_name) +
                            " = " + Trim(data.value, 160) +
                            " (gen " + data.generation + ")");
                SetStatus("User data read.");
            }
            catch (Exception exception)
            {
                SetStatus("User data read failed: " + exception.Message);
            }
        }

        private static void OnUserDataWritten(SetUserDataResponse response)
        {
            try
            {
                string key = response != null && !string.IsNullOrEmpty(response.key_name)
                    ? response.key_name
                    : (UserDataKey ?? string.Empty).Trim();
                int generation = response != null ? response.generation : 0;
                RecordWrite(key, generation);
                SetUserData("wrote " + key + " (gen " + generation + ") · reading it back...");
                SetStatus("User data written. Reading it back to confirm.");

                // Read our own copy back on the next frame, outside the SDK's own
                // callback dispatch, to prove the round trip instead of trusting the ack.
                if (string.IsNullOrEmpty(key))
                {
                    SetUserData("wrote a value (the server did not echo the key)");
                }
                else if (Plugin.Instance != null)
                {
                    Plugin.Instance.StartCoroutine(ReadBackNextFrame(key));
                }
                else
                {
                    MothershipClientApiUnity.GetUserDataValue(key, OnUserData, Fail("read back"), null);
                }
            }
            catch (Exception exception)
            {
                SetStatus("User data write failed: " + exception.Message);
            }
        }

        private static void RecordWrite(string key, int generation)
        {
            string line = (string.IsNullOrEmpty(key) ? "(no key)" : key) + " gen " + generation;
            lock (Gate)
            {
                _writes.Insert(0, line);
                while (_writes.Count > 5) _writes.RemoveAt(_writes.Count - 1);
            }
        }

        private static IEnumerator ReadBackNextFrame(string key)
        {
            yield return null;
            try
            {
                MothershipClientApiUnity.GetUserDataValue(key, OnUserData, Fail("read back"), null);
            }
            catch (Exception exception)
            {
                SetStatus("Read-back failed: " + exception.Message);
            }
        }

        private static void OnNotification(NotificationsMessageResponse message, IntPtr userData)
        {
            try
            {
                string title = message != null && !string.IsNullOrEmpty(message.Title) ? message.Title : "Mothership";
                string body = message != null && !string.IsNullOrEmpty(message.Body) ? message.Body : string.Empty;
                lock (Gate)
                {
                    _notificationCount++;
                    _notifications = _notificationCount + " received · last: " + Trim(title + ": " + body, 160);
                }
            }
            catch { }
        }

        // ───────────────────────── formatting ─────────────────────────

        private static string SummariseInventory(UserInventoryMap map)
        {
            if (map == null || map.Count == 0) return "Empty inventory.";

            var builder = new StringBuilder();
            int accounts = 0;
            int totalItems = 0;
            long totalQuantity = 0;
            var names = new List<string>();

            foreach (string key in map.Keys)
            {
                MothershipPlayerInventorySummary summary = map[key];
                if (summary == null) continue;
                accounts++;

                InventoryItemSummaryVector items = summary.entitlements;
                int count = items != null ? items.Count : 0;
                totalItems += count;
                if (accounts == 1)
                {
                    for (int i = 0; i < count && names.Count < 6; i++)
                    {
                        MothershipInventoryItemSummary item = items[i];
                        if (item == null) continue;
                        string name = !string.IsNullOrEmpty(item.display_name) ? item.display_name : item.name;
                        if (!string.IsNullOrEmpty(name)) names.Add(name);
                    }
                }
                for (int i = 0; i < count; i++)
                {
                    MothershipInventoryItemSummary item = items[i];
                    if (item != null && item.quantity > 0) totalQuantity += item.quantity;
                }
            }

            builder.Append(accounts).Append(accounts == 1 ? " account" : " accounts");
            builder.Append(" · ").Append(totalItems).Append(" entitlements");
            builder.Append(" · ").Append(totalQuantity).Append(" total");
            if (names.Count > 0) builder.Append(" · ").Append(string.Join(", ", names.ToArray()));
            return builder.ToString();
        }

        private static string SummariseItems(InventoryItemSummaryVector items)
        {
            if (items == null || items.Count == 0) return "That player has no merged inventory (or the ID is wrong).";

            var names = new List<string>();
            long total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                MothershipInventoryItemSummary item = items[i];
                if (item == null) continue;
                if (item.quantity > 0) total += item.quantity;
                if (names.Count < 8)
                {
                    string name = !string.IsNullOrEmpty(item.display_name) ? item.display_name : item.name;
                    if (!string.IsNullOrEmpty(name))
                        names.Add(item.quantity > 1 ? name + " x" + item.quantity : name);
                }
            }
            return items.Count + " items · " + total + " total · " + string.Join(", ", names.ToArray());
        }

        private static string SummariseSubscriptions(SubscriptionsVector subs)
        {
            if (subs == null || subs.Count == 0) return "No subscriptions on this account.";

            var names = new List<string>();
            int active = 0;
            for (int i = 0; i < subs.Count; i++)
            {
                Subscription sub = subs[i];
                if (sub == null) continue;
                if (sub.is_active) active++;
                if (names.Count < 6)
                {
                    string name = !string.IsNullOrEmpty(sub.sku) ? sub.sku : sub.id;
                    if (!string.IsNullOrEmpty(name))
                        names.Add(name + (sub.is_active ? " (active" + (sub.is_cancelling ? ", cancelling)" : ")") : " (inactive)"));
                }
            }
            return active + " active / " + subs.Count + " · " + string.Join(", ", names.ToArray());
        }

        private static string SummariseRoomSubscriptions(SubscriptionsByPlayerMap map)
        {
            if (map == null || map.Count == 0)
                return "Nobody in the room has a Mothership subscription (or no IDs were published).";

            var byId = new Dictionary<string, string>(StringComparer.Ordinal);
            List<NetPlayer> players = PlayerActions.GetPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                string id = null;
                try { id = players[i].MothershipId; } catch { }
                if (!string.IsNullOrEmpty(id)) byId[id] = PlayerActions.SafeName(players[i]);
            }

            var lines = new List<string>();
            int shown = 0;
            foreach (string id in map.Keys)
            {
                SubscriptionsVector subs = map[id];
                string name;
                if (!byId.TryGetValue(id, out name)) name = id;
                string active = "none";
                if (subs != null)
                {
                    var skus = new List<string>();
                    for (int i = 0; i < subs.Count; i++)
                    {
                        Subscription sub = subs[i];
                        if (sub != null && sub.is_active && !string.IsNullOrEmpty(sub.sku)) skus.Add(sub.sku);
                    }
                    if (skus.Count > 0) active = string.Join("/", skus.ToArray());
                }
                lines.Add(name + ": " + active);
                if (++shown >= 4) break;
            }
            return string.Join(" · ", lines.ToArray());
        }

        private static string SummariseTracks(UserHydratedProgressionTrackVector tracks)
        {
            if (tracks == null || tracks.Count == 0) return "No progression tracks.";

            var lines = new List<string>();
            for (int i = 0; i < tracks.Count && i < 6; i++)
            {
                UserHydratedProgressionTrackResponse track = tracks[i];
                if (track == null || track.Track == null) continue;
                int max = track.Track.maximum;
                lines.Add(track.Track.name + ": " + track.Progress + (max > 0 ? "/" + max : string.Empty) +
                          (string.IsNullOrEmpty(track.CurrentLevelName) ? string.Empty : " (" + track.CurrentLevelName + ")"));
            }
            return tracks.Count + " tracks · " + string.Join(" · ", lines.ToArray());
        }

        private static string SummariseTrees(UserHydratedProgressionTreeVector trees)
        {
            if (trees == null || trees.Count == 0) return "No progression trees.";

            var lines = new List<string>();
            int unlocked = 0;
            int total = 0;
            for (int i = 0; i < trees.Count; i++)
            {
                UserHydratedProgressionTreeResponse tree = trees[i];
                if (tree == null) continue;
                UserHydratedNodeVector nodes = tree.Nodes;
                int count = nodes != null ? nodes.Count : 0;
                int open = 0;
                for (int n = 0; n < count; n++)
                {
                    UserHydratedNodeDefinition node = nodes[n];
                    if (node != null && node.unlocked) open++;
                }
                unlocked += open;
                total += count;
                if (i < 5)
                {
                    string name = tree.Tree != null ? tree.Tree.name : "tree " + i;
                    lines.Add(name + " " + open + "/" + count);
                }
            }
            return unlocked + "/" + total + " nodes · " + string.Join(" · ", lines.ToArray());
        }

        // ───────────────────────── plumbing ─────────────────────────

        private static bool Ready(string what)
        {
            try
            {
                if (!MothershipClientApiUnity.IsEnabled())
                {
                    SetStatus("Mothership is disabled on this build.");
                    return false;
                }
                if (!MothershipClientContext.IsClientLoggedIn())
                {
                    SetStatus("Not signed in to Mothership yet (the game signs in after PlayFab).");
                    return false;
                }
                return true;
            }
            catch (Exception exception)
            {
                SetStatus("Mothership unavailable for " + what + ": " + exception.Message);
                return false;
            }
        }

        private static Action<MothershipError, int> Fail(string what)
        {
            return delegate(MothershipError error, int code)
            {
                string message = error != null && !string.IsNullOrEmpty(error.Message)
                    ? error.Message
                    : "code " + code;
                SetStatus(what + " failed: " + message);
            };
        }

        private static string Field(string value)
        {
            return string.IsNullOrEmpty(value) ? "?" : value;
        }

        private static string Trim(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            value = value.Replace('\n', ' ').Replace('\r', ' ').Trim();
            return value.Length <= max ? value : value.Substring(0, max - 1) + "…";
        }

        private static void SetStatus(string text) { lock (Gate) _status = text; }
        private static void SetInventory(string text) { lock (Gate) _inventory = text; }
        private static void SetMerged(string text) { lock (Gate) _merged = text; }
        private static void SetSubscriptions(string text) { lock (Gate) _subscriptions = text; }
        private static void SetRoomSubscriptions(string text) { lock (Gate) _roomSubscriptions = text; }
        private static void SetTracks(string text) { lock (Gate) _tracks = text; }
        private static void SetTrees(string text) { lock (Gate) _trees = text; }
        private static void SetUserData(string text) { lock (Gate) _userData = text; }
    }
}
