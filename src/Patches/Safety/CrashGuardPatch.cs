using System;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Defensive guard against crasher mods.
    ///
    /// Crashers work by sending a network message (a Photon RPC) built to make
    /// the receiving game allocate or loop over something enormous: an RPC with
    /// thousands of parameters, a multi-megabyte string, or a giant array. When
    /// the client tries to read it, it stalls or runs out of memory and dies.
    ///
    /// This drops any incoming RPC whose shape is clearly impossible for the
    /// real game, before Gorilla Tag ever touches its contents. Normal RPCs
    /// have a handful of small parameters, so legitimate play is unaffected.
    ///
    /// Controlled by Settings → Safety → Crash Protection (on by default).
    /// </summary>
    [HarmonyPatch(typeof(PhotonNetwork), "ExecuteRpc")]
    internal static class CrashGuardPatch
    {
        // Gorilla Tag's own RPCs carry only a few small parameters. These limits
        // sit far above anything legitimate but far below what a crasher needs.
        private const int MaxParams = 64;
        private const int MaxStringLength = 16000;
        private const int MaxArrayLength = 8192;

        private const byte RpcParametersKey = 4; // Photon stores the parameter array here

        private static int _dropped;
        private static float _lastLogTime;

        /// <summary>How many crash messages have been blocked this session.</summary>
        internal static int Dropped
        {
            get { return _dropped; }
        }

        private static bool Enabled
        {
            get
            {
                Menu.NonsenseMenuBehaviour menu = Menu.NonsenseMenuBehaviour.Instance;
                // Default to protecting even before the menu finishes loading.
                return menu == null || menu.Config == null || menu.Config.CrashProtection.Value;
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(Hashtable rpcData)
        {
            if (!Enabled || rpcData == null) return true;

            try
            {
                if (!rpcData.ContainsKey(RpcParametersKey)) return true;
                object[] parameters = rpcData[RpcParametersKey] as object[];
                if (parameters == null) return true;

                if (parameters.Length > MaxParams)
                {
                    return Drop("too many parameters (" + parameters.Length + ")");
                }

                for (int i = 0; i < parameters.Length; i++)
                {
                    object value = parameters[i];
                    if (value == null) continue;

                    string text = value as string;
                    if (text != null)
                    {
                        if (text.Length > MaxStringLength) return Drop("giant string (" + text.Length + " chars)");
                        continue;
                    }

                    Array array = value as Array;
                    if (array != null && array.Length > MaxArrayLength)
                    {
                        return Drop("giant array (" + array.Length + " items)");
                    }
                }
            }
            catch
            {
                // Never let the guard itself break networking: on any doubt, allow.
                return true;
            }

            return true;
        }

        private static bool Drop(string reason)
        {
            _dropped++;
            float now = UnityEngine.Time.unscaledTime;
            // Log the first hit, then at most once every 2 s so a flood cannot spam.
            if (_dropped == 1 || now - _lastLogTime > 2f)
            {
                _lastLogTime = now;
                Plugin.Log?.LogWarning("Nonsense crash protection blocked an RPC: " + reason + " (total " + _dropped + ").");
            }
            return false; // skip the original ExecuteRpc: the message is never processed
        }
    }
}
