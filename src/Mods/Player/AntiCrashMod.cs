using System;
using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Anti Crash (defensive): blocks the common ways other players try to lag,
    /// crash or force-quit your game. It only guards what comes IN to you and
    /// sends nothing, so other players are never affected.
    ///
    /// What it stops:
    ///  - Projectile impact spam: the main lag attack. Impact effects are capped
    ///    to a couple per frame, and dead projectiles can't keep firing collisions.
    ///  - Cosmetic / colour request floods: rate-limited to a sane rate.
    ///  - Oversized join-with-items data, malformed signal and map events.
    ///  - The mines-skeleton force quit (anti app-quit).
    ///  - Garbage spawn and bad throw velocities that crash the client.
    ///
    /// Voice-based crashes are handled by the separate Anti Voice Crash mod.
    ///
    /// The set of attack surfaces and the validation logic are adapted from the
    /// defensive AntiCrash patches in ii's Stupid Menu (GPL-3.0, Goldentrophy
    /// Software).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class AntiCrashMod : Mod
    {
        private static Harmony _harmony;
        private static bool _active;
        private static int _blocked;

        public AntiCrashMod()
        {
            Name = "Anti Crash";
            isToggle = true;
            AddSetting(ModSetting.Info("status", "Protection",
                "Blocks lag, crash and force-quit attacks aimed at you",
                () => _active ? (_blocked > 0 ? _blocked + " blocked" : "On · watching") : "Off"));
            AddSetting(ModSetting.Info("note", "Note", "Only guards incoming attacks",
                () => "Sends nothing; other players are unaffected"));
        }

        public override void OnEnable()
        {
            Patch();
            _active = true;
            _impactFrame = -1;
            _cosmetics.Clear();
            _colors.Clear();
        }

        public override void OnDisable()
        {
            _active = false;
        }

        // ------------------------------------------------------------------
        // Patching: done once, then every prefix is gated by _active.

        private static void Patch()
        {
            if (_harmony != null) return;
            _harmony = new Harmony("nonsense.anticrash");

            // Projectile impact spam (the lag attack): cap impact effects per
            // frame and ignore collisions from a projectile that's dying.
            foreach (string name in new[] { "OnCollisionEnter", "OnCollisionStay", "OnTriggerEnter", "SpawnImpactEffect" })
                Try(typeof(SlingshotProjectile), name, nameof(ProjectilePrefix));

            Try(typeof(VRRig), "RequestCosmetics", nameof(RequestCosmeticsPrefix));
            Try(typeof(VRRig), "RequestMaterialColor", nameof(RequestColorPrefix));
            Try(typeof(VRRig), "DroppedByPlayer", nameof(DroppedPrefix));
            Try(AccessTools.TypeByName("GorillaWrappedSerializer"), "FailedToSpawn", nameof(FailedToSpawnPrefix));
            Try(typeof(GameEntityManager), "JoinWithItemsRPC", nameof(JoinWithItemsPrefix));
            Try(typeof(GTSignalRelay), "Photon.Realtime.IOnEventCallback.OnEvent", nameof(SignalEventPrefix));
            Try(typeof(LuauVm), "OnEvent", nameof(LuauEventPrefix));
            Try(typeof(SecondLookSkeleton), "FloatPlayer", nameof(SkeletonPrefix));
            Try(typeof(SecondLookSkeleton), "ChuckPlayer", nameof(SkeletonPrefix));
        }

        private static void Try(Type type, string method, string prefix)
        {
            if (type == null) return;
            try
            {
                MethodBase target = AccessTools.Method(type, method);
                if (target == null)
                {
                    Plugin.Log?.LogInfo("Anti Crash: " + type.Name + "." + method + " not found, skipped.");
                    return;
                }
                _harmony.Patch(target, prefix: new HarmonyMethod(typeof(AntiCrashMod), prefix));
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Anti Crash patch failed for " + method + ": " + e.Message);
            }
        }

        // ------------------------------------------------------------------
        // Projectile impact spam.

        private const int MaxImpactsPerFrame = 2;
        private static int _impactFrame = -1;
        private static int _impactsThisFrame;
        private static readonly FieldInfo _launched = AccessTools.Field(typeof(SlingshotProjectile), "particleLaunched");
        private static readonly FieldInfo _deactivating = AccessTools.Field(typeof(SlingshotProjectile), "isDeactivating");

        private static bool ProjectilePrefix(SlingshotProjectile __instance, MethodBase __originalMethod)
        {
            if (!_active) return true;
            if (__instance != null && _launched != null && _deactivating != null
                && (bool)_launched.GetValue(__instance) && (bool)_deactivating.GetValue(__instance))
            { _blocked++; return false; }
            if (__originalMethod.Name != "SpawnImpactEffect") return true;

            if (_impactFrame != Time.frameCount)
            {
                _impactFrame = Time.frameCount;
                _impactsThisFrame = 0;
            }
            if (++_impactsThisFrame <= MaxImpactsPerFrame) return true;
            _blocked++;
            return false;
        }

        // ------------------------------------------------------------------
        // Cosmetic / colour request floods: at most 15 a second on your rig.

        private const int MaxRequestsPerSecond = 15;
        private static readonly List<float> _cosmetics = new List<float>();
        private static readonly List<float> _colors = new List<float>();

        private static bool RequestCosmeticsPrefix(VRRig __instance) => AllowRequest(__instance, _cosmetics);
        private static bool RequestColorPrefix(VRRig __instance) => AllowRequest(__instance, _colors);

        private static bool AllowRequest(VRRig rig, List<float> stamps)
        {
            if (!_active || rig == null || !rig.isLocal) return true;
            float now = Time.time;
            stamps.Add(now);
            stamps.RemoveAll(t => now - t > 1f);
            if (stamps.Count < MaxRequestsPerSecond) return true;
            _blocked++;
            return false;
        }

        // ------------------------------------------------------------------
        // A bad (NaN / huge) throw velocity on your rig can crash the client.

        private static bool DroppedPrefix(VRRig __instance, Vector3 throwVelocity)
        {
            if (!_active || __instance == null || !__instance.isLocal) return true;
            if (Finite(throwVelocity.x) && Finite(throwVelocity.y) && Finite(throwVelocity.z)) return true;
            _blocked++;
            return false;
        }

        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        // ------------------------------------------------------------------
        // A failed spawn left active can crash in a loop: disable and skip it.

        private static bool FailedToSpawnPrefix(object __instance)
        {
            if (!_active) return true;
            var component = __instance as Component;
            if (component != null && component.gameObject != null) component.gameObject.SetActive(false);
            _blocked++;
            return false;
        }

        // ------------------------------------------------------------------
        // Oversized join-with-items data crashes the item system.

        private static bool JoinWithItemsPrefix(byte[] stateData)
        {
            if (!_active) return true;
            if (stateData == null || stateData.Length <= 255) return true;
            _blocked++;
            return false;
        }

        // ------------------------------------------------------------------
        // Malformed signal-relay event (code 186) with a bad payload.

        private static bool SignalEventPrefix(EventData eventData)
        {
            if (!_active || eventData == null) return true;
            if (eventData.Code == 186 && eventData.CustomData is object[] array)
            {
                if (array.Length == 0 || !(array[0] is int)) { _blocked++; return false; }
            }
            return true;
        }

        // ------------------------------------------------------------------
        // A map (Luau) event telling the game to kick YOU out: block it.

        private static bool LuauEventPrefix(EventData eventData)
        {
            if (!_active || eventData == null) return true;
            try
            {
                if (eventData.Code != 180) return true;             // only the Luau RPC channel
                if (!(eventData.CustomData is object[] args) || args.Length < 2) return true;
                string command = args[0] as string ?? string.Empty;
                if (command != "leaveGame" || PhotonNetwork.LocalPlayer == null) return true;
                int me = PhotonNetwork.LocalPlayer.ActorNumber;
                int target = args[1] is double d ? (int)d : (args[1] is int n ? n : -1);
                if (target == me && eventData.Sender != me)
                {
                    _blocked++;
                    return false;
                }
            }
            catch { }
            return true;
        }

        // ------------------------------------------------------------------
        // Mines-skeleton force quit (anti app-quit).

        private static bool SkeletonPrefix()
        {
            if (!_active) return true;
            _blocked++;
            return false;
        }
    }
}
