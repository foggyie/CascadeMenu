using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods
{
    /// <summary>
    /// Custom properties are sent to the server and to everyone in the room, and
    /// players have reported bans after setting them. Anything that sets one
    /// goes through here: the first press only warns, a second press soon after
    /// does it. It works the same in every menu style and from a keybind.
    /// </summary>
    internal static class BanWarning
    {
        internal const string Short = "WARNING: players have reported bans for this. Everyone in the room and the game's servers can see it.";
        private const float Window = 10f;

        private static readonly Dictionary<string, float> Asked = new Dictionary<string, float>();

        /// <summary>True when the player was warned a moment ago and pressed again.</summary>
        internal static bool Confirmed(string what)
        {
            float at, now = Time.unscaledTime;
            // Under half a second is a double click or a shaky press, not an answer.
            if (Asked.TryGetValue(what, out at) && now - at < Window)
            {
                if (now - at < 0.5f) return false;
                Asked.Remove(what);
                return true;
            }
            Asked[what] = now;
            ModKit.Notify("Ban risk: " + what, "Players have reported bans for setting custom properties. Press again within 10 seconds to do it anyway.");
            return false;
        }
    }
}
