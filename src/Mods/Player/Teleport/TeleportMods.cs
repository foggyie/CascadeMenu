using UnityEngine;
using System.Collections.Generic;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Shared teleport: finds a safe landing spot (off walls, on the floor,
    /// not inside anything), remembers where you came from so you can go
    /// back, and holds you still for a moment so physics cannot snap you back.
    /// </summary>
    internal static class SafeTeleport
    {
        private const float StandHeight = 0.3f;
        private const float BodyRadius = 0.25f;
        private static float _settleUntil;

        internal static bool HasLast { get; private set; }
        internal static Vector3 Last { get; private set; }

        internal static Vector3 Here
        {
            get
            {
                GorillaLocomotion.GTPlayer local = GorillaLocomotion.GTPlayer.Instance;
                if (local != null) return local.transform.position;
                return GorillaTagger.Instance != null ? GorillaTagger.Instance.transform.position : Vector3.zero;
            }
        }

        /// <summary>A spot just off the surface you aimed at, standing on the floor below it.</summary>
        internal static Vector3 Landing(Vector3 point, Vector3 normal, float extra)
        {
            normal = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
            Vector3 p = point + normal * Mathf.Max(0.45f, extra);
            return Ground(p, true);
        }

        /// <summary>
        /// Where your feet should go to stand on the exact spot you aimed at:
        /// on a floor right there, against a wall a body-width off it on the floor below.
        /// </summary>
        internal static Vector3 FeetAt(Vector3 point, Vector3 normal, float extra)
        {
            normal = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
            Vector3 feet;
            if (normal.y > 0.55f)
            {
                feet = point + normal * extra;   // a floor: stand right on it
            }
            else
            {
                // A wall or ceiling: step out of it, then find the floor below.
                Vector3 off = normal;
                off.y = 0f;
                off = off.sqrMagnitude > 0.001f ? off.normalized : normal;
                feet = point + off * (BodyRadius + 0.15f + extra);
                RaycastHit hit;
                if (Physics.Raycast(feet + Vector3.up * 0.2f, Vector3.down, out hit, 4f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    feet = hit.point;
            }
            // Lift out of anything solid at body height.
            for (int i = 0; i < 8; i++)
            {
                if (!Physics.CheckSphere(feet + Vector3.up * (BodyRadius + 0.08f), BodyRadius,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) break;
                feet += Vector3.up * 0.2f;
            }
            return feet;
        }

        /// <summary>
        /// Your player position minus where your feet are right now. The player's
        /// position is not your feet (and in VR your head moves around the play
        /// space), so landing "at" a point needs this offset to be exact.
        /// </summary>
        internal static Vector3 FeetOffset()
        {
            GorillaLocomotion.GTPlayer local = GorillaLocomotion.GTPlayer.Instance;
            if (local == null || local.headCollider == null || local.bodyCollider == null)
                return Vector3.up * StandHeight;
            Vector3 feet = local.headCollider.transform.position;
            feet.y = local.bodyCollider.bounds.min.y;
            return local.transform.position - feet;
        }

        /// <summary>Teleports so your feet (under your head) land exactly on <paramref name="feet"/>.</summary>
        internal static void GoFeet(Vector3 feet, bool remember = true)
        {
            Go(feet + FeetOffset(), remember);
        }

        /// <summary>Next to a player, on the side facing <paramref name="from"/>.</summary>
        internal static Vector3 NextTo(VRRig rig, Vector3 from, float distance)
        {
            Vector3 origin = rig.transform.position;
            Vector3 side = from - origin;
            side.y = 0f;
            if (side.sqrMagnitude < 0.04f) side = -rig.transform.forward;
            side.y = 0f;
            if (side.sqrMagnitude < 0.001f) side = Vector3.forward;
            float d = Mathf.Max(0.8f, distance);

            // Do not land on the far side of a wall: stop short of anything in the way.
            Vector3 dir = side.normalized;
            RaycastHit hit;
            if (Physics.SphereCast(origin, BodyRadius, dir, out hit, d, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                d = Mathf.Max(0.5f, hit.distance - 0.1f);
            }
            Vector3 p = origin + dir * d;
            p.y = origin.y;
            return Ground(p, true);
        }

        /// <summary>Snaps to the floor below and lifts out of anything solid.</summary>
        private static Vector3 Ground(Vector3 p, bool snapDown)
        {
            RaycastHit hit;
            if (snapDown && Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out hit, 8f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                p.y = hit.point.y + StandHeight;
            }
            for (int i = 0; i < 8; i++)
            {
                Vector3 body = p + Vector3.up * (BodyRadius + 0.05f);
                if (!Physics.CheckSphere(body, BodyRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) break;
                p += Vector3.up * 0.25f;
            }
            return p;
        }

        /// <summary>Teleports there (remembering where you were for "Go back").</summary>
        internal static void Go(Vector3 position, bool remember = true)
        {
            if (remember)
            {
                Last = Here;
                HasLast = true;
            }
            TeleportGunEnhanced.TeleportPlayer(position);
            _settleUntil = Time.unscaledTime + 0.15f;
        }

        internal static void Back()
        {
            if (!HasLast)
            {
                ModKit.Notify("Teleport", "Nowhere to go back to yet");
                return;
            }
            Go(Last, true);
            ModKit.Notify("Teleport", "Went back");
        }

        /// <summary>Keeps you still right after a teleport (call every frame).</summary>
        internal static void Settle()
        {
            if (Time.unscaledTime > _settleUntil) return;
            GorillaLocomotion.GTPlayer local = GorillaLocomotion.GTPlayer.Instance;
            Rigidbody body = local != null ? local.playerRigidBody : null;
            if (body != null) body.linearVelocity = Vector3.zero;
        }
    }

    /// <summary>Teleport gun: aim and fire to land there safely, or next to the player you aim at.</summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TeleportGunEnhanced : Mod
    {
        private float _cooldown = 0.15f;
        private float _distanceFromTarget = 0f;
        private bool _teleportNearPlayer = true;
        private float _playerDistance = 1.3f;
        private bool _notify = true;
        private readonly System.Action<RaycastHit, VRRig, NetPlayer> _fire;

        public TeleportGunEnhanced()
        {
            Name = "Teleport Gun Enhanced";
            isToggle = true;
            _fire = Fire;

            AddSetting(ModSetting.Slider("cooldown", "Teleport Cooldown", "Seconds between teleports",
                0.1f, 2f, () => _cooldown, value => _cooldown = value, value => value.ToString("0.0") + " s"));
            AddSetting(ModSetting.Slider("offset", "Distance from wall", "How far off the spot you aimed at you land",
                0f, 5f, () => _distanceFromTarget, value => _distanceFromTarget = value, value => value.ToString("0.0") + " m"));
            AddSetting(ModSetting.Toggle("nearPlayer", "Land next to players",
                "Aiming at a player puts you next to them instead of inside them",
                () => _teleportNearPlayer, value => _teleportNearPlayer = value));
            AddSetting(ModSetting.Slider("playerDistance", "Distance from player", "How far from the player you land",
                0.8f, 6f, () => _playerDistance, value => _playerDistance = value, value => value.ToString("0.0") + " m"));
            AddSetting(ModSetting.Toggle("notify", "Show distance", "Tell you how far you teleported",
                () => _notify, value => _notify = value));
            AddSetting(ModSetting.Button("back", "Go back", "Return to where you were before the last teleport",
                "Back", SafeTeleport.Back));
        }

        public override void Update()
        {
            SafeTeleport.Settle();
            GunLib.Update(_fire, cooldown: _cooldown);
        }

        private void Fire(RaycastHit hit, VRRig rig, NetPlayer player)
        {
            Vector3 from = SafeTeleport.Here;
            // The gun can hand over a player you aimed at a moment ago (sticky aim);
            // only go to a player when the beam is actually on them.
            bool toPlayer = _teleportNearPlayer && rig != null && rig != VRRig.LocalRig &&
                            Vector3.Distance(rig.transform.position, hit.point) < 1.2f;
            Vector3 target;
            if (toPlayer)
            {
                target = SafeTeleport.NextTo(rig, from, _playerDistance);
                SafeTeleport.Go(target);
            }
            else
            {
                Vector3 feet = SafeTeleport.FeetAt(hit.point, hit.normal, _distanceFromTarget);
                target = feet + SafeTeleport.FeetOffset();
                SafeTeleport.Go(target);
            }
            if (_notify)
            {
                string who = toPlayer && player != null ? " to " + PlayerActions.SafeName(player) : string.Empty;
                ModKit.Notify("Teleport", "Teleported" + who + " (" + Mathf.RoundToInt(Vector3.Distance(from, target)) + " m)");
            }
        }

        public override void OnDisable()
        {
            GunLib.Cleanup();
        }

        internal static void TeleportPlayer(Vector3 position)
        {
            if (PlayerActions.TeleportToPosition(position))
                return;

            if (GorillaTagger.Instance == null) return;

            Transform player = GorillaTagger.Instance.transform;
            player.position = position;

            if (GorillaTagger.Instance.offlineVRRig != null)
            {
                GorillaTagger.Instance.offlineVRRig.transform.position = position;
            }

            if (GorillaTagger.Instance.rigidbody != null)
            {
                GorillaTagger.Instance.rigidbody.linearVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
        }
    }

    /// <summary>Teleport to nearest player with one click.</summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TeleportToNearestMod : Mod
    {
        private float _offset = 2f;

        public TeleportToNearestMod()
        {
            Name = "Teleport To Nearest";
            isToggle = false;

            AddSetting(ModSetting.Slider(
                "offset",
                "Distance Offset",
                "How far from player to appear",
                0.5f,
                10f,
                () => _offset,
                value => _offset = value,
                value => value.ToString("0.0") + " m"));
        }

        public override void Execute()
        {
            Transform localPlayer = GorillaTagger.Instance?.transform;
            if (localPlayer == null)
            {
                ModKit.Notify("Teleport", "Player not found");
                return;
            }

            VRRig nearest = null;
            float nearestDist = float.MaxValue;

            var players = PlayerActions.GetPlayers();
            foreach (var player in players)
            {
                VRRig rig = PlayerActions.FindRigObject(player);
                if (rig == null) continue;

                float dist = Vector3.Distance(localPlayer.position, rig.transform.position);
                if (dist < nearestDist)
                {
                    nearestDist = dist;
                    nearest = rig;
                }
            }

            if (nearest != null)
            {
                SafeTeleport.Go(SafeTeleport.NextTo(nearest, localPlayer.position, _offset));

                ModKit.Notify("Teleport", $"Teleported to nearest player ({nearestDist:0.0}m away)");
            }
            else
            {
                ModKit.Notify("Teleport", "No players found");
            }
        }
    }

    /// <summary>Teleport to random player.</summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TeleportToRandomMod : Mod
    {
        private float _offset = 2f;

        public TeleportToRandomMod()
        {
            Name = "Teleport To Random";
            isToggle = false;

            AddSetting(ModSetting.Slider(
                "offset",
                "Distance Offset",
                "How far from player to appear",
                0.5f,
                10f,
                () => _offset,
                value => _offset = value,
                value => value.ToString("0.0") + " m"));
        }

        public override void Execute()
        {
            Transform localPlayer = GorillaTagger.Instance?.transform;
            if (localPlayer == null)
            {
                ModKit.Notify("Teleport", "Player not found");
                return;
            }

            var players = PlayerActions.GetPlayers();
            if (players == null || players.Count == 0)
            {
                ModKit.Notify("Teleport", "No players found");
                return;
            }

            // Pick random player
            var randomPlayer = players[Random.Range(0, players.Count)];
            VRRig rig = PlayerActions.FindRigObject(randomPlayer);

            if (rig != null)
            {
                Vector3 side = rig.transform.position + Random.insideUnitSphere * 3f;
                SafeTeleport.Go(SafeTeleport.NextTo(rig, side, _offset));

                string playerName = PlayerActions.SafeName(randomPlayer);
                ModKit.Notify("Teleport", $"Teleported to {playerName}");
            }
            else
            {
                ModKit.Notify("Teleport", "Failed to find player");
            }
        }
    }

    /// <summary>Cycle through players by teleporting to each one.</summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TeleportCycleMod : Mod
    {
        private int _currentIndex = 0;
        private float _offset = 2f;

        public TeleportCycleMod()
        {
            Name = "Cycle Through Players";
            isToggle = false;

            AddSetting(ModSetting.Slider(
                "offset",
                "Distance Offset",
                "How far from player to appear",
                0.5f,
                10f,
                () => _offset,
                value => _offset = value,
                value => value.ToString("0.0") + " m"));
        }

        public override void Execute()
        {
            Transform localPlayer = GorillaTagger.Instance?.transform;
            if (localPlayer == null)
            {
                ModKit.Notify("Teleport", "Player not found");
                return;
            }

            var players = PlayerActions.GetPlayers();
            if (players == null || players.Count == 0)
            {
                ModKit.Notify("Teleport", "No players found");
                return;
            }

            // Cycle to next player
            _currentIndex = (_currentIndex + 1) % players.Count;
            var targetPlayer = players[_currentIndex];
            VRRig rig = PlayerActions.FindRigObject(targetPlayer);

            if (rig != null)
            {
                SafeTeleport.Go(SafeTeleport.NextTo(rig, localPlayer.position, _offset));

                string playerName = PlayerActions.SafeName(targetPlayer);
                ModKit.Notify("Teleport", $"→ {playerName} ({_currentIndex + 1}/{players.Count})");
            }
        }
    }

    /// <summary>Auto-follow nearest player by continuously teleporting.</summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class FollowPlayerMod : Mod
    {
        private float _followDistance = 3f;
        private float _updateRate = 0.2f;
        private float _nextUpdate;
        private VRRig _targetRig;

        public FollowPlayerMod()
        {
            Name = "Follow Nearest Player";
            isToggle = true;

            AddSetting(ModSetting.Slider(
                "distance",
                "Follow Distance",
                "Stay this far from target",
                1f,
                10f,
                () => _followDistance,
                value => _followDistance = value,
                value => value.ToString("0.0") + " m"));

            AddSetting(ModSetting.Slider(
                "rate",
                "Update Rate",
                "How often to update position",
                0.05f,
                1f,
                () => _updateRate,
                value => _updateRate = value,
                value => value.ToString("0.00") + " s"));
        }

        public override void OnEnable()
        {
            _targetRig = null;
            ModKit.Notify("Follow", "Following nearest player");
        }

        public override void Update()
        {
            if (Time.time < _nextUpdate) return;
            _nextUpdate = Time.time + _updateRate;

            Transform localPlayer = GorillaTagger.Instance?.transform;
            if (localPlayer == null) return;

            // Find nearest player
            _targetRig = null;
            float nearestDist = float.MaxValue;

            var players = PlayerActions.GetPlayers();
            foreach (var player in players)
            {
                VRRig rig = PlayerActions.FindRigObject(player);
                if (rig == null) continue;

                float dist = Vector3.Distance(localPlayer.position, rig.transform.position);
                if (dist < nearestDist)
                {
                    nearestDist = dist;
                    _targetRig = rig;
                }
            }

            if (_targetRig != null)
            {
                Vector3 direction = (localPlayer.position - _targetRig.transform.position).normalized;
                if (direction.sqrMagnitude < 0.01f) direction = Vector3.forward;
                Vector3 targetPos = _targetRig.transform.position + direction * _followDistance + Vector3.up * 0.4f;

                TeleportGunEnhanced.TeleportPlayer(targetPos);
            }
        }
    }
}
