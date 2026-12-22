using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Outgoing event limiter: caps how many network events YOUR game sends
    /// per second, so a mod bug (or a stuck loop) can never flood the room.
    /// Normal play sends far fewer than the cap, so nothing changes.
    /// </summary>
    [HarmonyPatch]
    internal static class OutgoingEventLimiter
    {
        internal static bool Enabled = true;
        internal static int MaxPerSecond = 500;
        internal static int Blocked { get; private set; }

        private static float _windowStart;
        private static int _count;
        private static float _nextWarn;

        private static MethodBase TargetMethod()
        {
            System.Type client = AccessTools.TypeByName("Photon.Realtime.LoadBalancingClient");
            return client != null ? AccessTools.Method(client, "OpRaiseEvent") : null;
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static bool Prefix(byte eventCode)
        {
            if (!Enabled) return true;
            float now = Time.unscaledTime;
            if (now - _windowStart > 1f)
            {
                _windowStart = now;
                _count = 0;
            }
            if (++_count <= MaxPerSecond) return true;

            Blocked++;
            if (now >= _nextWarn)
            {
                _nextWarn = now + 5f;
                Debug.LogWarning("[Nonsense] Holding back network events: over " + MaxPerSecond + " per second (event " + eventCode + ").");
            }
            return false;
        }
    }

    /// <summary>
    /// Analytics opt-out: stops the game's usage analytics (Gorilla telemetry,
    /// LIV camera telemetry, PlayFab telemetry events) from being sent.
    /// Gameplay, login and purchases are not affected.
    /// </summary>
    [HarmonyPatch]
    internal static class AnalyticsOptOut
    {
        internal static bool Enabled = true;

        private static readonly string[][] Targets =
        {
            new[] { "GorillaTelemetry", "EnqueueTelemetryEvent" },
            new[] { "GorillaTelemetry", "FlushMothershipTelemetry" },
            new[] { "Liv.Lck.Telemetry.LckTelemetryClient", "SendTelemetry" },
            new[] { "PlayFab.PlayFabEventsAPI", "WriteTelemetryEvents" }
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string[] t in Targets)
            {
                System.Type type = AccessTools.TypeByName(t[0]);
                if (type == null) continue;
                foreach (MethodInfo method in AccessTools.GetDeclaredMethods(type))
                {
                    if (method.Name == t[1] && !method.IsAbstract && method.ReturnType == typeof(void)) yield return method;
                }
            }
        }

        private static bool Prepare()
        {
            foreach (MethodBase unused in TargetMethods()) return true;
            return false;
        }

        private static bool Prefix()
        {
            return !Enabled;
        }
    }
}
