using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using UnityEngine;

// Accounts manager and room info for the PhotonBots page.
// The accounts live in BepInEx\config\accounts.txt. A switched-off account stays in
// the file as "#off <line>": the engine skips comment lines, so it simply is not used.
namespace NonsenseMenu.Mods.PhotonBots
{
    internal sealed class AccountEntry
    {
        internal string Raw;
        internal string User;
        internal string Kind;
        internal bool On;
    }

    /// <summary>Reads and edits accounts.txt for the manager.</summary>
    internal static class AccountStore
    {
        private const string OffPrefix = "#off ";
        private static readonly List<AccountEntry> _cache = new List<AccountEntry>();
        private static float _loadedAt = -10f;

        internal static List<AccountEntry> All()
        {
            if (Time.unscaledTime - _loadedAt > 1f) Reload();
            return _cache;
        }

        internal static void Reload()
        {
            _loadedAt = Time.unscaledTime;
            _cache.Clear();
            try
            {
                BotHost.AccountLines(); // makes the template when the file is missing
                foreach (string line in File.ReadAllLines(BotHost.AccountsFile))
                {
                    AccountEntry e = Parse(line);
                    if (e != null) _cache.Add(e);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning("[PhotonBots] accounts read failed: " + ex.Message);
            }
        }

        private static AccountEntry Parse(string raw)
        {
            string t = raw.Trim();
            bool on = true;
            if (t.StartsWith(OffPrefix, StringComparison.Ordinal))
            {
                on = false;
                t = t.Substring(OffPrefix.Length).Trim();
            }
            else if (t.Length == 0 || t.StartsWith("#", StringComparison.Ordinal))
            {
                return null;
            }
            if (t.Length == 0) return null;

            int colon = t.IndexOf(':');
            int dot = t.IndexOf('.');
            string user;
            string kind;
            if (colon > 0 && (dot < 0 || colon < dot))
            {
                user = t.Substring(0, colon);
                kind = t.IndexOf(':', colon + 1) > 0 ? "password + Steam Guard" : "password";
            }
            else if (dot > 0)
            {
                user = t.Substring(0, dot);
                kind = "QR sign-in";
            }
            else
            {
                user = t;
                kind = "file";
            }
            return new AccountEntry { Raw = raw, User = user, Kind = kind, On = on };
        }

        /// <summary>Rewrites the file after the edit. Keeps one copy of the old file next to it (accounts.txt.bak).</summary>
        private static bool Edit(Func<List<string>, bool> change)
        {
            try
            {
                string file = BotHost.AccountsFile;
                BotHost.AccountLines();
                var lines = new List<string>(File.ReadAllLines(file));
                if (!change(lines)) return false;
                File.Copy(file, file + ".bak", true);
                File.WriteAllLines(file, lines.ToArray());
                _loadedAt = -10f;
                return true;
            }
            catch (Exception ex)
            {
                BotHost.AddLog("Could not change accounts.txt: " + ex.Message);
                return false;
            }
        }

        private static int Find(List<string> lines, AccountEntry e)
        {
            return lines.FindIndex(l => l == e.Raw);
        }

        internal static bool SetOn(AccountEntry e, bool on)
        {
            return Edit(lines =>
            {
                int i = Find(lines, e);
                if (i < 0) return false;
                string t = lines[i].Trim();
                if (t.StartsWith(OffPrefix, StringComparison.Ordinal)) t = t.Substring(OffPrefix.Length).Trim();
                lines[i] = on ? t : OffPrefix + t;
                return true;
            });
        }

        internal static bool Remove(AccountEntry e)
        {
            return Edit(lines =>
            {
                int i = Find(lines, e);
                if (i < 0) return false;
                lines.RemoveAt(i);
                return true;
            });
        }

        internal static bool Add(string user, string password, string secret, out string problem)
        {
            problem = null;
            user = (user ?? string.Empty).Trim();
            password = password ?? string.Empty;
            secret = (secret ?? string.Empty).Trim();
            if (user.Length == 0 || password.Length == 0)
            {
                problem = "Type the Steam username and password first.";
                return false;
            }
            if (user.IndexOfAny(new[] { ':', ' ', '#', '.', '\\', '/' }) >= 0)
            {
                problem = "A Steam username has no spaces, dots, colons or slashes.";
                return false;
            }
            if (password.IndexOfAny(new[] { ':', '\r', '\n' }) >= 0 || secret.IndexOfAny(new[] { ':', '\r', '\n', ' ' }) >= 0)
            {
                problem = "Passwords with a colon cannot go in accounts.txt; use Sign in with QR for that account.";
                return false;
            }
            foreach (AccountEntry e in All())
            {
                if (string.Equals(e.User, user, StringComparison.OrdinalIgnoreCase))
                {
                    problem = user + " is already in accounts.txt.";
                    return false;
                }
            }
            string line = user + ":" + password + (secret.Length > 0 ? ":" + secret : string.Empty);
            bool ok = Edit(lines =>
            {
                lines.Add(line);
                return true;
            });
            if (!ok) problem = "Could not write accounts.txt.";
            return ok;
        }
    }

