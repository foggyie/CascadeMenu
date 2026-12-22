using System;
using HarmonyLib;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Installs and uninstalls all Harmony patches in <c>NonsenseMenu.Patches</c>.
    /// Each patch is applied individually with safe error handling so a game update
    /// affecting one target never breaks the rest of the menu.
    /// </summary>
    internal static class PatchManager
    {
        private static Harmony _harmony;

        private static bool TryPatch(Type patchType, string feature)
        {
            try
            {
                _harmony.CreateClassProcessor(patchType).Patch();
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning(
                    "Nonsense: " + feature + " patch skipped (" + exception.Message + ").");
                return false;
            }
        }

        internal static void Install()
        {
            if (_harmony != null)
            {
                return;
            }

            _harmony = new Harmony(PluginInfo.GUID + ".patches");

            int installed = 0;
            if (TryPatch(typeof(HandLinkBlockPatch), "hand link block")) installed++;
            if (TryPatch(typeof(HandTouchPressPatch), "hand touch press")) installed++;
            // Voice crasher guard: broken voice stream info crashes Unity in AudioClip.Create.
            if (TryPatch(typeof(VoiceStreamGuard), "voice stream guard")) installed++;
            if (TryPatch(typeof(VoiceClipGuard), "voice clip guard")) installed++;
            // Game bug fixes: dead snowballs breaking rig setup (players at 0,0,0, empty leaderboard).
            if (TryPatch(typeof(SnowballRigActivatedGuard), "snowball rig activated guard")) installed++;
            if (TryPatch(typeof(SnowballRigDeactivatedGuard), "snowball rig deactivated guard")) installed++;
            if (TryPatch(typeof(SnowballDestroyUnhook), "snowball destroy unhook")) installed++;
            if (TryPatch(typeof(PhysicsBodyConnectGuard), "physics body connect guard")) installed++;
            if (TryPatch(typeof(PhysicsBodyDisconnectGuard), "physics body disconnect guard")) installed++;
            if (TryPatch(typeof(HandTouchPollPatch), "hand touch poll")) installed++;
            if (TryPatch(typeof(FlyGravityPatch), "fly gravity")) installed++;
            if (TryPatch(typeof(LocalRigGuardPatches.OnDisablePatch), "rig guard OnDisable")) installed++;
            if (TryPatch(typeof(LocalRigGuardPatches.AwakePatch), "rig guard Awake")) installed++;
            if (TryPatch(typeof(LocalRigGuardPatches.PostTickPatch), "rig guard PostTick")) installed++;
            if (TryPatch(typeof(PlatformDeployerPatch), "instant platform gadget")) installed++;
            if (TryPatch(typeof(QuitBoxSafetyPatch), "no quit box")) installed++;
            if (TryPatch(typeof(GTPlayerStatsSpoofPatch), "stat spoofer")) installed++;
            if (TryPatch(typeof(SetupVoicePatch), "high quality mic")) installed++;
            if (TryPatch(typeof(CrashGuardPatch), "crash protection")) installed++;
            // Throwable spam: unlimited hit effects exhaust the effect pool and FMOD audio channels.
            if (TryPatch(typeof(ImpactFloodGuard), "impact flood guard")) installed++;
            // Hard cap on the game's effect pools so they can never grow unbounded and starve FMOD.
            if (TryPatch(typeof(PoolFloodGuard), "pool flood guard")) installed++;
            if (TryPatch(typeof(SnowballColorPatch), "snowball color")) installed++;
            if (TryPatch(typeof(StepSplashPatch), "step splashes")) installed++;
            if (TryPatch(typeof(ProjectileColorPatch), "projectile color")) installed++;
            if (TryPatch(typeof(SnowballHeldColorPatch), "held snowball color")) installed++;
            if (TryPatch(typeof(SnowballLaunchColorPatch), "thrown snowball color")) installed++;
            // Safety / privacy: cap our own outgoing traffic; opt out of usage analytics.
            if (TryPatch(typeof(OutgoingEventLimiter), "outgoing event limiter")) installed++;
            if (TryPatch(typeof(AnalyticsOptOut), "analytics opt-out")) installed++;
            // Menu name: show your own name instead of "Nonsense" on our text.
            if (TryPatch(typeof(MenuBrandTextPatch), "menu name")) installed++;

            Plugin.Log?.LogInfo("Nonsense installed " + installed + " Harmony patches.");
        }

        internal static void Uninstall()
        {
            if (_harmony == null)
            {
                return;
            }

            try
            {
                _harmony.UnpatchSelf();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense could not remove patches: " + exception.Message);
            }

            _harmony = null;
        }
    }
}
