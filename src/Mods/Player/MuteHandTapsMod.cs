using CascadeMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace CascadeMenu.Mods.Player
{
    /// <summary>
    /// Mute Hand Taps: silences the tap sounds hands make on surfaces —
    /// other players', yours, or both, or just quieter. Only for you: other
    /// players still hear taps normally. (Every tap sound goes through
    /// VRRig.PlayHandTapLocal, which this patches.)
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
            try
            {
                _harmony = new Harmony("cascade.mute.handtaps");
                var target = AccessTools.Method(typeof(VRRig), "PlayHandTapLocal");
                if (target != null) _harmony.Patch(target, prefix: new HarmonyMethod(typeof(MuteHandTapsMod), nameof(Prefix)));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Cascade] Mute hand taps patch failed: " + e.Message);
            }
        }

        // PlayHandTapLocal(int audioClipIndex, bool isLeftHand, float tapVolume)
        private static bool Prefix(VRRig __instance, ref float tapVolume)
        {
            if (!Active || __instance == null) return true;
            bool mine = __instance.isOfflineVRRig || __instance == VRRig.LocalRig;
            if (Target == 1 && mine) return true;
            if (Target == 2 && !mine) return true;
            if (Volume <= 0.001f) return false;   // silent: skip the sound entirely
            tapVolume *= Volume;
            return true;
        }
    }
}
