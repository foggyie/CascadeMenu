using System;
using System.Reflection;
using HarmonyLib;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Fixes a Gorilla Tag bug that empties the leaderboard and leaves players
    /// frozen at 0, 0, 0 (while you can still hear them).
    ///
    /// Every GrowingSnowballThrowable subscribes to VRRigCache.OnRigActivated /
    /// OnRigDeactivated in Awake but never unsubscribes when it is destroyed.
    /// Once a growing snowball is gone (it happens over a long VR session),
    /// the next room join calls the dead snowball, it throws, and the throw
    /// aborts VRRigCache.OnJoinedRoom: the remaining players never get a rig.
    ///
    /// Here: destroyed snowballs are unsubscribed, a dead one is skipped (and
    /// removed) instead of throwing, and any error inside these callbacks is
    /// swallowed so rig setup always finishes for every player.
    /// </summary>
    internal static class RigEventGuard
    {
        private static readonly MethodInfo Activated = AccessTools.Method(typeof(GrowingSnowballThrowable), "VRRigActivated");
        private static readonly MethodInfo Deactivated = AccessTools.Method(typeof(GrowingSnowballThrowable), "VRRigDeactivated");
        private static int _fixed;

        internal static int Fixed { get { return _fixed; } }

        /// <summary>Removes this snowball's two rig callbacks from VRRigCache.</summary>
        internal static void Unhook(object snowball)
        {
            if (snowball == null) return;
            Remove("OnRigActivated", snowball, Activated);
            Remove("OnRigDeactivated", snowball, Deactivated);
        }

        private static void Remove(string eventName, object target, MethodInfo method)
        {
            if (method == null) return;
            try
            {
                Delegate handler = Delegate.CreateDelegate(typeof(Action<RigContainer>), target, method, false);
                if (handler == null) return;
                EventInfo info = typeof(VRRigCache).GetEvent(eventName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo remove = info != null ? info.GetRemoveMethod(true) : null;
                if (remove != null) remove.Invoke(null, new object[] { handler });
            }
            catch { }
        }

        /// <summary>True when the Unity object behind this snowball was destroyed.</summary>
        internal static bool IsDead(GrowingSnowballThrowable snowball)
        {
            return snowball == null; // Unity's null check: true for destroyed objects too
        }

        internal static void CountFix()
        {
            _fixed++;
            if (_fixed == 1) UnityEngine.Debug.Log("[Nonsense] Removed a destroyed snowball from the rig events (game bug that freezes players at 0,0,0).");
        }
    }

    [HarmonyPatch(typeof(GrowingSnowballThrowable), "VRRigActivated")]
    internal static class SnowballRigActivatedGuard
    {
        [HarmonyPrefix]
        private static bool Prefix(GrowingSnowballThrowable __instance)
        {
            if (!RigEventGuard.IsDead(__instance)) return true;
            RigEventGuard.Unhook(__instance);
            RigEventGuard.CountFix();
            return false;
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            return null; // never let a snowball stop the other players' rigs
        }
    }

    [HarmonyPatch(typeof(GrowingSnowballThrowable), "VRRigDeactivated")]
    internal static class SnowballRigDeactivatedGuard
    {
        [HarmonyPrefix]
        private static bool Prefix(GrowingSnowballThrowable __instance)
        {
            if (!RigEventGuard.IsDead(__instance)) return true;
            RigEventGuard.Unhook(__instance);
            RigEventGuard.CountFix();
            return false;
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            return null;
        }
    }

    [HarmonyPatch(typeof(GrowingSnowballThrowable), "OnDestroy")]
    internal static class SnowballDestroyUnhook
    {
        [HarmonyPostfix]
        private static void Postfix(GrowingSnowballThrowable __instance)
        {
            RigEventGuard.Unhook(__instance);
        }
    }

    /// <summary>
    /// The same kind of game bug in pickup cosmetics: RigOwnedPhysicsBody's
    /// connect / disconnect handlers throw when their rig is gone, which
    /// interrupts enabling or disabling the cosmetic. Swallow just those.
    /// </summary>
    [HarmonyPatch]
    internal static class PhysicsBodyConnectGuard
    {
        private static Type _type;

        private static bool Prepare()
        {
            _type = AccessTools.TypeByName("RigOwnedPhysicsBody");
            return _type != null && AccessTools.Method(_type, "OnNetConnect") != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(_type, "OnNetConnect");
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            return __exception is NullReferenceException ? null : __exception;
        }
    }

    [HarmonyPatch]
    internal static class PhysicsBodyDisconnectGuard
    {
        private static Type _type;

        private static bool Prepare()
        {
            _type = AccessTools.TypeByName("RigOwnedPhysicsBody");
            return _type != null && AccessTools.Method(_type, "OnNetDisconnect") != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(_type, "OnNetDisconnect");
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            return __exception is NullReferenceException ? null : __exception;
        }
    }
}
