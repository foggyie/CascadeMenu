using System;
using System.Collections.Generic;
using System.IO;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Fun.Sounds
{
    /// <summary>
    /// Custom Hand Taps: hand taps play a sound you choose instead of the
    /// surface's: one of Gorilla Tag's own sounds, or your own files from a
    /// sound-pack folder (a random one each tap). For your taps, everyone's,
    /// or other players'. Only you hear the change: everyone else still hears
    /// the normal taps. Works with Mute Hand Taps (muted taps stay muted).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class CustomHandTapsMod : Mod
    {
        private const string HowTo =
            "Custom Hand Taps\r\n\r\n" +
            "Make a folder in here for each sound pack and put .wav, .ogg or .mp3 files in it,\r\n" +
            "then pick the folder in the menu (restart the game to see new folders).\r\n" +
            "Each tap plays one of the pack's files at random. Files named left... or right...\r\n" +
            "are only used for that hand. Short sounds (under half a second) work best.\r\n";

        private static readonly string[] SourceNames = { "Gorilla Tag sound", "Sound folder" };
        private static readonly string[] WhoseNames = { "Mine", "Everyone", "Other players" };

        internal static bool Active;
        internal static int Source;          // 0 game sound, 1 folder
        internal static int GameSound = 67;
        internal static int Whose;
        internal static float Volume = 1f;

        private readonly string _folder;
        private readonly string[] _packNames;
        private readonly string[] _packFolders;
        private int _pack;

        private static readonly List<string> Left = new List<string>();
        private static readonly List<string> Right = new List<string>();
        private static readonly List<string> Both = new List<string>();
        private static int _last = -1;
        private static readonly System.Random Random = new System.Random();
        private static Harmony _harmony;

        public CustomHandTapsMod()
        {
            Name = "Custom Hand Taps";
            isToggle = true;

            _folder = SoundFiles.Folder("HandTaps", HowTo);
            string[] packs = SoundFiles.Packs(_folder);
            _packNames = new string[packs.Length + 1];
            _packFolders = new string[packs.Length + 1];
            _packNames[0] = "HandTaps folder itself";
            _packFolders[0] = _folder;
            for (int i = 0; i < packs.Length; i++)
            {
                _packNames[i + 1] = packs[i];
                _packFolders[i + 1] = Path.Combine(_folder, packs[i]);
            }

            AddSetting(ModSetting.Dropdown("source", "Sound", "One of Gorilla Tag's own sounds, or your files from a folder",
                SourceNames, () => Source, v => { Source = v; LoadPack(); }));
            AddSetting(ModSetting.Info("gameSound", "Gorilla Tag sound", "The game sound every tap plays (Sound = Gorilla Tag sound)",
                () => GameSounds.Describe(GameSound)));
            AddSetting(ModSetting.Button("gamePrev", "Previous game sound", "Pick the game sound before this one, and hear it", "◀",
                () => { GameSound = GameSounds.Step(GameSound, -1); Source = 0; Preview(); }));
            AddSetting(ModSetting.Button("gameNext", "Next game sound", "Pick the game sound after this one, and hear it", "▶",
                () => { GameSound = GameSounds.Step(GameSound, 1); Source = 0; Preview(); }));
            AddSetting(ModSetting.Dropdown("pack", "Sound folder",
                "A folder in BepInEx/config/NonsenseMenu/HandTaps (Sound = Sound folder). Each tap plays one of its files at random",
                _packNames, () => _pack, v => { _pack = Mathf.Clamp(v, 0, _packNames.Length - 1); LoadPack(); }));
            AddSetting(ModSetting.Info("packInfo", "In that folder", "How many sound files it found",
                () => (Left.Count + Right.Count + Both.Count) + " sound file(s)" + (Left.Count + Right.Count > 0 ? " (" + Left.Count + " left, " + Right.Count + " right)" : string.Empty)));
            AddSetting(ModSetting.Dropdown("whose", "Whose taps", "Which hand taps get the new sound",
                WhoseNames, () => Whose, v => Whose = v));
            AddSetting(ModSetting.Slider("volume", "Volume", "Louder or quieter than the normal tap",
                0.1f, 2f, () => Volume, v => Volume = v, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Button("preview", "Preview", "Hear the tap sound", "Play", Preview));
            AddSetting(ModSetting.Button("reload", "Reload files", "Look for files again after you change the folder", "Reload",
                () => { SoundFiles.Reload(); LoadPack(); }));
            AddSetting(ModSetting.Button("openFolder", "Sounds folder", "Open BepInEx/config/NonsenseMenu/HandTaps in File Explorer", "Open",
                () => CustomMenuSoundsMod.OpenFolder(_folder)));
            AddSetting(ModSetting.Info("external", "Uses outside program",
                "Note: only the Open folder button starts a program (File Explorer). The sounds themselves play inside the game",
                () => "File Explorer (Open folder only)"));
            AddSetting(ModSetting.Info("note", "Note", "Only you hear the new sounds", () => "Other players still hear normal taps"));
        }

        public override void OnEnable()
        {
            Patch();
            LoadPack();
            Active = true;
        }

        public override void OnDisable()
        {
            Active = false;
        }

        public override void Update()
        {
            SoundFiles.Poll();
        }

        private void LoadPack()
        {
            Left.Clear();
            Right.Clear();
            Both.Clear();
            _last = -1;
            if (_pack < 0 || _pack >= _packFolders.Length) return;
            foreach (string file in SoundFiles.Files(_packFolders[_pack]))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.StartsWith("left", StringComparison.OrdinalIgnoreCase)) Left.Add(file);
                else if (name.StartsWith("right", StringComparison.OrdinalIgnoreCase)) Right.Add(file);
                else Both.Add(file);
                SoundFiles.Get(file);   // start loading now so taps don't wait
            }
        }

        private void Preview()
        {
            AudioClip clip = Source == 0 ? GameSounds.Clip(GameSound) : PickFile(false);
            VRRig rig = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
            AudioSource source = rig != null ? rig.rightHandPlayer : null;
            if (clip != null && source != null) source.PlayOneShot(clip, Mathf.Clamp(0.4f * Volume, 0f, 1f));
            else if (clip == null) ModKit.Notify("Custom Hand Taps", Source == 0 ? "Game sounds aren't loaded yet" : "No sound loaded from that folder yet");
        }

        /// <summary>A random file for this hand (not the same one twice in a row when there's a choice).</summary>
        private static AudioClip PickFile(bool isLeftHand)
        {
            List<string> pool = isLeftHand ? (Left.Count > 0 ? Left : Both) : (Right.Count > 0 ? Right : Both);
            if (pool.Count == 0) pool = Left.Count > 0 ? Left : Right;
            if (pool.Count == 0) return null;
            int pick = Random.Next(pool.Count);
            if (pool.Count > 1 && pick == _last) pick = (pick + 1) % pool.Count;
            _last = pick;
            return SoundFiles.Get(pool[pick]);
        }

        // ------------------------------------------------------------------
        // Every tap sound goes through VRRig.PlayHandTapLocal.

        private static void Patch()
        {
            if (_harmony != null) return;
            try
            {
                _harmony = new Harmony("nonsense.custom.handtaps");
                var target = AccessTools.Method(typeof(VRRig), "PlayHandTapLocal");
                // After Mute Hand Taps, so a muted tap stays muted.
                if (target != null)
                    _harmony.Patch(target, prefix: new HarmonyMethod(typeof(CustomHandTapsMod), nameof(Prefix)) { priority = Priority.Low });
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Custom hand taps patch failed: " + e.Message);
            }
        }

        // PlayHandTapLocal(int audioClipIndex, bool isLeftHand, float tapVolume)
        private static bool Prefix(VRRig __instance, ref int audioClipIndex, bool isLeftHand, ref float tapVolume, bool __runOriginal)
        {
            if (!__runOriginal) return false;             // muted by another patch
            if (!Active || __instance == null) return true;
            bool mine = __instance.isOfflineVRRig || __instance == VRRig.LocalRig;
            if (Whose == 0 && !mine) return true;
            if (Whose == 2 && mine) return true;

            if (Source == 0)
            {
                // The game plays its own sound, just a different one.
                if (GameSounds.Clip(GameSound) == null) return true;
                audioClipIndex = GameSound;
                tapVolume *= Volume;
                return true;
            }

            AudioClip clip = PickFile(isLeftHand);
            AudioSource source = isLeftHand ? __instance.leftHandPlayer : __instance.rightHandPlayer;
            if (clip == null || source == null) return true;   // not loaded yet: the normal tap
            source.PlayOneShot(clip, Mathf.Clamp(tapVolume * Volume, 0f, 2f));
            return false;
        }
    }
}
