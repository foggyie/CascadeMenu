using System;
using System.Collections;
using System.Collections.Generic;
using CascadeMenu.Mods.Core;
using GorillaNetworking;
using UnityEngine;

namespace CascadeMenu.Mods.Player
{
    /// <summary>
    /// Room scanner: for each code, joins the room for a moment, reads how many
    /// players are in it and who they are, then leaves and moves to the next
    /// code. When the scan ends you go back to the room you were in (if any).
    ///
    /// Photon only shows who is in a room to people inside it, so a scan has to
    /// join each room briefly; everyone in it will see you pop in and out.
    /// A code nobody is in is created and left again straight away ("Empty").
    /// </summary>
    internal sealed class RoomScanner : MonoBehaviour
    {
        internal static readonly string[] CommonCodes = { "MOD", "MODS", "MODDERS", "PBBV", "JMAN", "DAISY09", "VEN1", "SREN17" };

        internal sealed class Result
        {
            public string Code;
            public int Players;
            public int Max;
            public string Names = string.Empty;
            public string Status = string.Empty;
            public bool Joined;

            public override string ToString()
            {
                if (!Joined) return Code + "  ·  " + Status;
                if (Players <= 0) return Code + "  ·  Empty";
                return Code + "  ·  " + Players + "/" + Max + "  ·  " + Names;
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
            _instance.StartCoroutine(_instance.Run(new List<string>(codes)));
        }

        private IEnumerator Run(List<string> codes)
        {
            _running = true;
            _stop = false;
            NetworkSystem net = NetworkSystem.Instance;
            string home = net.InRoom ? SafeRoomName(net) : null;

            for (int i = 0; i < codes.Count && !_stop; i++)
            {
                string code = codes[i];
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
            for (int i = 0; i < others.Count; i++) names.Add(PlayerActions.SafeName(others[i]));
            result.Names = string.Join(", ", names.ToArray());
            result.Status = result.Players > 0 ? result.Players + " players" : "Empty";
        }

        private static void Store(Result result)
        {
            _results.RemoveAll(r => r.Code == result.Code);
            _results.Insert(0, result);
            while (_results.Count > 24) _results.RemoveAt(_results.Count - 1);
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
        }
    }
}
