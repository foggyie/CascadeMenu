using System;
using System.Collections.Generic;
using NonsenseMenu.Menu;
using UnityEngine;

namespace NonsenseMenu.Mods.Core
{
    /// <summary>
    /// Modded Protection: one setting (Settings → Safety), off by default.
    ///
    /// Off: every mod works in public, private and modded lobbies.
    /// On:  gameplay-changing mods only run in modded lobbies.
    ///
    /// Gorilla Tag marks modded rooms by putting "MODDED" in the room's game
    /// mode string. With protection on, in any other room (public or private)
    /// the guard:
    ///  - refuses to switch risky mods on (menu, keybind or Run button),
    ///  - pauses risky mods that are already running, and
    ///  - resumes exactly those mods when you are back in a modded room or
    ///    leave the room.
    /// Not being in a room at all counts as safe: nobody else can see you.
    ///
    /// "Risky" = anything that moves you differently, shows players through
    /// walls, or touches other players / the network. Overlays, menu and
    /// desktop tweaks, performance options, Snake and cosmetic visuals stay
    /// available everywhere.
    /// </summary>
    internal static class ModdedRoomGuard
    {
        private static readonly HashSet<string> LockedCategories = new HashSet<string>(StringComparer.Ordinal)
        {
            "Movement", "Flight", "Game"
        };

        // Protective or read-only mods inside locked categories.
        private static readonly HashSet<string> ExemptNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "Local Rig Guard", "No Quit Box (Safe Boundary)", "Size Changer Info", "List Size Changers"
        };

        // Risky mods that live in otherwise-safe categories.
        private static readonly HashSet<string> LockedNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "Custom Property", "FPS & Ping Spoofer", "Follow Nearest Player", "Teleport Gun Enhanced",
            "Teleport To Nearest", "Teleport To Random", "Cycle Through Players", "Network Triggers Off",
            "GunLib", "Object Enabler & Disabler", "NonsenseConstruction",
            "Ghost", "Invisible"
        };

        // Wallhack-style information.
        private static readonly HashSet<string> EspNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "Player Boxes", "Player Chams", "Player Markers", "Player Skeleton", "Player Tracers", "Body Estimation",
            "Pulse Radar"
        };

        private static readonly List<Mod> Suspended = new List<Mod>();
        private static float _nextCheck;
        private static bool _inRoom;
        private static bool _inModdedRoom;
        private static bool _wasLocked;

        private static MenuConfig Config
        {
            get
            {
                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                return menu != null ? menu.Config : null;
            }
        }

        /// <summary>Modded Protection (Settings → Safety). Off = everything works everywhere.</summary>
        internal static bool Enabled
        {
            get
            {
                MenuConfig config = Config;
                return config != null && config.ModdedProtection.Value;
            }
        }

        internal static bool InRoom
        {
            get { Refresh(false); return _inRoom; }
        }

        internal static bool InModdedRoom
        {
            get { Refresh(false); return _inModdedRoom; }
        }

        /// <summary>True in a public or private (non-modded) room while protection is on.</summary>
        internal static bool Locked
        {
            get
            {
                Refresh(false);
                return Enabled && _inRoom && !_inModdedRoom;
            }
        }

        /// <summary>Movement, flight, noclip and the gun controllers check this.</summary>
        internal static bool GameplayLocked
        {
            get { return Locked; }
        }

        /// <summary>The ESP renderer checks this.</summary>
        internal static bool EspLocked
        {
            get { return Locked; }
        }

        internal static bool IsRisky(Mod mod)
        {
            if (mod == null) return false;
            string name = mod.Name ?? string.Empty;
            if (ExemptNames.Contains(name)) return false;
            if (EspNames.Contains(name) || LockedNames.Contains(name)) return true;
            return LockedCategories.Contains(ModRegistry.CategoryOf(mod));
        }

        internal static bool Blocks(Mod mod)
        {
            return Locked && IsRisky(mod);
        }

        /// <summary>
        /// Call before switching a mod on. Returns true (and tells the user)
        /// when the switch must be refused.
        /// </summary>
        internal static bool Refuse(Mod mod)
        {
            if (!Blocks(mod)) return false;
            Notify("Modded rooms only", "\"" + mod.Name + "\" only works in modded lobbies.");
            return true;
        }

        /// <summary>Forget paused mods (Panic Stop / Disable all).</summary>
        internal static void ClearSuspended()
        {
            Suspended.Clear();
        }

        /// <summary>Called every frame from <see cref="ModRegistry.Tick"/>.</summary>
        internal static void Tick(IReadOnlyList<Mod> mods)
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;
            Refresh(true);

            bool locked = Enabled && _inRoom && !_inModdedRoom;

            if (locked)
            {
                int paused = 0;
                for (int i = 0; i < mods.Count; i++)
                {
                    Mod mod = mods[i];
                    if (mod == null || !IsRisky(mod)) continue;
                    bool running = mod.isToggle ? mod.IsActive : false;
                    if (!running) continue;

                    try
                    {
                        Mod.PauseOnly = true;
                        mod.SetActive(false);
                        mod.SetEnabled(false);
                    }
                    catch (Exception exception)
                    {
                        Plugin.Log?.LogWarning("Modded room guard could not pause \"" + mod.Name + "\": " + exception.Message);
                    }
                    finally
                    {
                        Mod.PauseOnly = false;
                    }
                    if (!Suspended.Contains(mod)) Suspended.Add(mod);
                    paused++;
                }

                if (!_wasLocked && paused > 0)
                {
                    Notify("Modded Protection", "Paused " + paused + (paused == 1 ? " mod" : " mods") +
                        ". They come back in a modded room.");
                }
            }
            else if (Suspended.Count > 0)
            {
                int resumed = 0;
                for (int i = 0; i < Suspended.Count; i++)
                {
                    Mod mod = Suspended[i];
                    if (mod == null || mod.IsActive) continue;
                    try
                    {
                        mod.SetEnabled(true);
                        if (mod.isToggle) mod.SetActive(true);
                        resumed++;
                    }
                    catch (Exception exception)
                    {
                        Plugin.Log?.LogWarning("Modded room guard could not resume \"" + mod.Name + "\": " + exception.Message);
                    }
                }
                Suspended.Clear();
                if (resumed > 0)
                {
                    Notify(_inModdedRoom ? "Modded lobby" : "Left the lobby",
                        "Resumed " + resumed + (resumed == 1 ? " mod." : " mods."));
                }
            }

            _wasLocked = locked;
        }

        internal static string Status()
        {
            Refresh(false);
            if (!_inRoom) return "Not in a room · everything allowed";
            if (_inModdedRoom) return "Modded lobby · everything allowed";
            if (!Enabled) return "Public / private lobby · everything allowed";
            return "Public / private lobby · protected, " + Suspended.Count + " paused";
        }

        private static void Refresh(bool force)
        {
            if (!force && Time.unscaledTime < _nextCheck) return;
            try
            {
                NetworkSystem network = NetworkSystem.Instance;
                _inRoom = network != null && network.InRoom;
                string mode = _inRoom ? network.GameModeString : null;
                _inModdedRoom = _inRoom && !string.IsNullOrEmpty(mode) &&
                                mode.IndexOf("MODDED", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                // Unknown state: treat as public so the lock fails safe.
                _inModdedRoom = false;
            }
        }

        private static void Notify(string title, string message)
        {
            try
            {
                NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
                if (menu != null) menu.ShowToast(title, message);
                else ModKit.Notify(title, message);
            }
            catch { }
        }
    }
}