    /// <summary>
    /// List the accounts with their state, switch them on or off, remove them, add new
    /// ones with a password or with the QR sign-in.
    /// </summary>
    [ModCategory("PhotonBots")]
    public sealed class AccountsManagerMod : Mod
    {
        private int _picked;
        private string _user = string.Empty;
        private string _pass = string.Empty;
        private string _secret = string.Empty;
        private float _removeArmed = -10f;

        public AccountsManagerMod()
        {
            Name = "Accounts Manager";
            isToggle = false;

            AddSetting(ModSetting.Info("pb_acc_count", "Accounts", "How many accounts are in accounts.txt",
                () => Summary(), () => AccountStore.All().Count == 0));
            AddSetting(ModSetting.Info("pb_acc_list", "List", "Every account: on / off and what it is doing now",
                () => BotHost.Short(Lines(), 10)));

            // Pick one
            AddSetting(ModSetting.Info("pb_acc_sel", "Selected", "Pick with Prev / Next",
                () => Selected() == null ? "-" : Describe(Selected())));
            AddSetting(ModSetting.Button("pb_acc_prev", "Previous account", "Select the previous account", "Prev", () => _picked--));
            AddSetting(ModSetting.Button("pb_acc_next", "Next account", "Select the next account", "Next", () => _picked++));
            AddSetting(ModSetting.Button("pb_acc_toggle", "Switch on / off", "Use or skip the selected account (a skipped one stays in the file)", "Switch",
                () => SwitchSelected()));
            AddSetting(ModSetting.Button("pb_acc_remove", "Remove account", "Deletes the selected account line; press twice within 5 s (a copy is kept as accounts.txt.bak)", "Remove",
                () => Remove()));
            AddSetting(ModSetting.Button("pb_acc_all_on", "All on", "Use every account", "All on",
                () => SetAll(true)));
            AddSetting(ModSetting.Button("pb_acc_all_off", "All off", "Skip every account", "All off",
                () => SetAll(false)));

            // Add one
            AddSetting(ModSetting.Text("pb_acc_user", "Username", "Steam account name",
                () => _user, v => _user = v ?? string.Empty));
            AddSetting(ModSetting.Text("pb_acc_pass", "Password", "Steam password (saved only in accounts.txt)",
                () => _pass.Length == 0 ? string.Empty : new string('*', _pass.Length), v =>
                {
                    // the box shows stars; only a fresh entry replaces the password
                    if (!string.IsNullOrEmpty(v) && v.Trim('*').Length > 0) _pass = v;
                    else if (string.IsNullOrEmpty(v)) _pass = string.Empty;
                }));
            AddSetting(ModSetting.Text("pb_acc_secret", "Steam Guard secret", "Optional shared secret for automatic Steam Guard codes",
                () => _secret, v => _secret = v ?? string.Empty));
            AddSetting(ModSetting.Button("pb_acc_add", "Add account", "Adds username:password to accounts.txt", "Add",
                () => Add()));
            AddSetting(ModSetting.Button("pb_acc_qr", "Add with QR", "Shows a QR code to scan with the Steam mobile app", "QR",
                () => QrCodeWindow.Open()));
            AddSetting(ModSetting.Button("pb_acc_open", "Show accounts.txt", "Opens File Explorer at BepInEx\\config\\accounts.txt", "Open",
                () => BotHost.ShowAccountsInExplorer()));
        }

