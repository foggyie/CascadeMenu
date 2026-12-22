using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Defensive cap on the game's effect pools.
    ///
    /// Every impact, splash or burst takes an effect object out of a pool
    /// (SinglePool). The pool grows by one whenever an effect is needed while
    /// all of its instances are still playing, and it NEVER shrinks. Each new
    /// instance is a permanent AudioSource. Under a flood of throwables the
    /// hit-effect pools grow into the thousands, Unity's audio engine (FMOD)
    /// runs out of channels, and from then on every sound in the game fails
    /// with "Not enough memory or resources" — footsteps, taps, voice, all of
    /// it — until the game stalls or closes.
    ///
    /// This caps each effect pool at a generous size. Once a pool is full and
    /// nothing is free, the oldest playing effect is recycled instead of
    /// growing the pool, using the game's own pooling path. One splash may be
    /// cut short during a flood; nothing else changes, and normal play (far
    /// below the cap) is untouched. Follows Settings → Safety → Crash
    /// Protection.
    /// </summary>
    [HarmonyPatch]
    internal static class PoolFloodGuard
    {
        private const int MaxEffectInstances = 64;

        private static Type _poolType;
        private static FieldInfo _objectToPool;   // GameObject
        private static FieldInfo _inactivePool;   // Stack<GameObject>
        private static FieldInfo _activePool;     // Dictionary<int, GameObject>
        private static MethodInfo _push;          // Stack<GameObject>.Push

        private static int _recycled;

        internal static int Recycled { get { return _recycled; } }

        private static bool Prepare()
        {
            _poolType = AccessTools.TypeByName("SinglePool");
            if (_poolType == null) return false;
            _objectToPool = AccessTools.Field(_poolType, "objectToPool");
            _inactivePool = AccessTools.Field(_poolType, "inactivePool");
            _activePool = AccessTools.Field(_poolType, "activePool");
            if (_objectToPool == null || _inactivePool == null || _activePool == null) return false;
            if (_inactivePool.FieldType.IsGenericType)
                _push = _inactivePool.FieldType.GetMethod("Push");
            return _push != null && TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(_poolType, "Instantiate", new[] { typeof(bool) });
        }

        private static bool Enabled
        {
            get
            {
                Menu.NonsenseMenuBehaviour menu = Menu.NonsenseMenuBehaviour.Instance;
                return menu == null || menu.Config == null || menu.Config.CrashProtection.Value;
            }
        }

        private static bool IsEffectPool(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("VFX", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Impact", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [HarmonyPrefix]
        private static void Prefix(object __instance)
        {
            if (!Enabled || __instance == null) return;
            try
            {
                ICollection inactive = _inactivePool.GetValue(__instance) as ICollection;
                if (inactive == null || inactive.Count > 0) return; // a free one exists: no growth

                GameObject prefab = _objectToPool.GetValue(__instance) as GameObject;
                if (prefab == null || !IsEffectPool(prefab.name)) return;

                IDictionary active = _activePool.GetValue(__instance) as IDictionary;
                if (active == null || active.Count < MaxEffectInstances) return; // under cap: allow growth

                // At the cap with nothing free: recycle one playing effect rather than grow.
                IDictionaryEnumerator e = active.GetEnumerator();
                if (!e.MoveNext()) return;
                int key = (int)e.Key;
                GameObject reuse = e.Value as GameObject;
                active.Remove(key);
                if (reuse == null) return;

                reuse.SetActive(false);
                _push.Invoke(_inactivePool.GetValue(__instance), new object[] { reuse });
                _recycled++;
                // The original Instantiate now pops this instance back out: pool size stays fixed.
            }
            catch { }
        }
    }
}
