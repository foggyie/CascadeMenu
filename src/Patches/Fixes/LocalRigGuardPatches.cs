using HarmonyLib;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Keeps the local VRRig alive and prevents PostTick from running while
    /// VRRig.LocalRig is intentionally paused/disabled by rig mods.
    /// </summary>
    internal static class LocalRigGuardPatches
    {
        private static bool _guardMod;
        private static int _holds;

        /// <summary>Set by the Local Rig Guard mod.</summary>
        internal static bool Enabled
        {
            get { return _guardMod || _holds > 0; }
            set { _guardMod = value; }
        }

        /// <summary>Ghost / Invisible hold the guard while they pause the rig (reference counted).</summary>
        internal static void Hold() { _holds++; }
        internal static void Unhold() { _holds = System.Math.Max(0, _holds - 1); }

        [HarmonyPatch(typeof(VRRig), "OnDisable")]
        internal static class OnDisablePatch
        {
            private static bool Prefix(VRRig __instance)
            {
                return !Enabled || __instance == null || !__instance.isLocal;
            }
        }

        [HarmonyPatch(typeof(VRRig), "Awake")]
        internal static class AwakePatch
        {
            private static bool Prefix(VRRig __instance)
            {
                return !Enabled || __instance == null || __instance.gameObject.name != "Local Gorilla Player(Clone)";
            }
        }

        [HarmonyPatch(typeof(VRRig), "PostTick")]
        internal static class PostTickPatch
        {
            private static bool Prefix(VRRig __instance)
            {
                return !Enabled || __instance == null || !__instance.isLocal || __instance.enabled;
            }
        }
    }
}
