using System;
using System.Collections.Generic;
using CascadeMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace CascadeMenu.Mods.Player
{
    /// <summary>
    /// Anti Voice Crash (defensive): some clients try to crash you by opening a
    /// flood of voice streams at once, which overwhelms the voice decoder. This
    /// watches how many new voice streams each player opens and, past a safe
    /// rate, quietly drops the extra ones so your game keeps running. Normal
    /// talking opens one stream, so real voices are never affected.
    ///
    /// It only guards what comes IN to you, and sends nothing.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class AntiVoiceCrashMod : Mod
    {
        internal static AntiVoiceCrashMod Instance;
        private static Harmony _harmony;
        private static bool _active;
        private static int _blocked;

        // A player may open this many new voice streams within the window before
        // the extras are dropped. Talking opens one, so this is very safe.
        private const int MaxPerWindow = 6;
        private const float WindowSeconds = 3f;

        private sealed class Window
        {
            public int Count;
            public float Since;
        }

        private static readonly Dictionary<int, Window> Recent = new Dictionary<int, Window>();

        public AntiVoiceCrashMod()
        {
            Name = "Anti Voice Crash";
            isToggle = true;
            Instance = this;
            AddSetting(ModSetting.Info("status", "Protection", "Drops voice-stream floods aimed at you",
                () => _active ? (_blocked > 0 ? _blocked + " blocked" : "On · watching") : "Off"));
        }

        public override void OnEnable()
        {
            if (!Patch())
            {
                ModKit.Notify("Anti Voice Crash", "This game build's voice system was not found.");
                SetActive(false);
                return;
            }
            _active = true;
            Recent.Clear();
        }

        public override void OnDisable()
        {
            _active = false;
            Recent.Clear();
        }

        private static bool Patch()
        {
            if (_harmony != null) return true;
            try
            {
                // Photon.Voice.Unity.VoiceConnection.OnRemoteVoiceInfo(int channelId,
                //   int playerId, byte voiceId, VoiceInfo voiceInfo, ref RemoteVoiceOptions options)
                var target = AccessTools.Method("Photon.Voice.Unity.VoiceConnection:OnRemoteVoiceInfo");
                if (target == null) return false;
                _harmony = new Harmony("cascade.antivoicecrash");
                _harmony.Patch(target, prefix: new HarmonyMethod(typeof(AntiVoiceCrashMod), nameof(InfoPrefix)));
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Anti Voice Crash patch failed: " + exception.Message);
                return false;
            }
        }

        /// <summary>
        /// Runs before a new remote voice stream is set up. Returning false skips
        /// it, so a player flooding you with streams is throttled to a safe rate.
        /// </summary>
        private static bool InfoPrefix(int playerId)
        {
            if (!_active) return true;
            try
            {
                float now = Time.unscaledTime;
                Window window;
                if (!Recent.TryGetValue(playerId, out window) || now - window.Since > WindowSeconds)
                {
                    window = new Window { Count = 0, Since = now };
                    Recent[playerId] = window;
                }
                window.Count++;
                if (window.Count > MaxPerWindow)
                {
                    _blocked++;
                    return false; // drop this extra stream
                }
            }
            catch
            {
                return true; // never let the guard itself break voice
            }
            return true;
        }
    }
}
