using System;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Game
{
    /// <summary>
    /// 20-player lobbies the official way: in a Virtual Stump (custom map /
    /// modded) room, the host can resize the room with the game's own
    /// RoomSystem.TrySetVStumpRoomSize. The game checks the map allows it
    /// (some maps cap rooms at 10) and the anticheat expects that size, so
    /// nothing gets reported. Outside Virtual Stump it does nothing.
    /// (RoomSystem is internal to the game, so it is reached by reflection.)
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class RoomSizeMod : Mod
    {
        private static readonly Type Room = AccessTools.TypeByName("RoomSystem");
        private static readonly MethodInfo IsVStump = Room != null ? AccessTools.PropertyGetter(Room, "IsVStumpRoom") : null;
        private static readonly MethodInfo CanSet = Room != null ? AccessTools.Method(Room, "CanSetVStumpRoomSize") : null;
        private static readonly MethodInfo TrySet = Room != null ? AccessTools.Method(Room, "TrySetVStumpRoomSize") : null;
        private static readonly MethodInfo IsHost = Room != null ? AccessTools.Method(Room, "IsLocalPlayerVStumpRoomHost") : null;
        private static readonly MethodInfo CanLarge = Room != null ? AccessTools.Method(Room, "CanLocalPlayerHaveLargeVStumpRoom") : null;
        private static readonly MethodInfo MapCap = Room != null ? AccessTools.Method(Room, "GetVStumpMapTierCap") : null;

        private float _size = 20f;

        public RoomSizeMod()
        {
            Name = "Room Size (Virtual Stump)";
            isToggle = false;
            AddSetting(ModSetting.Info("status", "Room", "Virtual Stump room, host and the map's size cap", Status));
            AddSetting(ModSetting.Slider("size", "Players", "Room size to set (the map decides the max)", 2f, 20f,
                () => _size, v => _size = Mathf.Round(v), v => Mathf.RoundToInt(v) + " players"));
            AddSetting(ModSetting.Button("apply", "Set room size", "Resize this Virtual Stump room (host only)", "Set", Execute));
        }

        public override void Execute()
        {
            if (TrySet == null || CanSet == null || IsVStump == null)
            {
                ModKit.Notify("Room Size", "This game version has no room-size option");
                return;
            }
            byte size = (byte)Mathf.Clamp(Mathf.RoundToInt(_size), 2, 20);
            try
            {
                if (!(bool)IsVStump.Invoke(null, null))
                {
                    ModKit.Notify("Room Size", "Only works in a Virtual Stump (custom map) room");
                    return;
                }
                // The two lines that matter: ask the game, then let it resize.
                object[] args = { size, null };
                if (!(bool)CanSet.Invoke(null, args))
                {
                    string reason = args[1] as string;
                    ModKit.Notify("Room Size", "The game refused " + size + ": " + (string.IsNullOrEmpty(reason) ? "not allowed here" : reason));
                    return;
                }
                bool ok = (bool)TrySet.Invoke(null, new object[] { size });
                ModKit.Notify("Room Size", ok ? "Room is now " + size + " players" : "The game refused the new size");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Nonsense] Room size: " + (e.InnerException ?? e).Message);
            }
        }

        private static string Status()
        {
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return "Not in a room";
            try
            {
                if (IsVStump == null || !(bool)IsVStump.Invoke(null, null)) return "Not a Virtual Stump room";
                string host = IsHost != null && (bool)IsHost.Invoke(null, null) ? "you are host" : "you are not host";
                string cap = MapCap != null ? " · map cap " + MapCap.Invoke(null, null) : string.Empty;
                string large = string.Empty;
                if (CanLarge != null)
                {
                    object[] args = { null };
                    bool ok = (bool)CanLarge.Invoke(null, args);
                    string reason = args[0] as string;
                    large = ok ? " · 20 allowed" : " · 20 not allowed" + (string.IsNullOrEmpty(reason) ? string.Empty : " (" + reason + ")");
                }
                return host + cap + large;
            }
            catch
            {
                return "Unknown";
            }
        }


        public static void idk()
        {
            
        }

    }
}