        private static string Summary()
        {
            List<AccountEntry> all = AccountStore.All();
            int on = all.Count(a => a.On);
            return all.Count + " in " + Path.GetFileName(BotHost.AccountsFile) + " (" + on + " on, " + (all.Count - on) + " off)";
        }

        private static string State(string user)
        {
            foreach (KeyValuePair<string, string> a in BotHost.Accounts)
            {
                if (string.Equals(a.Key, user, StringComparison.OrdinalIgnoreCase)) return a.Value;
            }
            return null;
        }

        private static string Describe(AccountEntry e)
        {
            string state = State(e.User);
            return e.User + " - " + (e.On ? "on" : "off") + " - " + e.Kind + (state != null && state != "idle" ? " - " + state : string.Empty);
        }

        private static IEnumerable<string> Lines()
        {
            foreach (AccountEntry e in AccountStore.All())
            {
                string state = State(e.User);
                yield return e.User + " (" + (e.On ? (state != null && state != "idle" ? state : "on") : "off") + ")";
            }
        }

        private AccountEntry Selected()
        {
            List<AccountEntry> all = AccountStore.All();
            if (all.Count == 0) return null;
            _picked = ((_picked % all.Count) + all.Count) % all.Count;
            return all[_picked];
        }

        private void SwitchSelected()
        {
            AccountEntry e = Selected();
            if (e == null)
            {
                BotHost.AddLog("No accounts yet.");
                return;
            }
            bool turnOn = !e.On;
            if (!AccountStore.SetOn(e, turnOn)) return;
            if (!turnOn && BotHost.Running) BotHost.Send(Js.Cmd("leave", Js.P("bots", new[] { e.User })));
            BotHost.AddLog(e.User + (turnOn ? " is on" : " is off") + (turnOn && BotHost.Running ? " (switch Run Bots off and on to use it)" : string.Empty));
        }

        private void SetAll(bool on)
        {
            foreach (AccountEntry e in new List<AccountEntry>(AccountStore.All()))
            {
                if (e.On == on) continue;
                AccountStore.SetOn(e, on);
                if (!on && BotHost.Running) BotHost.Send(Js.Cmd("leave", Js.P("bots", new[] { e.User })));
            }
            BotHost.AddLog(on ? "All accounts are on" : "All accounts are off");
        }

        private void Remove()
        {
            AccountEntry e = Selected();
            if (e == null)
            {
                BotHost.AddLog("No accounts yet.");
                return;
            }
            if (Time.unscaledTime - _removeArmed > 5f)
            {
                _removeArmed = Time.unscaledTime;
                BotHost.AddLog("Press Remove again to delete " + e.User + " from accounts.txt.");
                return;
            }
            _removeArmed = -10f;
            if (!AccountStore.Remove(e)) return;
            if (BotHost.Running) BotHost.Send(Js.Cmd("leave", Js.P("bots", new[] { e.User })));
            BotHost.AddLog("Removed " + e.User + " (old file kept as accounts.txt.bak)");
        }

        private void Add()
        {
            string problem;
            if (!AccountStore.Add(_user, _pass, _secret, out problem))
            {
                BotHost.AddLog(problem);
                return;
            }
            BotHost.AddLog("Added " + _user.Trim() + (BotHost.Running ? " (switch Run Bots off and on to use it)" : string.Empty));
            _user = string.Empty;
            _pass = string.Empty;
            _secret = string.Empty;
        }

        public override void Execute()
        {
            AccountStore.Reload();
            BotHost.AddLog(Summary());
        }
    }

