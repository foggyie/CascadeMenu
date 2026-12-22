using System;
using System.Runtime.CompilerServices;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Mute Hand Taps: silences the tap sounds hands make on surfaces —
    /// other players', yours, or both, or just quieter. Only for you: other
    /// players still hear taps normally.
    ///
    /// The game plays taps two ways: the old VRRig.PlayHandTapLocal, and (most
    /// taps now) a hand effect: VRRig.SetHandEffectData fills a
    /// HandEffectContext whose Sound / Volume the FX system plays. Both are
    /// patched; the tap particles stay as they are.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class MuteHandTapsMod : Mod
    {
        private static readonly string[] Whose = { "Everyone", "Other players", "Only mine" };

        internal static bool Active;
        internal static int Target;          // 0 everyone, 1 others, 2 mine
        internal static float Volume;        // 0 = silent
        private static Harmony _harmony;

        // Which hand effects belong to your own gorilla (set each time the game fills one).
        private static readonly ConditionalWeakTable<object, StrongBox<bool>> Mine =
            new ConditionalWeakTable<object, StrongBox<bool>>();

        public MuteHandTapsMod()
        {
            Name = "Mute Hand Taps";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("who", "Whose taps", "Which hand tap sounds to mute",
                Whose, () => Target, v => Target = v));
            AddSetting(ModSetting.Slider("volume", "Volume", "0% = silent; higher keeps them but quieter",
                0f, 1f, () => Volume, v => Volume = v, v => v <= 0.001f ? "Muted" : Mathf.RoundToInt(v * 100f) + "%"));
        }

        public override void OnEnable()
        {
            Patch();
            Active = true;
        }

        public override void OnDisable()
        {
            Active = false;
        }

        private static void Patch()
        {
            if (_harmony != null) return;
            _harmony = new Harmony("nonsense.mute.handtaps");
            int patched = 0;

            // Old path: PlayHandTapLocal(int audioClipIndex, bool isLeftHand, float tapVolume).
            patched += TryPatch(AccessTools.Method(typeof(VRRig), "PlayHandTapLocal"), nameof(LocalPrefix), true);

            // Hand effect path: remember whose effect it is, then adjust what the FX system reads.
            patched += TryPatch(AccessTools.Method(typeof(VRRig), "SetHandEffectData"), nameof(EffectDataPostfix), false);
            Type context = AccessTools.TypeByName("HandEffectContext");
            if (context != null)
            {
                patched += TryPatch(AccessTools.PropertyGetter(context, "Sound"), nameof(SoundPostfix), false);
                patched += TryPatch(AccessTools.PropertyGetter(context, "Volume"), nameof(VolumePostfix), false);
            }
            if (patched < 4) Debug.LogWarning("[Nonsense] Mute hand taps: only " + patched + " of 4 hooks found (game update?)");
        }

        private static int TryPatch(System.Reflection.MethodBase target, string method, bool prefix)
        {
            if (target == null) return 0;
            try
            {
                var hm = new HarmonyMethod(typeof(MuteHandTapsMod), method);
                if (prefix) _harmony.Patch(target, prefix: hm);
                else _harmony.Patch(target, postfix: hm);
                return 1;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Nonsense] Mute hand taps hook " + target.Name + " failed: " + e.Message);
                return 0;
            }
        }

        private static bool IsMine(VRRig rig)
        {
            return rig != null && (rig.isOfflineVRRig || rig == VRRig.LocalRig);
        }

        /// <summary>Should a tap from your own (or someone else's) gorilla be changed?</summary>
        private static bool Applies(bool mine)
        {
            if (!Active) return false;
            if (Target == 1 && mine) return false;
            if (Target == 2 && !mine) return false;
            return true;
        }

        private static bool LocalPrefix(VRRig __instance, ref float tapVolume)
        {
            if (__instance == null || !Applies(IsMine(__instance))) return true;
            if (Volume <= 0.001f) return false;   // silent: skip the sound entirely
            tapVolume *= Volume;
            return true;
        }

        // SetHandEffectData(HandEffectContext effectContext, ...): HandEffectContext is internal, so object.
        private static void EffectDataPostfix(VRRig __instance, object effectContext)
        {
            if (effectContext == null || __instance == null) return;
            bool mine = IsMine(__instance);
            if (Mine.TryGetValue(effectContext, out StrongBox<bool> box)) box.Value = mine;
            else Mine.Add(effectContext, new StrongBox<bool>(mine));
        }

        private static bool AppliesTo(object context)
        {
            if (!Active || context == null) return false;
            bool mine = Mine.TryGetValue(context, out StrongBox<bool> box) && box.Value;
            return Applies(mine);
        }

        // HandEffectContext.Sound: no clip = the FX system plays no sound (particles still show).
        private static void SoundPostfix(object __instance, ref AudioClip __result)
        {
            if (Volume <= 0.001f && AppliesTo(__instance)) __result = null;
        }

        // HandEffectContext.Volume: quieter taps.
        private static void VolumePostfix(object __instance, ref float __result)
        {
            if (Volume > 0.001f && AppliesTo(__instance)) __result *= Volume;
        }
    }
}
