using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NonsenseMenu.Mods.Core;
using GorillaNetworking;
using Photon.Pun;
using Photon.Realtime;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Room scanner: for each code, joins the room for a moment, reads how many
    /// players are in it and who they are, then leaves and moves to the next
    /// code. When the scan ends you go back to the room you were in (if any).
    ///
    /// While inside, remote voice streams are also decoded: PUN Voice tags each
    /// recorder with its rig's PhotonView.ViewID, so viewId / MAX_VIEW_IDS is the
    /// actor number and that actor's nickname is the speaker's name. This catches
    /// players whose voice is active even if their rig is missing, and marks how
    /// many people were talking during the scan.
    ///
    /// Photon only shows who is in a room to people inside it, so a scan has to
    /// join each room briefly; everyone in it will see you pop in and out.
    /// A code nobody is in is created and left again straight away ("Empty").
    /// </summary>
    internal sealed class RoomScanner : MonoBehaviour, ILobbyCallbacks
    {
        /// <summary>Shown wherever the scanner is offered, so nobody mistakes it for a hidden scan.</summary>
        internal const string Notice =
            "Heads up: this is not a real hidden scan. It actually joins each lobby for a moment, so everyone in it sees you join and leave.";

        internal static readonly string[] CommonCodes = { "MOD", "MODS", "MODDERS", "PBBV", "JMAN", "DAISY09", "VEN1", "SREN17" };

        internal sealed class Result
        {
            public string Code;
            public int Players;
            public int Max;
            public string Names = string.Empty;
            public string Status = string.Empty;
            public bool Joined;
            /// <summary>Distinct players whose voice stream was received in this room.</summary>
            public int Talking;

            public override string ToString()
            {
                if (!Joined) return Code + "  ·  " + Status;
                if (Players <= 0) return Code + "  ·  Empty";
                string talking = Talking > 0 ? "  ·  " + Talking + " talking" : string.Empty;
                return Code + "  ·  " + Players + "/" + Max + "  ·  " + Names + talking;
            }
        }

        private const float JoinTimeout = 12f;
        private const float LeaveTimeout = 8f;
        private const float SettleTime = 1.6f;

        private static RoomScanner _instance;
        private static readonly List<Result> _results = new List<Result>();
        private static string _status = "Idle";
        private static bool _running;
        private static bool _stop;

        // Voice -> name lookup. Room code -> (actor number -> nickname) for every
        // remote voice stream heard while we were inside that room.
        private static readonly Dictionary<string, Dictionary<int, string>> _voiceByRoom =
            new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _voiceLock = new object();
        private static VoiceConnection _voiceHooked;

        internal static IReadOnlyList<Result> Results
        {
            get { return _results; }
        }

        internal static string Status
        {
            get { return _status; }
        }

        internal static bool Running
        {
            get { return _running; }
        }

        /// <summary>Codes typed for the scanner ("MOD, PBBV JMAN").</summary>
        internal static string Typed = string.Empty;

        internal static void ScanTyped()
        {
            Scan(Split(Typed));
        }

        internal static void ScanCommon()
        {
            Scan(CommonCodes);
        }

        internal static void Stop()
        {
            if (_running)
            {
                _stop = true;
                _status = "Stopping...";
            }
        }

        internal static void Clear()
        {
            if (!_running) _results.Clear();
        }

        internal static string[] Split(string text)
        {
            var codes = new List<string>();
            foreach (string part in (text ?? string.Empty).Split(new[] { ',', ' ', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string code = part.Trim().ToUpperInvariant();
                if (code.Length > 0 && code.Length <= 12 && !codes.Contains(code)) codes.Add(code);
            }
            return codes.ToArray();
        }

        internal static void Scan(IList<string> codes)
        {
            if (_running)
            {
                ModKit.Notify("Room scanner", "Already scanning. Press Stop first.");
                return;
            }
            if (codes == null || codes.Count == 0)
            {
                ModKit.Notify("Room scanner", "Type one or more room codes first.");
                return;
            }
            if (PhotonNetworkController.Instance == null || NetworkSystem.Instance == null)
            {
                ModKit.Notify("Room scanner", "The network is not ready yet.");
                return;
            }
            if (_instance == null)
            {
                if (Plugin.Root == null) return;
                _instance = Plugin.Root.AddComponent<RoomScanner>();
            }
            ModKit.Notify("Room scanner", "Joining " + codes.Count + (codes.Count == 1 ? " lobby" : " lobbies") +
                                          " for a moment each. Players there will see you join and leave.");
            _instance.StartCoroutine(_instance.Run(new List<string>(codes)));
        }

        private IEnumerator Run(List<string> codes)
        {
            _running = true;
            _stop = false;
            HookVoice();
            lock (_voiceLock) _voiceByRoom.Clear();
            NetworkSystem net = NetworkSystem.Instance;
            string home = net.InRoom ? SafeRoomName(net) : null;

            for (int i = 0; i < codes.Count && !_stop; i++)
            {
                string code = codes[i];
                HookVoice();
                _status = "Scanning " + code + " (" + (i + 1) + "/" + codes.Count + ")";
                var result = new Result { Code = code, Max = 10 };

                if (!(net.InRoom && SafeRoomName(net) == code))
                {
                    Join(code);
                    float until = Time.unscaledTime + JoinTimeout;
                    while (!_stop && Time.unscaledTime < until && !(net.InRoom && SafeRoomName(net) == code)) yield return null;
                }

                if (net.InRoom && SafeRoomName(net) == code)
                {
                    // Give the player list a moment to fill in.
                    float settle = Time.unscaledTime + SettleTime;
                    while (Time.unscaledTime < settle) yield return null;
                    Read(net, result);
                }
                else
                {
                    result.Status = _stop ? "Stopped" : "Couldn't join (full or offline)";
                }
                Store(result);

                bool last = i == codes.Count - 1 || _stop;
                if (net.InRoom && !(last && home != null && SafeRoomName(net) == home))
                {
                    net.ReturnToSinglePlayer();
                    float until = Time.unscaledTime + LeaveTimeout;
                    while (Time.unscaledTime < until && net.InRoom) yield return null;
                }
            }

            UnhookVoice();

            int found = 0;
            for (int i = 0; i < _results.Count; i++) if (_results[i].Players > 0) found++;
            _status = (_stop ? "Stopped" : "Done") + ": " + found + " busy room" + (found == 1 ? "" : "s");
            ModKit.Notify("Room scanner", _status);

            if (!string.IsNullOrEmpty(home) && !net.InRoom)
            {
                _status += " · rejoining " + home;
                Join(home);
            }
            _running = false;
            _stop = false;
        }

        private static void Join(string code)
        {
            try
            {
                if (GorillaComputer.instance != null) GorillaComputer.instance.roomToJoin = code;
                PhotonNetworkController.Instance.AttemptToJoinSpecificRoom(code, JoinType.Solo);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Room scanner join " + code + ": " + exception.Message);
            }
        }

        private static void Read(NetworkSystem net, Result result)
        {
            result.Joined = true;
            List<NetPlayer> others = PlayerActions.GetPlayers();
            result.Players = others.Count; // not counting you
            try { if (net.CurrentRoom != null) result.Max = net.CurrentRoom.MaxPlayers; } catch { }
            var names = new List<string>();
            var plain = new List<string>();
            for (int i = 0; i < others.Count; i++)
            {
                string baseName = PlayerActions.SafeName(others[i]);
                plain.Add(baseName);
                string ms = PlayerActions.MothershipIdOf(others[i]);
                names.Add(string.IsNullOrEmpty(ms) ? baseName : baseName + " [ms " + PlayerActions.ShortId(ms) + "]");
            }

            // Voice can name a player whose rig the roster does not expose, and it
            // tells us who was actually transmitting while we were in the room.
            List<string> voice = VoiceNames(result.Code);
            for (int i = 0; i < voice.Count; i++)
            {
                bool known = false;
                for (int n = 0; n < plain.Count; n++)
                {
                    if (string.Equals(plain[n], voice[i], StringComparison.OrdinalIgnoreCase)) { known = true; break; }
                }
                if (!known) names.Add(voice[i] + " (voice)");
            }
            result.Talking = voice.Count;

            result.Names = string.Join(", ", names.ToArray());
            result.Status = result.Players > 0 ? result.Players + " players" : "Empty";
        }

        // ───────────────────────── voice -> name (in-room only) ─────────────────────────
        //
        // PUN Voice sets Recorder.UserData = PhotonView.ViewID on every rig. That int
        // rides along with the voice stream, so viewId / MAX_VIEW_IDS is the actor
        // number in the PUN room, and that actor's nickname is the name. GT does the
        // same lookup in PhotonPrefabPool.CheckVOIPSettings; it only works while we
        // are actually inside the room, because the nickname lives in CurrentRoom.

        private static void HookVoice()
        {
            try
            {
                PhotonVoiceNetwork voice = PhotonVoiceNetwork.Instance;
                if (voice == null || ReferenceEquals(voice, _voiceHooked)) return;
                UnhookVoice();
                voice.RemoteVoiceAdded += OnRemoteVoice;
                _voiceHooked = voice;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogDebug("Room scanner voice hook: " + exception.Message);
            }
        }

        private static void UnhookVoice()
        {
            try { if (_voiceHooked != null) _voiceHooked.RemoteVoiceAdded -= OnRemoteVoice; }
            catch { }
            _voiceHooked = null;
        }

        private static void OnRemoteVoice(RemoteVoiceLink link)
        {
            try
            {
                if (link == null) return;

                Room room = PhotonNetwork.CurrentRoom;
                if (room == null || string.IsNullOrEmpty(room.Name)) return;

                object raw = link.Info.UserData;
                int viewId;
                if (raw is int) viewId = (int)raw;
                else if (raw == null ||
                         !int.TryParse(raw.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out viewId))
                    return;
                if (viewId <= 0) return;

                int actor = viewId / PhotonNetwork.MAX_VIEW_IDS;
                Photon.Realtime.Player player = room.GetPlayer(actor);
                string name = player != null ? player.NickName : null;
                if (string.IsNullOrEmpty(name)) return;

                lock (_voiceLock)
                {
                    Dictionary<int, string> names;
                    if (!_voiceByRoom.TryGetValue(room.Name, out names))
                    {
                        names = new Dictionary<int, string>();
                        _voiceByRoom[room.Name] = names;
                    }
                    names[actor] = name;
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogDebug("Room scanner voice: " + exception.Message);
            }
        }

        private static List<string> VoiceNames(string code)
        {
            var names = new List<string>();
            lock (_voiceLock)
            {
                Dictionary<int, string> byActor;
                if (!_voiceByRoom.TryGetValue(code, out byActor)) return names;
                foreach (KeyValuePair<int, string> pair in byActor) names.Add(pair.Value);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        private static void Store(Result result)
        {
            _results.RemoveAll(r => r.Code == result.Code);
            _results.Insert(0, result);
            while (_results.Count > 24) _results.RemoveAt(_results.Count - 1);
        }

        // ───────────────────────── lobby list (no joining) ─────────────────────────
        //
        // Photon hands out a room list only to a client that is in a Lobby and NOT in a
        // room, and it only contains rooms created with IsVisible = true (GT's public
        // rooms). A room's entry carries its code, player count, max, open state and its
        // custom properties - never the players' names, because those only exist inside
        // the room. So this lists rooms without touching them; the join scan above is
        // still the only way to learn who is inside.

        internal sealed class LobbyRoom
        {
            public string Code;
            public int Players;
            public int Max;
            public bool Open;
            public string Props = string.Empty;

            public override string ToString()
            {
                string full = Open ? string.Empty : "  ·  full";
                string props = string.IsNullOrEmpty(Props) ? string.Empty : "  ·  " + Props;
                return Code + "  ·  " + Players + "/" + Max + full + props;
            }
        }

        private static readonly Dictionary<string, RoomInfo> _lobbyRooms = new Dictionary<string, RoomInfo>();
        private static readonly List<LobbyRoom> _lobbyList = new List<LobbyRoom>();
        private static string _lobbyStatus = "Idle";
        private static bool _lobbyListening;

        internal static IReadOnlyList<LobbyRoom> LobbyResults
        {
            get { return _lobbyList; }
        }

        internal static string LobbyStatus
        {
            get { return _lobbyStatus; }
        }

        internal static bool LobbyListening
        {
            get { return _lobbyListening; }
        }

        /// <summary>Asks Photon for its public room list. Joins the lobby, never a room.</summary>
        internal static void ListLobby()
        {
            if (_lobbyListening) return;

            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || PhotonNetwork.NetworkingClient == null)
            {
                ModKit.Notify("Room list", "The network is not ready yet.");
                return;
            }
            if (_running)
            {
                ModKit.Notify("Room list", "Stop the join scan first - that scan moves you between rooms.");
                return;
            }
            if (net.InRoom)
            {
                ModKit.Notify("Room list", "The room list only exists outside a room. Leave first - this does not join anything.");
                return;
            }
            if (_instance == null)
            {
                if (Plugin.Root == null) return;
                _instance = Plugin.Root.AddComponent<RoomScanner>();
            }
            _instance.StartCoroutine(_instance.ListLobbyRoutine());
        }

        internal static void StopLobby()
        {
            if (!_lobbyListening) return;

            _lobbyListening = false;
            try { if (_instance != null) PhotonNetwork.RemoveCallbackTarget(_instance); } catch { }
            try
            {
                LoadBalancingClient client = PhotonNetwork.NetworkingClient;
                if (client != null) client.OpLeaveLobby();
            }
            catch { }
            _lobbyStatus = "Stopped - " + _lobbyList.Count + " room(s) listed.";
        }

        private IEnumerator ListLobbyRoutine()
        {
            _lobbyListening = true;
            _lobbyRooms.Clear();
            _lobbyList.Clear();
            _lobbyStatus = "Asking Photon for the room list...";

            try { PhotonNetwork.AddCallbackTarget(this); }
            catch
            {
                _lobbyListening = false;
                _lobbyStatus = "The network client is not ready.";
                yield break;
            }

            float deadline = Time.unscaledTime + 8f;
            while (PhotonNetwork.NetworkClientState == ClientState.ConnectingToMasterServer && Time.unscaledTime < deadline)
                yield return null;

            LoadBalancingClient client = PhotonNetwork.NetworkingClient;
            bool asked = false;
            if (client != null)
            {
                try { asked = client.OpJoinLobby(TypedLobby.Default); } catch { asked = false; }
            }

            if (!asked)
            {
                _lobbyListening = false;
                _lobbyStatus = "Could not ask for the room list (" + PhotonNetwork.NetworkClientState + ").";
                try { PhotonNetwork.RemoveCallbackTarget(this); } catch { }
                yield break;
            }

            deadline = Time.unscaledTime + 8f;
            while (_lobbyListening && _lobbyList.Count == 0 && Time.unscaledTime < deadline)
                yield return null;

            if (!_lobbyListening) yield break;

            string region = string.IsNullOrEmpty(PhotonNetwork.CloudRegion) ? "?" : PhotonNetwork.CloudRegion.Trim().ToUpperInvariant();
            _lobbyStatus = _lobbyList.Count == 0
                ? "No public rooms listed in " + region + " right now."
                : "Live in " + region + " - " + _lobbyList.Count + " room(s).";

            // Photon only serves the list outside a room, so stop (and let go of the
            // lobby) as soon as the player joins anything.
            while (_lobbyListening)
            {
                NetworkSystem net = NetworkSystem.Instance;
                if (net == null || net.InRoom) break;
                yield return null;
            }
            if (_lobbyListening) StopLobby();
        }

        public void OnRoomListUpdate(List<RoomInfo> roomList)
        {
            if (roomList == null) return;

            for (int i = 0; i < roomList.Count; i++)
            {
                RoomInfo info = roomList[i];
                if (info == null || string.IsNullOrEmpty(info.Name)) continue;
                if (info.RemovedFromList || !info.IsVisible) _lobbyRooms.Remove(info.Name);
                else _lobbyRooms[info.Name] = info;
            }

            RebuildLobby();
            if (_lobbyListening) _lobbyStatus = "Live - " + _lobbyList.Count + " room(s).";
        }

        public void OnJoinedLobby()
        {
            if (_lobbyListening) _lobbyStatus = "In the lobby - waiting for rooms...";
        }

        public void OnLeftLobby()
        {
        }

        public void OnLobbyStatisticsUpdate(List<TypedLobbyInfo> lobbyStatistics)
        {
        }

        private static void RebuildLobby()
        {
            _lobbyList.Clear();
            foreach (RoomInfo info in _lobbyRooms.Values)
            {
                if (info == null || info.PlayerCount <= 0) continue;
                _lobbyList.Add(new LobbyRoom
                {
                    Code = info.Name,
                    Players = info.PlayerCount,
                    Max = info.MaxPlayers,
                    Open = info.IsOpen,
                    Props = RoomProps(info)
                });
            }
            _lobbyList.Sort((a, b) => a.Players != b.Players
                ? b.Players.CompareTo(a.Players)
                : string.Compare(a.Code, b.Code, StringComparison.Ordinal));
        }

        private static string RoomProps(RoomInfo info)
        {
            try
            {
                var table = info.CustomProperties;
                if (table == null || table.Count == 0) return string.Empty;

                var parts = new List<string>();
                foreach (object rawKey in table.Keys)
                {
                    if (parts.Count >= 3) break;
                    string key = rawKey as string;
                    if (string.IsNullOrEmpty(key)) continue;
                    parts.Add(key + "=" + table[rawKey]);
                }
                return string.Join("  ", parts.ToArray());
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string SafeRoomName(NetworkSystem net)
        {
            try { return (net.RoomName ?? string.Empty).ToUpperInvariant(); }
            catch { return string.Empty; }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            _running = false;
            _lobbyListening = false;
            UnhookVoice();
            try { PhotonNetwork.RemoveCallbackTarget(this); } catch { }
        }
    }
}
