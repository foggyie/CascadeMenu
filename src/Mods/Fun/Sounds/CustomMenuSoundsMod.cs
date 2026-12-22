using System.Collections.Generic;
using System.IO;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Fun.Sounds
{
    /// <summary>
    /// Custom Menu Sounds: sounds for opening and closing the menu, clicks,
    /// changing tabs and switching mods on or off. Built-in blips, one of
    /// Gorilla Tag's own sounds, or your own files in sound-pack folders.
    /// Only you hear them.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class CustomMenuSoundsMod : Mod
    {
        private const string HowTo =
            "Custom Menu Sounds\r\n\r\n" +
            "Make a folder in here for each sound pack, then pick it in the menu (restart the game to see new folders).\r\n" +
            "Put .wav, .ogg or .mp3 files in it named:\r\n" +
            "  open, close, click, tab, on, off\r\n" +
            "Any that are missing use 'click'; if that is missing too, the built-in sound.\r\n";

        private enum Sound { Open, Close, Click, Tab, On, Off }
        private static readonly string[] SoundNames = { "open", "close", "click", "tab", "on", "off" };
        // Each event a little higher or lower, so one sound still tells them apart.
        private static readonly float[] Pitch = { 1.12f, 0.88f, 1f, 1.05f, 1.15f, 0.85f };

        private readonly string _folder;
        private readonly string[] _packNames;
        private readonly string[] _packFolders;

        private int _pack;          // 0 built-in, 1 Gorilla Tag, 2+ folders
        private int _gameSound = 67;
        private float _volume = 0.6f;
        private bool _openClose = true, _clicks = true, _tabs = true, _switches = true, _keybinds;

        private GameObject _host;
        private AudioSource _source;
        private AudioClip[] _builtIn;
        private bool _wasOpen;
        private float _quietUntil;

        // Events of one moment, resolved together: a click that switched a mod plays "on", not "click" too.
        private float _pendingSince = -1f;
        private bool _pendingClick, _pendingTab, _pendingOn, _pendingOff;

        public CustomMenuSoundsMod()
        {
            Name = "Custom Menu Sounds";
            isToggle = true;

            _folder = SoundFiles.Folder("MenuSounds", HowTo);
            string[] packs = SoundFiles.Packs(_folder);
            _packNames = new string[packs.Length + 2];
            _packFolders = new string[packs.Length + 2];
            _packNames[0] = "Built-in blips";
            _packNames[1] = "Gorilla Tag sound";
            for (int i = 0; i < packs.Length; i++)
            {
                _packNames[i + 2] = "Folder: " + packs[i];
                _packFolders[i + 2] = Path.Combine(_folder, packs[i]);
            }

            AddSetting(ModSetting.Dropdown("pack", "Sounds",
                "Built-in blips, one of Gorilla Tag's own sounds, or a folder of your files (BepInEx/config/NonsenseMenu/MenuSounds)",
                _packNames, () => _pack, v => { _pack = Mathf.Clamp(v, 0, _packNames.Length - 1); Preload(); }));
            AddSetting(ModSetting.Info("gameSound", "Gorilla Tag sound", "Used when Sounds is \"Gorilla Tag sound\" (#67 is the game's button click)",
                () => GameSounds.Describe(_gameSound)));
            AddSetting(ModSetting.Button("gamePrev", "Previous game sound", "Pick the game sound before this one", "◀",
                () => { _gameSound = GameSounds.Step(_gameSound, -1); _pack = 1; Play(Sound.Click, true); }));
            AddSetting(ModSetting.Button("gameNext", "Next game sound", "Pick the game sound after this one", "▶",
                () => { _gameSound = GameSounds.Step(_gameSound, 1); _pack = 1; Play(Sound.Click, true); }));
            AddSetting(ModSetting.Slider("volume", "Volume", "How loud the menu sounds are",
                0f, 1f, () => _volume, v => _volume = v, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Toggle("openClose", "Open / close", "A sound when the menu opens and closes",
                () => _openClose, v => _openClose = v));
            AddSetting(ModSetting.Toggle("clicks", "Clicks", "A sound for every click on the menu",
                () => _clicks, v => _clicks = v));
            AddSetting(ModSetting.Toggle("tabs", "Tabs", "A sound when you change tab or page",
                () => _tabs, v => _tabs = v));
            AddSetting(ModSetting.Toggle("switches", "Mod on / off", "A rising sound when a mod turns on, a falling one when it turns off",
                () => _switches, v => _switches = v));
            AddSetting(ModSetting.Toggle("keybinds", "Also for keybinds", "Play on / off sounds for mods switched by a keybind while the menu is closed",
                () => _keybinds, v => _keybinds = v));
            AddSetting(ModSetting.Button("test", "Test", "Play every sound once", "Play", TestAll));
            AddSetting(ModSetting.Button("reload", "Reload files", "Load the sound files again after you change them", "Reload",
                () => { SoundFiles.Reload(); Preload(); }));
            AddSetting(ModSetting.Button("openFolder", "Sounds folder", "Open BepInEx/config/NonsenseMenu/MenuSounds in File Explorer", "Open",
                () => OpenFolder(_folder)));
            AddSetting(ModSetting.Info("external", "Uses outside program",
                "Note: only the Open folder button starts a program (File Explorer). The sounds themselves play inside the game",
                () => "File Explorer (Open folder only)"));
        }

        public override void OnEnable()
        {
            EnsureSource();
            Preload();
            _wasOpen = MenuEvents.AnyOpen;
            _quietUntil = Time.unscaledTime + 1f;   // not for mods turning back on as the game starts
            MenuEvents.Clicked += OnClick;
            MenuEvents.PageChanged += OnPage;
            Switched += OnSwitched;
        }

        public override void OnDisable()
        {
            MenuEvents.Clicked -= OnClick;
            MenuEvents.PageChanged -= OnPage;
            Switched -= OnSwitched;
            _pendingSince = -1f;
            if (_host != null) Object.Destroy(_host);
            _host = null;
            _source = null;
        }

        public override void Update()
        {
            SoundFiles.Poll();
            bool open = MenuEvents.AnyOpen;
            if (open != _wasOpen)
            {
                _wasOpen = open;
                if (_openClose && Time.unscaledTime > _quietUntil) Play(open ? Sound.Open : Sound.Close, false);
                ClearPending();   // the click that opened it doesn't also click
            }

            // 40 ms after the first event: play the one that matters most.
            if (_pendingSince >= 0f && Time.unscaledTime - _pendingSince > 0.04f)
            {
                if (_pendingOn || _pendingOff) Play(_pendingOn ? Sound.On : Sound.Off, false);
                else if (_pendingTab) Play(Sound.Tab, false);
                else if (_pendingClick) Play(Sound.Click, false);
                ClearPending();
            }
        }

        private void OnClick()
        {
            if (!_clicks) return;
            Mark();
            _pendingClick = true;
        }

        private void OnPage()
        {
            if (!_tabs) return;
            Mark();
            _pendingTab = true;
        }

        private void OnSwitched(Mod mod, bool on)
        {
            if (!_switches || mod == this || Time.unscaledTime < _quietUntil) return;
            if (!MenuEvents.AnyOpen && !_keybinds) return;
            Mark();
            if (on) _pendingOn = true;
            else _pendingOff = true;
        }

        private void Mark()
        {
            if (_pendingSince < 0f) _pendingSince = Time.unscaledTime;
        }

        private void ClearPending()
        {
            _pendingSince = -1f;
            _pendingClick = _pendingTab = _pendingOn = _pendingOff = false;
        }

        private void TestAll()
        {
            EnsureSource();
            for (int i = 0; i < SoundNames.Length; i++) Play((Sound)i, true);
        }

        // ------------------------------------------------------------------

        private void EnsureSource()
        {
            if (_source != null) return;
            _host = new GameObject("NonsenseMenuSounds");
            Object.DontDestroyOnLoad(_host);
            _source = _host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;          // in your ears, not in the world
            _source.ignoreListenerPause = true;
            _source.priority = 32;
        }

        private void Play(Sound sound, bool force)
        {
            if (!force && !Enabled) return;
            EnsureSource();
            AudioClip clip = ClipFor(sound);
            if (clip == null || _source == null) return;
            _source.pitch = _pack == 1 || ClipIsShared(sound) ? Pitch[(int)sound] : 1f;
            _source.PlayOneShot(clip, _volume);
        }

        /// <summary>Is this event using a sound shared with others (so the pitch tells them apart)?</summary>
        private bool ClipIsShared(Sound sound)
        {
            if (_pack < 2) return _pack == 1;
            List<string> files = SoundFiles.Files(_packFolders[_pack]);
            return SoundFiles.Named(files, SoundNames[(int)sound]) == null;
        }

        private AudioClip ClipFor(Sound sound)
        {
            if (_pack == 1)
            {
                AudioClip game = GameSounds.Clip(_gameSound);
                if (game != null) return game;
            }
            else if (_pack >= 2 && _pack < _packFolders.Length)
            {
                List<string> files = SoundFiles.Files(_packFolders[_pack]);
                string file = SoundFiles.Named(files, SoundNames[(int)sound]) ?? SoundFiles.Named(files, "click");
                AudioClip custom = SoundFiles.Get(file);
                if (custom != null) return custom;
            }
            return BuiltIn(sound);
        }

        private AudioClip BuiltIn(Sound sound)
        {
            if (_builtIn == null)
            {
                _builtIn = new[]
                {
                    SoundFiles.Blip("nonsense_open", 520f, 900f, 0.13f, 0.35f),
                    SoundFiles.Blip("nonsense_close", 900f, 460f, 0.13f, 0.35f),
                    SoundFiles.Blip("nonsense_click", 1250f, 1050f, 0.035f, 0.3f),
                    SoundFiles.Blip("nonsense_tab", 720f, 780f, 0.06f, 0.3f),
                    SoundFiles.Blip("nonsense_on", 660f, 1000f, 0.09f, 0.32f),
                    SoundFiles.Blip("nonsense_off", 1000f, 560f, 0.09f, 0.32f),
                };
            }
            return _builtIn[(int)sound];
        }

        /// <summary>Starts loading the chosen pack's files so the first click isn't silent.</summary>
        private void Preload()
        {
            if (_pack < 2 || _pack >= _packFolders.Length) return;
            foreach (string file in SoundFiles.Files(_packFolders[_pack])) SoundFiles.Get(file);
        }

        internal static void OpenFolder(string folder)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + folder + "\"",
                    UseShellExecute = true,
                });
            }
            catch (System.Exception exception)
            {
                ModKit.Notify("Sounds", "Couldn't open the folder: " + exception.Message);
            }
        }
    }
}
