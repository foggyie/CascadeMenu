using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Defensive guard against throwable spam (popcorn, mashed potato, cracked
    /// plates, fireworks, slingshot ammo, builder blocks...).
    ///
    /// Every impact takes a hit effect out of the game's object pool and plays
    /// its sound. The pool has no upper limit, so a player flooding the room
    /// makes your game create thousands of effect objects, and Unity's audio
    /// engine (FMOD) runs out of channels ("Not enough memory or resources")
    /// until the game stalls or closes.
    ///
    /// Real play produces a handful of impacts per second. Past a generous
    /// budget, extra impact effects are skipped: the throw itself still
    /// happens, you just do not see or hear the splash. Nothing is sent to the
    /// server. Follows Settings → Safety → Crash Protection.
    /// </summary>
    [HarmonyPatch]
    internal static class ImpactFloodGuard
    {
        private const float Burst = 40f;        // impacts allowed back to back
        private const float PerSecond = 25f;    // sustained impacts per second

        private static float _tokens = Burst;
        private static float _last;
        private static int _skipped;
        private static float _lastNotice = -100f;

        internal static int Skipped { get { return _skipped; } }

        private static readonly string[] Owners =
        {
            "SlingshotProjectile",
            "GorillaTagScripts.Builder.BuilderProjectile",
            "GorillaTag.Cosmetics.Summer.Projectile",
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in Owners)
            {
                System.Type type = AccessTools.TypeByName(name);
                MethodInfo method = type != null ? AccessTools.DeclaredMethod(type, "SpawnImpactEffect") : null;
                if (method != null) yield return method;
            }
        }

        private static bool Prepare()
        {
            foreach (MethodBase _ in TargetMethods()) return true;
            return false;
        }

        private static bool Enabled
        {
            get
            {
                Menu.NonsenseMenuBehaviour menu = Menu.NonsenseMenuBehaviour.Instance;
                return menu == null || menu.Config == null || menu.Config.CrashProtection.Value;
            }
        }

        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (!Enabled) return true;

            float now = UnityEngine.Time.unscaledTime;
            _tokens = UnityEngine.Mathf.Min(Burst, _tokens + (now - _last) * PerSecond);
            _last = now;
            if (_tokens >= 1f)
            {
                _tokens -= 1f;
                return true;
            }

            _skipped++;
            if (now - _lastNotice >= 15f)
            {
                _lastNotice = now;
                UnityEngine.Debug.LogWarning("[Nonsense] Impact flood: skipping extra hit effects (" + _skipped + " so far).");
                try
                {
                    UI.StandaloneNotificationOverlay.Notify("Spam blocked",
                        "Someone is flooding the room with throwables. Extra hit effects are skipped so your game keeps running.");
                }
                catch { }
            }
            return false;
        }
    }
}
