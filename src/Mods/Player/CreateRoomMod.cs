using System;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using ExitGames.Client.Photon;
using GorillaNetworking;
using GorillaTagScripts;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Create Room: makes a room with the name you type and drops you into it.
    /// Public rooms show in the browser and anyone can join; private rooms only
    /// let in people who know the name. Max players sets the size. The room
    /// copies your current game mode, platform, queue and language so it behaves
    /// like a normal room.
    /// </summary>
    [ModCategory("Player")]
    public sealed class CreateRoomMod : Mod
    {
        private static readonly string[] Visibility = { "Public", "Private" };

        private string _roomName = "NONSENSE";
        private int _visibility;     // 0 public, 1 private
        private int _maxPlayers = 10;

        public CreateRoomMod()
        {
            Name = "Create Room";
            isToggle = false;

            AddSetting(ModSetting.Text("name", "Room name", "The name of the room to create, then press Run",
                () => _roomName, value => _roomName = (value ?? string.Empty).ToUpperInvariant()));
            AddSetting(ModSetting.Dropdown("visibility", "Visibility", "Public shows in the browser; private is name-only",
                Visibility, () => _visibility, value => _visibility = Mathf.Clamp(value, 0, Visibility.Length - 1)));
            AddSetting(ModSetting.Stepper("max", "Max players", "How many players the room holds",
                2, 200, () => _maxPlayers, value => _maxPlayers = Mathf.Clamp(value, 2, 200)));
        }

        public override void Execute()
        {
            string name = (_roomName ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(name))
            {
                ModKit.Notify("Create Room", "Open settings (gear) to enter a room name first.");
                return;
            }

            try
            {
                PhotonNetworkController controller = PhotonNetworkController.Instance;
                NetworkSystem network = NetworkSystem.Instance;
                if (controller == null || network == null)
                {
                    ModKit.Notify("Create Room", "Networking is not ready yet.");
                    return;
                }

                bool isPublic = _visibility == 0;
                var config = new RoomConfig
                {
                    createIfMissing = true,
                    isJoinable = true,
                    isPublic = isPublic,
                    MaxPlayers = (byte)Mathf.Clamp(_maxPlayers, 2, 200),
                    CustomProps = BuildProps(controller)
                };

                SetJoinTypeSolo(controller);
                network.ConnectToRoom(name, config, -1);   // fire and forget; the game drives the join

                ModKit.Notify("Create Room", "Creating " + (isPublic ? "public" : "private") + " room: " + name);
                Plugin.Log?.LogInfo("Nonsense Create Room: " + name + " (" + (isPublic ? "public" : "private") + ", max " + config.MaxPlayers + ")");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError("Nonsense Create Room failed: " + ex.Message);
                ModKit.Notify("Create Room", "Create failed: " + ex.Message);
            }
        }

        /// <summary>
        /// The room properties a normal room carries, read from your current
        /// session so the room joins the right pool. Each one falls back safely.
        /// </summary>
        private static Hashtable BuildProps(PhotonNetworkController controller)
        {
            var props = new Hashtable();

            string gameMode = null;
            try { gameMode = controller.currentJoinTrigger != null ? controller.currentJoinTrigger.GetFullDesiredGameModeString() : null; }
            catch { }
            props["gameMode"] = string.IsNullOrEmpty(gameMode) ? "forest|DEFAULT|Casual" : gameMode;

            try { if (_platformTag != null) props["platform"] = _platformTag.GetValue(controller) as string; } catch { }
            try { if (GorillaComputer.instance != null) props["queueName"] = GorillaComputer.instance.currentQueue; } catch { }
            try { props["language"] = LocalisationManager.CurrentLanguage.ToString(); } catch { }
            try { props["fan_club"] = SubscriptionManager.IsLocalSubscribed().ToString().ToLower(); } catch { }

            return props;
        }

        // currentJoinType and platformTag are non-public on PhotonNetworkController.
        private static readonly FieldInfo _joinType = AccessTools.Field(typeof(PhotonNetworkController), "currentJoinType");
        private static readonly FieldInfo _platformTag = AccessTools.Field(typeof(PhotonNetworkController), "platformTag");

        private static void SetJoinTypeSolo(PhotonNetworkController controller)
        {
            try { _joinType?.SetValue(controller, JoinType.Solo); } catch { }
        }
    }
}
