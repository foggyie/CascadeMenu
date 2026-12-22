using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;

namespace NonsenseMenu.Mods.PhotonBots
{
    /// <summary>
    /// Splits the PhotonBots page into sub-tabs (Bots, Moves, Sound, Style) the
    /// same way ModLayout arranges the built-in pages. ModLayout's table is
    /// private, so the entries are added through reflection instead of editing
    /// that file; when the table cannot be found the page simply stays flat.
    /// </summary>
    internal static class PhotonBotsLayout
    {
        private static bool _done;

        internal static void Register()
        {
            if (_done) return;
            _done = true;
            try
            {
                FieldInfo field = typeof(ModLayout).GetField("Places", BindingFlags.NonPublic | BindingFlags.Static);
                var places = field != null ? field.GetValue(null) as Dictionary<string, ModLayout.Place> : null;
                if (places == null) return;

                Put(places, "Bots", "Control", nameof(RunBotsMod), nameof(BotsJoinMeMod), nameof(BotsFollowMod), nameof(BotsPauseMod));
                Put(places, "Bots", "Room", nameof(RoomInfoMod), nameof(EventMonitorMod), nameof(BotsJoinMyRoomMod), nameof(BotsAutoJoinMod));
                Put(places, "Bots", "One Bot", nameof(BotsSelectedMod));
                Put(places, "Bots", "Accounts", nameof(AccountsManagerMod), nameof(SignInWithQrMod));
                Put(places, "Moves", "Pattern", nameof(BotsMovementMod), nameof(BotsTuneMod), nameof(BotsSnappyMod), nameof(BotsGestureMod));
                Put(places, "Moves", "Fun", nameof(BotsSpinMod), nameof(BotsSpazArmsMod), nameof(BotsSpazRigMod),
                    nameof(BotsTeleportMod), nameof(BotsJumpscareMod), nameof(BotsGrabMod));
                Put(places, "Sound", null, nameof(BotsSoundMod), nameof(BotsCopyMicMod), nameof(BotsMicVisualizerMod));
                Put(places, "Style", null, nameof(BotsLookMod), nameof(BotsCosmeticsMod), nameof(BotsSpazMod));
            }
            catch (System.Exception e)
            {
                Plugin.Log?.LogWarning("[PhotonBots] page layout skipped: " + e.Message);
            }
        }

        private static void Put(Dictionary<string, ModLayout.Place> places, string group, string sub, params string[] mods)
        {
            foreach (string mod in mods)
            {
                if (places.ContainsKey(mod)) continue;
                places[mod] = new ModLayout.Place { Page = "PhotonBots", Group = group, Sub = sub, Order = places.Count };
            }
        }
    }
}
