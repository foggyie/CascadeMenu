using NonsenseMenu.Menu;
using HarmonyLib;
using TMPro;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Menu name: any text of ours set to something that says "Nonsense" shows
    /// the chosen name instead. Does nothing (one bool check) while the name is
    /// still Nonsense, and never touches the game's own text.
    /// </summary>
    [HarmonyPatch(typeof(TMP_Text), nameof(TMP_Text.text), MethodType.Setter)]
    internal static class MenuBrandTextPatch
    {
        private static void Prefix(TMP_Text __instance, ref string value)
        {
            if (!MenuBrand.Custom || value == null || value.IndexOf(MenuBrand.Default, System.StringComparison.Ordinal) < 0) return;
            if (__instance == null || !MenuBrand.IsOurs(__instance.transform)) return;
            value = MenuBrand.Rename(value);
        }
    }
}
