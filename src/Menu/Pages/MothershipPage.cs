using NonsenseMenu.Mods.Player;
using NonsenseMenu.UI;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Mothership tab: the game's own backend (AA.Mothership.dll). It shows who
    /// the client is signed in as, then exposes the calls the SDK actually lets a
    /// client make: inventory, subscriptions, progression, user data and the
    /// notification socket. Network holds the changes that reach the room (Photon
    /// nickname, the mothershipId player property, the outfit RPC); Spoof holds
    /// menu-only labels and the cosmetic unlock; Manipulate writes only your own
    /// account's user data.
    /// </summary>
    internal static class MothershipPage
    {
        internal static NonsensePage Build()
        {
            var page = new NonsensePage("Mothership",
                "Gorilla Tag's own account service: identity, inventory and user data",
                NonsenseIcon.Cube);

            page.Section("Connection", "AA.Mothership is the backend the game uses for accounts, inventory and progression")
                .InTab("Overview")
                .LiveLabel("Service", "Is the Mothership SDK enabled in this build?",
                    () => MothershipActions.Enabled ? "Enabled" : "Disabled or still starting")
                .LiveLabel("Sign-in", "Auth token the game holds after PlayFab login", () => MothershipActions.AccountLine)
                .LiveLabel("Build", "Title, environment and deployment this client is on", () => MothershipActions.BuildLine)
                .LiveLabel("Endpoint", "Backend URL the client is talking to", () => MothershipActions.EndpointLine)
                .Button("Refresh everything", "Inventory, subscriptions, progression and room subscriptions", "Refresh",
                    MothershipActions.RefreshAll)
                .Button("Copy Mothership ID", "Your account ID on the backend", "Copy ID",
                    MothershipActions.CopyAccountId, false)
                .LiveLabel("Last action", "Most recent request, result or error", () => MothershipActions.StatusText);

            page.Section("Account", "Who this client is signed in as")
                .InTab("Overview")
                .LiveLabel("Mothership ID", "Your backend account ID (requests always use the real one)",
                    () => MothershipActions.AccountIdDisplay)
                .LiveLabel("Session", "Current Mothership session", () => MothershipActions.SessionLine)
                .Label("Other players", "Their IDs only exist if their client publishes one",
                    "custom property");

            page.Section("Room players", "Mothership IDs published by the people in your room")
                .InTab("Overview")
                .LiveLabel("Roster", "Name and published Mothership ID", () => MothershipActions.RoomPlayersText)
                .Button("Fetch room subscriptions", "Who in this room has an active subscription", "Fetch",
                    MothershipActions.RefreshRoomSubscriptions)
                .LiveLabel("Room subscriptions", "Per-player active subscription SKUs", () => MothershipActions.RoomSubscriptionsText);

            page.Section("Inventory", "What your account owns on the backend")
                .InTab("Inventory")
                .LiveLabel("My inventory", "Entitlements per linked platform", () => MothershipActions.InventoryText)
                .Button("Fetch my inventory", "Read entitlements and quantities from Mothership", "Fetch",
                    MothershipActions.RefreshInventory)
                .TextField("Player Mothership ID", "Fetch another player's merged inventory", "mothership-player-id", 64,
                    () => MothershipActions.MergedTarget, value => MothershipActions.MergedTarget = value)
                .Button("Fetch player inventory", "Merged entitlements for the ID above", "Fetch",
                    MothershipActions.RefreshMergedInventory)
                .LiveLabel("Player inventory", "Result for the ID above", () => MothershipActions.MergedText);

            page.Section("Subscriptions", "Fan club and other recurring entitlements")
                .InTab("Inventory")
                .LiveLabel("My subscriptions", "Every subscription on your account", () => MothershipActions.SubscriptionsText)
                .Button("Fetch subscriptions", "Refresh your subscription list", "Fetch",
                    MothershipActions.RefreshSubscriptions);

            page.Section("Progression", "Track and tree progress stored on your account")
                .InTab("Inventory")
                .LiveLabel("Tracks", "Values and current level per track", () => MothershipActions.TracksText)
                .LiveLabel("Trees", "Unlocked nodes per progression tree", () => MothershipActions.TreesText)
                .Button("Fetch progression", "Read tracks and trees from Mothership", "Fetch",
                    MothershipActions.RefreshProgression);

            page.Section("User data", "Read key/value data from any account, write to your own")
                .InTab("Manipulate")
                .TextField("Key", "Type a key, or use one of the game key buttons below", "key_name", 64,
                    () => MothershipActions.UserDataKey, value => MothershipActions.UserDataKey = value)
                .TextField("Target ID", "Blank reads your own account", "mothership-player-id", 64,
                    () => MothershipActions.UserDataTarget, value => MothershipActions.UserDataTarget = value)
                .Button("Read value", "Fetch this key from the target account", "Read",
                    MothershipActions.FetchUserData)
                .LiveLabel("Value", "Last value read", () => MothershipActions.UserDataText)
                .TextField("New value", "Only ever written to your own account", "value", 256,
                    () => MothershipActions.UserDataNewValue, value => MothershipActions.UserDataNewValue = value)
                .Button("Write to my account", "Set the key above, then read it back to confirm", "Write",
                    MothershipActions.WriteUserData, false)
                .LiveLabel("Write history", "Last five writes from this menu", () => MothershipActions.WriteHistoryText);

            page.Section("Game keys", "Keys Gorilla Tag itself uses, read from the running game")
                .InTab("Manipulate")
                .Button("Saved outfits key", "The key the game stores your saved outfits under", "Use",
                    MothershipActions.UseOutfitsKey, false)
                .Button("Daily rewards key", "The key the game records claimed rewards under", "Use",
                    MothershipActions.UseRewardsKey, false)
                .Button("Supporter bundle key", "The key the game records the bundle grant under", "Use",
                    MothershipActions.UseBundleKey, false)
                .Label("What it does", "Fills the Key field; nothing is read or written until you press Read or Write",
                    "fills the key field");

            page.Section("Local preview", "Describe your account as fully owned without touching the server")
                .InTab("Manipulate")
                .Label("Honesty note", "These change what this tab prints, nothing else: no server calls, no rig changes",
                    "display only")
                .Toggle("Inventory preview", "Show inventory, subscriptions and progression as fully owned in this tab",
                    () => SpoofState.PreviewAllOwned, value => SpoofState.PreviewAllOwned = value)
                .Toggle("Pair with cosmetic spoof", "Actually wear the items in your own game (Spoof tab)",
                    () => MothershipActions.CosmeticSpoof, MothershipActions.SetCosmeticSpoof);

            page.Section("Notifications", "The push socket the game keeps open")
                .InTab("Manipulate")
                .LiveLabel("Socket", "Listen for Mothership push messages",
                    () => MothershipActions.Listening ? "Listening" : "Not listening",
                    () => MothershipActions.Listening)
                .LiveLabel("Messages", "Newest message received while listening", () => MothershipActions.NotificationsText)
                .Toggle("Notifications socket", "Subscribe to Mothership push messages (the game normally opens it at login)",
                    () => MothershipActions.Listening,
                    value =>
                    {
                        if (value != MothershipActions.Listening) MothershipActions.ToggleNotifications();
                    });

            // ───────────────────────── network ─────────────────────────
            // These change your real Photon player, so the room sees them.

            page.Section("Room nickname", "Your Photon name, read by every client in the room")
                .InTab("Network")
                .TextField("Nickname", "Applied on Apply; lives on your Photon player, not on your account",
                    "nickname", 24,
                    () => SpoofState.NicknameDraft, SpoofState.SetNicknameDraft)
                .Button("Apply to room", "Send this nickname to everyone in the room", "Apply",
                    MothershipActions.ApplyNetworkNickname)
                .Button("Restore real name", "Put your original nickname back", "Restore",
                    MothershipActions.RestoreNetworkNickname, false)
                .LiveLabel("Current", "What the room reads from your player", () => MothershipActions.NetworkNicknameLine)
                .Label("Not saved", "Photon drops the custom nickname when you restart the game", "this session");

            page.Section("Share Mothership ID", "Your player's own mothershipId property")
                .InTab("Network")
                .Toggle("Publish to room", NonsenseMenu.Mods.BanWarning.Short + " Sets mothershipId on your Photon player",
                    () => SpoofState.ShareIdToRoom, MothershipActions.SetShareId)
                .Button("Publish now", "Re-send after joining a room", "Publish",
                    MothershipActions.RepublishShareId, false)
                .LiveLabel("Published", "What other players read for you", () => MothershipActions.ShareIdLine)
                .Label("Which ID", "The display ID from Spoof if you set one, otherwise your real Mothership ID",
                    "display ID, else real");

            page.Section("Outfit others see", "Sent through the game's own outfit RPC")
                .InTab("Network")
                .Button("Send worn outfit", "Broadcast what you are wearing right now to the room", "Send",
                    MothershipActions.BroadcastOutfit, false)
                .Label("Spoofed items", "Items unlocked by the cosmetic spoof are sent like any other worn item",
                    "visible to the room");

            // ───────────────────────── spoof (local) ─────────────────────────

            page.Section("Cosmetics", "The existing Spoof All Cosmetics mod, as a switch")
                .InTab("Spoof")
                .Toggle("Spoof all cosmetics", "Unlock every cosmetic in your own game so you can wear it",
                    () => MothershipActions.CosmeticSpoof, MothershipActions.SetCosmeticSpoof)
                .Label("Who sees it", "The unlock is local; what you actually wear is sent by the game like normal",
                    "wear → room");

            page.Section("Menu name", "A name only this menu shows")
                .InTab("Spoof")
                .TextField("Name", "Shown in the info line and the sidebar card; empty = your real name",
                    "your name", 24,
                    () => SpoofState.DisplayName, value => SpoofState.SetName(value))
                .Button("Clear name", "Go back to showing your real name", "Clear", SpoofState.ClearName, false)
                .LiveLabel("Shows as", "What the menu prints for you", () => SpoofState.NameLine)
                .Label("Not sent", "Your Photon nickname, account and what other players see stay unchanged",
                    "local only");

            page.Section("Mothership ID", "A fake ID only this tab shows")
                .InTab("Spoof")
                .TextField("Display ID", "Shown in the Account row; fetches still use your real ID",
                    "mothership-player-id", 64,
                    () => SpoofState.MothershipIdDisplay, value => SpoofState.SetMothershipId(value))
                .Button("Clear ID", "Go back to showing your real ID", "Clear",
                    SpoofState.ClearMothershipId, false)
                .LiveLabel("Shows as", "What the Account row prints", () => SpoofState.IdLine)
                .Label("Fetches", "Never spoofed: inventory, subscriptions and user data always use the real token",
                    "real ID")
                .Label("Room sharing", "If Publish to room is on, this ID is what other players read for you",
                    "label only");

            page.Section("Environment", "The title and deployment this session was built for")
                .InTab("Spoof")
                .LiveLabel("This session", "Title, environment and deployment", () => MothershipActions.BuildLine)
                .LiveLabel("Base URL", "Endpoint the client is talking to", () => MothershipActions.EndpointLine)
                .Button("Copy environment", "Put title, environment and deployment on the clipboard", "Copy",
                    MothershipActions.CopyEnvironment, false)
                .Label("Retargeting", "The SDK builds its client, token and socket once at login; changing these now would send your session somewhere else",
                    "not supported");

            return page;
        }
    }
}
