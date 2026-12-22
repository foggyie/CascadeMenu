using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NonsenseMenu.Mods.Core;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

// Event Monitor: counts the Photon events and RPCs that arrive in the room YOU are in,
// with the game's own connection, so it works whether or not any bots are running.
// Read only: it never sends anything.
namespace NonsenseMenu.Mods.PhotonBots
{
    [PluginToggleable]
    [ModCategory("PhotonBots")]
    public sealed class EventMonitorMod : Mod
    {
        private readonly Dictionary<byte, int> _codes = new Dictionary<byte, int>();
        private readonly Dictionary<string, int> _rpcs = new Dictionary<string, int>();
        private readonly Dictionary<int, int> _senders = new Dictionary<int, int>();
        private readonly Queue<float> _recent = new Queue<float>();
        private LoadBalancingClient _client;
        private int _total;
        private string _last = "-";
        private float _since;

        public EventMonitorMod()
        {
            Name = "Event Monitor";
            isToggle = true;

            AddSetting(ModSetting.Info("pb_ev_rate", "Events", "Events a second in your room, and the total since you switched this on",
                () => BotHost.GameInRoom ? Rate() + "/s  (" + _total + " total)" : "join a room", () => !BotHost.GameInRoom));
            AddSetting(ModSetting.Info("pb_ev_codes", "By kind", "Most common event kinds",
                () => BotHost.Short(TopCodes(), 6)));
            AddSetting(ModSetting.Info("pb_ev_rpcs", "RPCs", "Most common RPC names",
                () => BotHost.Short(Top(_rpcs, 6), 6)));
            AddSetting(ModSetting.Info("pb_ev_senders", "Busiest senders", "Who sends the most events",
                () => BotHost.Short(TopSenders(), 6)));
            AddSetting(ModSetting.Info("pb_ev_last", "Last RPC", "The newest RPC that arrived",
                () => _last));
            AddSetting(ModSetting.Button("pb_ev_reset", "Reset counts", "Start counting from zero", "Reset",
                () => Reset()));
            AddSetting(ModSetting.Button("pb_ev_copy", "Copy report", "Puts the counts on the clipboard", "Copy",
                () => Copy()));
        }

        public override void OnEnable()
        {
            Reset();
            Hook();
        }

        public override void OnDisable()
        {
            Unhook();
        }

        public override void Update()
        {
            // the game replaces its client when it reconnects: follow it
            LoadBalancingClient now = PhotonNetwork.NetworkingClient;
            if (now != _client) Hook();
        }

        private void Hook()
        {
            Unhook();
            try
            {
                _client = PhotonNetwork.NetworkingClient;
                if (_client != null) _client.EventReceived += OnEvent;
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("[PhotonBots] event monitor: " + e.Message);
            }
        }

        private void Unhook()
        {
            try
            {
                if (_client != null) _client.EventReceived -= OnEvent;
            }
            catch { }
            _client = null;
        }

        private void Reset()
        {
            _codes.Clear();
            _rpcs.Clear();
            _senders.Clear();
            _recent.Clear();
            _total = 0;
            _last = "-";
            _since = Time.unscaledTime;
        }

        private void OnEvent(EventData ev)
        {
            try
            {
                _total++;
                _recent.Enqueue(Time.unscaledTime);
                Bump(_codes, ev.Code);
                Bump(_senders, ev.Sender);
                if (ev.Code == 200)
                {
                    string name = RpcName(ev.CustomData);
                    Bump(_rpcs, name);
                    _last = name + " from " + Who(ev.Sender);
                }
            }
            catch { }
        }

        private static void Bump<T>(Dictionary<T, int> map, T key)
        {
            int n;
            map.TryGetValue(key, out n);
            map[key] = n + 1;
        }

        private static string RpcName(object data)
        {
            var table = data as ExitGames.Client.Photon.Hashtable;
            if (table == null) return "?";
            object name;
            if (table.TryGetValue((byte)3, out name) && name is string) return (string)name;
            object index;
            if (table.TryGetValue((byte)5, out index)) return "rpc#" + Convert.ToInt32(index);
            return "?";
        }

        private int Rate()
        {
            float now = Time.unscaledTime;
            while (_recent.Count > 0 && now - _recent.Peek() > 1f) _recent.Dequeue();
            return _recent.Count;
        }

        private static string Who(int actor)
        {
            if (actor <= 0) return "server";
            string name = "#" + actor;
            try
            {
                Photon.Realtime.Player p = PhotonNetwork.CurrentRoom != null ? PhotonNetwork.CurrentRoom.GetPlayer(actor) : null;
                if (p != null && !string.IsNullOrEmpty(p.NickName)) name = p.NickName;
            }
            catch { }
            return BotHost.BotActors.ContainsKey(actor) ? name + " [bot]" : name;
        }

        private static string CodeName(byte code)
        {
            switch (code)
            {
                case 200: return "RPC";
                case 201: return "body (unreliable)";
                case 206: return "body (reliable)";
                case 202: return "spawn";
                case 203: return "kick";
                case 204: return "destroy";
                case 207: return "player gone";
                case 208: return "new master";
                case 209: return "ownership request";
                case 210: return "ownership transfer";
                case 211: return "free view ids";
                case 212: return "ownership update";
                case 226: return "room stats";
                case 228: return "room list";
                default: return "event " + code;
            }
        }

        private IEnumerable<string> TopCodes()
        {
            foreach (KeyValuePair<byte, int> p in _codes.OrderByDescending(x => x.Value).Take(6)) yield return CodeName(p.Key) + " x" + p.Value;
        }

        private static IEnumerable<string> Top(Dictionary<string, int> map, int n)
        {
            foreach (KeyValuePair<string, int> p in map.OrderByDescending(x => x.Value).Take(n)) yield return p.Key + " x" + p.Value;
        }

        private IEnumerable<string> TopSenders()
        {
            foreach (KeyValuePair<int, int> p in _senders.OrderByDescending(x => x.Value).Take(6)) yield return Who(p.Key) + " x" + p.Value;
        }

        private void Copy()
        {
            float secs = Mathf.Max(1f, Time.unscaledTime - _since);
            var sb = new StringBuilder();
            sb.AppendLine("Room " + BotHost.GameRoom + ": " + _total + " events in " + (int)secs + " s (" + (_total / secs).ToString("0.0") + "/s)");
            sb.AppendLine("Kinds: " + string.Join(", ", TopCodes().ToArray()));
            sb.AppendLine("RPCs: " + string.Join(", ", Top(_rpcs, 10).ToArray()));
            sb.AppendLine("Senders: " + string.Join(", ", TopSenders().ToArray()));
            GUIUtility.systemCopyBuffer = sb.ToString();
            BotHost.AddLog("Event report copied to the clipboard");
        }

        public override void Execute()
        {
            Copy();
        }
    }
}
