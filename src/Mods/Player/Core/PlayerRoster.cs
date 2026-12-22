using System.Collections.Generic;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Who is in the room right now, cached (refreshed at most every 0.4 s).
    ///
    /// Player lists use it so they do not rebuild on every join/leave:
    ///  - someone leaves → their row simply hides (no refresh);
    ///  - someone joins → the list refreshes once they have stayed for
    ///    <see cref="JoinSettle"/> seconds, so quick join-and-leave churn
    ///    never refreshes anything.
    /// </summary>
    internal static class PlayerRoster
    {
        internal const float JoinSettle = 2.5f;

        private static readonly HashSet<string> Current = new HashSet<string>();
        private static float _nextRefresh;
        private static string _room = string.Empty;

        /// <summary>Changes whenever the room changes (a new room always rebuilds).</summary>
        internal static string Room
        {
            get
            {
                Refresh();
                return _room;
            }
        }

        internal static bool Contains(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return true; // rows without an id never hide
            Refresh();
            return Current.Contains(userId);
        }

        /// <summary>Copies the current ids (used as the "listed" snapshot after a rebuild).</summary>
        internal static void Snapshot(HashSet<string> into)
        {
            Refresh();
            into.Clear();
            foreach (string id in Current) into.Add(id);
        }

        /// <summary>True when someone in the room is missing from <paramref name="listed"/>.</summary>
        internal static bool HasNewcomers(HashSet<string> listed)
        {
            Refresh();
            foreach (string id in Current)
            {
                if (!listed.Contains(id)) return true;
            }
            return false;
        }

        private static void Refresh()
        {
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.4f;
            Current.Clear();

            NetworkSystem network = null;
            try { network = NetworkSystem.Instance; } catch { }
            if (network == null || !network.InRoom)
            {
                _room = string.Empty;
                return;
            }
            try { _room = network.RoomName ?? string.Empty; } catch { _room = string.Empty; }

            try
            {
                NetPlayer local = network.LocalPlayer;
                if (local != null && !string.IsNullOrEmpty(local.UserId)) Current.Add(local.UserId);
            }
            catch { }

            List<NetPlayer> players = PlayerActions.GetPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && !string.IsNullOrEmpty(players[i].UserId)) Current.Add(players[i].UserId);
            }
        }
    }

    /// <summary>
    /// Decides when a player list should rebuild: only for newcomers who
    /// stayed <see cref="PlayerRoster.JoinSettle"/> seconds, or a new room.
    /// Leavers never trigger it (their rows hide on their own).
    /// </summary>
    internal sealed class PlayerListWatcher
    {
        private readonly HashSet<string> _listed = new HashSet<string>();
        private string _room = string.Empty;
        private float _joinSeenAt = -1f;
        private float _nextCheck;

        /// <summary>Call right after (re)building the list.</summary>
        internal void MarkBuilt()
        {
            PlayerRoster.Snapshot(_listed);
            _room = PlayerRoster.Room;
            _joinSeenAt = -1f;
        }

        /// <summary>True when the list should be rebuilt now.</summary>
        internal bool ShouldRebuild()
        {
            if (Time.unscaledTime < _nextCheck) return false;
            _nextCheck = Time.unscaledTime + 0.5f;

            if (PlayerRoster.Room != _room) return true; // different room: rebuild right away

            if (!PlayerRoster.HasNewcomers(_listed))
            {
                _joinSeenAt = -1f; // joined and left again quickly: nothing to do
                return false;
            }
            if (_joinSeenAt < 0f)
            {
                _joinSeenAt = Time.unscaledTime;
                return false;
            }
            return Time.unscaledTime - _joinSeenAt >= PlayerRoster.JoinSettle;
        }
    }
}