    /// <summary>The room you are in: code, region, mode, players, host and the bots in it.</summary>
    [ModCategory("PhotonBots")]
    public sealed class RoomInfoMod : Mod
    {
        public RoomInfoMod()
        {
            Name = "Room Info";
            isToggle = false;

            AddSetting(ModSetting.Info("pb_ri_room", "Room", "Room code and region",
                () => BotHost.GameInRoom ? BotHost.GameRoom + "  (" + Region() + ")" : "not in a room", () => !BotHost.GameInRoom));
            AddSetting(ModSetting.Info("pb_ri_mode", "Mode", "Game mode of the room",
                () => Safe(() => NetworkSystem.Instance.GameModeString)));
            AddSetting(ModSetting.Info("pb_ri_players", "Players", "People in the room (humans + bots)",
                () => Players()));
            AddSetting(ModSetting.Info("pb_ri_open", "Room state", "Open / closed, visible / hidden",
                () => State()));
            AddSetting(ModSetting.Info("pb_ri_host", "Host", "Master client of the room",
                () => Host()));
            AddSetting(ModSetting.Info("pb_ri_ping", "Ping", "Your connection to the room",
                () => Ping()));
            AddSetting(ModSetting.Info("pb_ri_names", "Who is here", "Names in the room; bots are marked [bot]",
                () => BotHost.Short(Names(), 12)));
            AddSetting(ModSetting.Info("pb_ri_bots", "Bots here", "Bots currently in your room",
                () => BotHost.BotActors.Count + " of " + BotHost.Accounts.Count(a => a.Value == "room") + " running bot(s) seen in the room"));
            AddSetting(ModSetting.Button("pb_ri_copy", "Copy room code", "Puts the room code on the clipboard", "Copy",
                () => CopyCode()));
            AddSetting(ModSetting.Button("pb_ri_join", "Bring bots here", "Sends the bots to this room", "Join",
                () => BotHost.JoinMyRoom()));
        }

        private static string Safe(Func<string> read)
        {
            try
            {
                if (!BotHost.GameInRoom) return "-";
                string s = read();
                return string.IsNullOrEmpty(s) ? "-" : s;
            }
            catch
            {
                return "-";
            }
        }

        private static string Region()
        {
            try
            {
                string r = NetworkSystem.Instance.CurrentRegion;
                return string.IsNullOrEmpty(r) ? BotHost.GameRegion : r.Trim().ToUpperInvariant();
            }
            catch
            {
                return BotHost.GameRegion;
            }
        }

        private static string Players()
        {
            if (!BotHost.GameInRoom) return "-";
            try
            {
                int count = NetworkSystem.Instance.RoomPlayerCount;
                int max = 0;
                try { if (NetworkSystem.Instance.CurrentRoom != null) max = NetworkSystem.Instance.CurrentRoom.MaxPlayers; } catch { }
                int bots = BotHost.BotActors.Count;
                return count + (max > 0 ? "/" + max : string.Empty) + (bots > 0 ? "  (" + bots + " bot" + (bots == 1 ? "" : "s") + ")" : string.Empty);
            }
            catch
            {
                return "-";
            }
        }

        private static string State()
        {
            if (!BotHost.GameInRoom) return "-";
            try
            {
                Photon.Realtime.Room room = Photon.Pun.PhotonNetwork.CurrentRoom;
                if (room == null) return "-";
                return (room.IsOpen ? "open" : "closed") + ", " + (room.IsVisible ? "visible" : "hidden / private");
            }
            catch
            {
                return "-";
            }
        }

        private static string Host()
        {
            if (!BotHost.GameInRoom) return "-";
            try
            {
                NetworkSystem net = NetworkSystem.Instance;
                if (net.IsMasterClient) return "you";
                return net.MasterClient != null ? PlayerActions.SafeName(net.MasterClient) : "-";
            }
            catch
            {
                return "-";
            }
        }

        private static string Ping()
        {
            if (!BotHost.GameInRoom) return "-";
            try { return Photon.Pun.PhotonNetwork.GetPing() + " ms"; }
            catch { return "-"; }
        }

        private static IEnumerable<string> Names()
        {
            var names = new List<string>();
            if (!BotHost.GameInRoom) return names;
            try
            {
                NetPlayer me = PlayerActions.LocalPlayer();
                if (me != null) names.Add(PlayerActions.SafeName(me) + " (you)");
                foreach (NetPlayer p in PlayerActions.GetPlayers())
                {
                    names.Add(PlayerActions.SafeName(p) + (BotHost.BotActors.ContainsKey(p.ActorNumber) ? " [bot]" : string.Empty));
                }
            }
            catch { }
            return names;
        }

        private static void CopyCode()
        {
            if (!BotHost.GameInRoom || BotHost.GameRoom.Length == 0)
            {
                BotHost.AddLog("Join a room first.");
                return;
            }
            GUIUtility.systemCopyBuffer = BotHost.GameRoom;
            BotHost.AddLog("Copied room code " + BotHost.GameRoom);
        }

        public override void Execute()
        {
            CopyCode();
        }
    }
}
