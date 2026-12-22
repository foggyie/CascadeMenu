using System;
using System.Reflection;
using HarmonyLib;
using Photon.Pun;

namespace NonsenseMenu.Patches
{
    /// <summary>
    /// Defensive guard against voice crashers.
    ///
    /// Every player's voice stream starts with a small description (sample
    /// rate, channel count, frame length). Your game turns that into an audio
    /// clip with Unity's AudioClip.Create. A tampered client can send
    /// impossible numbers, and Unity then crashes natively inside
    /// AudioClip.Create (no C# error, the whole game closes), which is what
    /// the "Unity crash from somebody" was.
    ///
    /// Real Photon voice is Opus at 8–48 kHz, mono or stereo, with frames of a
    /// few milliseconds. Streams outside that are ignored (you just do not hear
    /// that player) and you get one notification naming who sent it.
    /// Follows Settings → Safety → Crash Protection.
    /// </summary>
    internal static class VoiceCrashGuard
    {
        private const int MinRate = 8000;
        private const int MaxRate = 96000;
        private const int MaxChannels = 2;
        private const int MaxFrameSamples = 96000;      // one second at 96 kHz, far above real frames
        private const int MaxBufferSamples = 96000 * 8; // the playback buffer: a few seconds at most

        private static int _blocked;
        private static float _lastNotice = -100f;

        internal static int Blocked { get { return _blocked; } }

        internal static bool Enabled
        {
            get
            {
                Menu.NonsenseMenuBehaviour menu = Menu.NonsenseMenuBehaviour.Instance;
                return menu == null || menu.Config == null || menu.Config.CrashProtection.Value;
            }
        }

        internal static bool ValidRateChannels(int rate, int channels)
        {
            return rate >= MinRate && rate <= MaxRate && channels >= 1 && channels <= MaxChannels;
        }

        internal static bool ValidStream(int rate, int channels, int frameSamples)
        {
            return ValidRateChannels(rate, channels) && frameSamples > 0 && frameSamples <= MaxFrameSamples;
        }

        internal static bool ValidBuffer(int rate, int channels, int bufferSamples)
        {
            return ValidRateChannels(rate, channels) && bufferSamples > 0 && bufferSamples <= MaxBufferSamples;
        }

        internal static void Report(string what, int playerId)
        {
            _blocked++;
            string who = NameOf(playerId);
            UnityEngine.Debug.LogWarning("[Nonsense] Blocked a voice crash attempt (" + what + ") from " + who + ".");
            if (UnityEngine.Time.unscaledTime - _lastNotice < 10f) return;
            _lastNotice = UnityEngine.Time.unscaledTime;
            try
            {
                UI.StandaloneNotificationOverlay.Notify("Crash blocked",
                    who + " sent a broken voice stream that would crash your game. Their voice is ignored.");
            }
            catch { }
        }

        private static string NameOf(int playerId)
        {
            try
            {
                if (playerId > 0 && PhotonNetwork.CurrentRoom != null)
                {
                    Photon.Realtime.Player player = PhotonNetwork.CurrentRoom.GetPlayer(playerId);
                    if (player != null && !string.IsNullOrEmpty(player.NickName)) return player.NickName;
                }
            }
            catch { }
            return playerId > 0 ? "player #" + playerId : "a player";
        }
    }

    /// <summary>First check: a new remote voice stream (before any audio is set up).</summary>
    [HarmonyPatch]
    internal static class VoiceStreamGuard
    {
        private static FieldInfo _info;
        private static FieldInfo _playerId;
        private static PropertyInfo _rate, _channels, _frameSamples;

        private static bool Prepare()
        {
            Type link = AccessTools.TypeByName("Photon.Voice.Unity.RemoteVoiceLink");
            Type info = AccessTools.TypeByName("Photon.Voice.VoiceInfo");
            Type speaker = AccessTools.TypeByName("Photon.Voice.Unity.Speaker");
            if (link == null || info == null || speaker == null) return false;
            _info = AccessTools.Field(link, "Info");
            _playerId = AccessTools.Field(link, "PlayerId");
            _rate = AccessTools.Property(info, "SamplingRate");
            _channels = AccessTools.Property(info, "Channels");
            _frameSamples = AccessTools.Property(info, "FrameDurationSamples");
            return _info != null && _rate != null && _channels != null && AccessTools.Method(speaker, "OnRemoteVoiceInfo") != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(AccessTools.TypeByName("Photon.Voice.Unity.Speaker"), "OnRemoteVoiceInfo");
        }

        [HarmonyPrefix]
        private static bool Prefix(object stream)
        {
            if (!VoiceCrashGuard.Enabled || stream == null) return true;
            try
            {
                object info = _info.GetValue(stream);
                if (info == null) return true;
                int rate = (int)_rate.GetValue(info);
                int channels = (int)_channels.GetValue(info);
                int frame = _frameSamples != null ? (int)_frameSamples.GetValue(info) : 1;
                if (VoiceCrashGuard.ValidStream(rate, channels, frame)) return true;
                int player = _playerId != null ? (int)_playerId.GetValue(stream) : 0;
                VoiceCrashGuard.Report(rate + " Hz, " + channels + " channels, " + frame + " samples per frame", player);
                return false; // ignore this voice: nothing is created from the bad numbers
            }
            catch
            {
                return true; // never break voice because of the guard itself
            }
        }
    }

    /// <summary>Last check, right before Unity's AudioClip.Create.</summary>
    [HarmonyPatch]
    internal static class VoiceClipGuard
    {
        private static bool Prepare()
        {
            Type type = AccessTools.TypeByName("Photon.Voice.Unity.UnityAudioOut");
            return type != null && AccessTools.Method(type, "OutCreate") != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(AccessTools.TypeByName("Photon.Voice.Unity.UnityAudioOut"), "OutCreate");
        }

        [HarmonyPrefix]
        private static bool Prefix(int frequency, int channels, int bufferSamples)
        {
            if (!VoiceCrashGuard.Enabled) return true;
            if (VoiceCrashGuard.ValidBuffer(frequency, channels, bufferSamples)) return true;
            VoiceCrashGuard.Report(frequency + " Hz, " + channels + " channels, buffer " + bufferSamples, 0);
            return false; // skip the clip: a missing clip is harmless, a bad one crashes Unity
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            return __exception is ArgumentException ? null : __exception;
        }
    }
}
