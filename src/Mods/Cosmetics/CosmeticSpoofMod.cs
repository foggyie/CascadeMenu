using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using GorillaNetworking;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Cosmetics
{
    /// <summary>
    /// Spoof All Cosmetics: every cosmetic shows as unlocked in YOUR game, so
    /// you can wear any of them in the wardrobe and see them on yourself
    /// (mirror, first person). Client side only: nothing is bought or sent to
    /// the server, and other players still see only what you really own.
    /// Turning it off re-locks exactly the items it added.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class CosmeticSpoofMod : Mod
    {
        internal static bool Active;
        private static Harmony _harmony;
        private readonly List<string> _added = new List<string>();

        public CosmeticSpoofMod()
        {
            Name = "Spoof All Cosmetics";
            isToggle = true;
            AddSetting(ModSetting.Info("note", "Who sees it", "Only you: other players see what you really own",
                () => Active ? _added.Count + " item(s) spoofed (only you see them)" : "Off"));
        }

        public override void OnEnable()
        {
            CosmeticsController controller = CosmeticsController.instance;
            if (controller == null || controller.allCosmetics == null || controller.allCosmetics.Count == 0)
            {
                ModKit.Notify("Cosmetics", "The cosmetics have not loaded yet: try again after logging in");
                SetActive(false);
                return;
            }

            Patch();
            Active = true;

            var owned = new HashSet<string>();
            if (controller.unlockedCosmetics != null)
                foreach (CosmeticsController.CosmeticItem item in controller.unlockedCosmetics) owned.Add(item.itemName);

            _added.Clear();
            foreach (CosmeticsController.CosmeticItem item in controller.allCosmetics)
            {
                string id = item.itemName;
                if (string.IsNullOrEmpty(id) || id == "null" || owned.Contains(id)) continue;
                try
                {
                    controller.UnlockItem(id, false);
                    _added.Add(id);
                }
                catch { }
            }
            Refresh(controller);
            ModKit.Notify("Cosmetics", "Spoofed " + _added.Count + " cosmetics (only you see them)");
        }

        public override void OnDisable()
        {
            Active = false;
            CosmeticsController controller = CosmeticsController.instance;
            if (controller != null)
            {
                for (int i = 0; i < _added.Count; i++)
                {
                    try { controller.UnlockItem(_added[i], true); } catch { }
                }
                Refresh(controller);
            }
            _added.Clear();
        }

        private static void Refresh(CosmeticsController controller)
        {
            try { controller.RefreshWardrobesAfterUnlockChange(); } catch { }
            try { controller.UpdateWornCosmetics(true); } catch { }
            try { if (VRRig.LocalRig != null) VRRig.LocalRig.RefreshCosmetics(); } catch { }
        }

        // -----------------------------------------------------------------
        // Your own rig asks "am I allowed to show this?" — say yes while on.
        // Other players' copies of you use the server's list, so they never do.
        // -----------------------------------------------------------------
        private static void Patch()
        {
            if (_harmony != null) return;
            try
            {
                _harmony = new Harmony("nonsense.cosmetic.spoof");
                var target = AccessTools.Method(typeof(VRRig), "IsItemAllowed", new[] { typeof(string) });
                if (target != null)
                    _harmony.Patch(target, postfix: new HarmonyMethod(typeof(CosmeticSpoofMod), nameof(AllowPostfix)));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Nonsense] Cosmetic spoof patch failed: " + e.Message);
            }
        }

        private static void AllowPostfix(VRRig __instance, ref bool __result)
        {
            if (!Active || __result || __instance == null) return;
            if (__instance.isOfflineVRRig || __instance == VRRig.LocalRig) __result = true;
        }
    }
}
