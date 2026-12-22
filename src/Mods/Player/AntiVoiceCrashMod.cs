using System;
using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Anti Voice Crash (defensive): guards the two ways other clients try to
    /// crash you through voice, and sends nothing itself.
    ///
    ///  1. Stream floods: a client opens a burst of new voice streams at once to
    ///     overwhelm the decoder. Past a safe rate the extra streams are dropped.
    ///     Normal talking opens one stream, so real voices are never affected.
    ///  2. Poisoned voice info: a client sends a voice stream whose sampling
    ///     rate, channel count, frame length or bitrate is out of range. The
    ///     classic bypass uses NEGATIVE values (e.g. SamplingRate -1073741816,
    ///     FrameDurationUs -1000000) while keeping Channels positive, so an
    ///     anti-crash that only checks upper bounds lets it through. We check
    ///     both bounds, so negatives are rejected too, and drop the bad stream.
    ///  3. Frame floods ("voice lag"): a client fires a burst of voice frames to
    ///     pile up the decode queue and lag you. Once the queue is already deep,
    ///     extra frames are dropped. Real speech never fills it.
    ///
    /// It only guards what comes IN to you.
    ///
    /// The voice-info and frame-flood checks are adapted from the defensive
    /// voice patches in ii's Stupid Menu (GPL-3.0, Goldentrophy Software).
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
            AddSetting(ModSetting.Info("status", "Protection", "Drops voice-stream floods and poisoned voice info aimed at you",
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
            bool any = false;
            try
            {
                _harmony = new Harmony("nonsense.antivoicecrash");

                // Photon.Voice.Unity.VoiceConnection.OnRemoteVoiceInfo(int channelId,
                //   int playerId, byte voiceId, VoiceInfo voiceInfo, ref RemoteVoiceOptions options)
                var streams = AccessTools.Method("Photon.Voice.Unity.VoiceConnection:OnRemoteVoiceInfo");
                if (streams != null)
                {
                    _harmony.Patch(streams, prefix: new HarmonyMethod(typeof(AntiVoiceCrashMod), nameof(InfoPrefix)));
                    any = true;
                }

                // Photon.Voice.VoiceClient.onVoiceInfo(int channelId, int playerId,
                //   byte voiceId, byte eventNumber, VoiceInfo info) — validate the values.
                var voiceInfo = AccessTools.Method("Photon.Voice.VoiceClient:onVoiceInfo");
                if (voiceInfo != null)
                {
                    _harmony.Patch(voiceInfo, prefix: new HarmonyMethod(typeof(AntiVoiceCrashMod), nameof(VoiceInfoPrefix)));
                    any = true;
                }

                // Photon.Voice.RemoteVoice.receiveFrame(ref FrameBuffer frame) —
                // drop frames once the decode queue is already too deep.
                var frame = AccessTools.Method("Photon.Voice.RemoteVoice:receiveFrame");
                if (frame != null)
                {
                    _harmony.Patch(frame, prefix: new HarmonyMethod(typeof(AntiVoiceCrashMod), nameof(FramePrefix)));
                    any = true;
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Anti Voice Crash patch failed: " + exception.Message);
            }
            return any;
        }

        // A voice stream's info must sit inside these ranges. Checking the LOW
        // bound too is the point: it rejects the negative-value crash.
        private static MethodInfo _getSampling, _getChannels, _getFrameUs, _getBitrate;
        private static bool _infoResolved;

        /// <summary>
        /// Runs before a remote voice stream's info is accepted. A sampling rate,
        /// channel count, frame length or bitrate outside the sane range (negative
        /// included) drops the stream instead of letting it crash the decoder.
        /// </summary>
        private static bool VoiceInfoPrefix(object info)
        {
            if (!_active || info == null) return true;
            try
            {
                if (!_infoResolved)
                {
                    Type type = info.GetType();
                    _getSampling = AccessTools.PropertyGetter(type, "SamplingRate");
                    _getChannels = AccessTools.PropertyGetter(type, "Channels");
                    _getFrameUs = AccessTools.PropertyGetter(type, "FrameDurationUs");
                    _getBitrate = AccessTools.PropertyGetter(type, "Bitrate");
                    _infoResolved = true;
                }

                if (OutOfRange(_getSampling, info, 8000, 48000)
                    || OutOfRange(_getChannels, info, 1, 2)
                    || OutOfRange(_getFrameUs, info, 2500, 60000)
                    || OutOfRange(_getBitrate, info, 1, 600000))
                {
                    _blocked++;
                    return false;
                }
            }
            catch
            {
                return true; // never let the guard itself break voice
            }
            return true;
        }

        private static bool OutOfRange(MethodInfo getter, object info, int min, int max)
        {
            if (getter == null) return false;
            int value = (int)getter.Invoke(info, null);
            return value < min || value > max;
        }

        // At ~20 ms a frame this is about 2.5 s of buffered audio: real speech
        // never gets this far ahead, but a flood blows straight past it.
        private const int MaxQueuedFrames = 128;
        private static FieldInfo _frameQueueField;
        private static bool _queueResolved;

        /// <summary>
        /// Runs before a remote voice frame is queued. If the decode queue is
        /// already saturated, the frame is dropped so a frame flood can't lag you.
        /// </summary>
        private static bool FramePrefix(object __instance)
        {
            if (!_active || __instance == null) return true;
            try
            {
                if (!_queueResolved)
                {
                    _frameQueueField = AccessTools.Field(__instance.GetType(), "frameQueue");
                    _queueResolved = true;
                }
                if (_frameQueueField == null) return true;
                object queue = _frameQueueField.GetValue(__instance);
                if (!(queue is System.Collections.ICollection collection)) return true;
                int count;
                lock (queue) count = collection.Count;
                if (count >= MaxQueuedFrames)
                {
                    _blocked++;
                    return false;
                }
            }
            catch
            {
                return true; // never let the guard itself break voice
            }
            return true;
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
