using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;

namespace NonsenseMenu.Mods.Fun
{
    /// <summary>
    /// Media Player: plays a sound or video from your PC, or a YouTube link,
    /// through the speakers in the map and on the city TV screen.
    ///
    /// Everything here is local: only you hear and see it. Other players keep
    /// hearing the normal game music and seeing the normal TV.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class MediaPlayerMod : Mod
    {
        internal static MediaPlayerMod Instance;

        private static readonly string[] Targets = { "Speakers", "TV screen", "TV + speakers", "Just me (no position)" };
        private static readonly string[] Ranges = { "Nearby (60 m)", "Whole map", "Nearest one" };
        private static readonly string[] Screens = { "Nearest screen", "All screens" };

        internal int Target = 2;
        internal int Range;
        internal int ScreenChoice;
        internal float Volume = 0.8f;
        internal bool Loop;
        internal bool MuteGame = true;
        internal bool FlipY;
        internal bool FlipX;
        private string _url = string.Empty;

        public MediaPlayerMod()
        {
            Name = "Media Player";
            isToggle = true;
            Instance = this;

            AddSetting(ModSetting.Info("external", "Uses outside program",
                "Note: YouTube links run yt-dlp (and ffmpeg if you add it) to download the video. The file picker opens through PowerShell, and Open folder uses File Explorer. Playing a file from your PC needs none of them",
                () => "yt-dlp, PowerShell, File Explorer"));
            AddSetting(ModSetting.Info("status", "Now playing", "What the player is doing",
                () => MediaEngine.Status, () => MediaEngine.Busy));
            AddSetting(ModSetting.Dropdown("target", "Play on",
                "Speakers in the map, the city TV, or both. Only you hear and see it.",
                Targets, () => Target, v => Target = v));
            AddSetting(ModSetting.Button("pick", "Play a file from your PC",
                "MP3, WAV or OGG sound, or an MP4 / WEBM / MOV video", "Browse...",
                () => MediaFiles.Pick(path => { if (path != null) MediaEngine.Play(path); })));
            AddSetting(ModSetting.Text("url", "YouTube link",
                "Paste a YouTube link (needs yt-dlp, see below)", () => _url, v => _url = (v ?? string.Empty).Trim()));
            AddSetting(ModSetting.Button("yt", "Play YouTube link",
                "Downloads the video once (kept in the Media folder), then plays it", "Play",
                () => MediaFiles.YouTube(_url, Target == 0, path => { if (path != null) MediaEngine.Play(path); })));
            AddSetting(ModSetting.Button("pause", "Pause / resume", "Pause or continue what is playing", "Pause",
                MediaEngine.TogglePause));
            AddSetting(ModSetting.Button("stop", "Stop", "Stop and give the speakers and TV back to the game", "Stop",
                () => MediaEngine.Stop("Stopped")));
            AddSetting(ModSetting.Slider("volume", "Volume", "How loud it plays", 0f, 1f,
                () => Volume, v => Volume = v, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Toggle("loop", "Loop", "Start again when it ends", () => Loop, v => Loop = v));
            AddSetting(ModSetting.Toggle("mute", "Mute game music", "Silence the speakers' and TV's own sound while yours plays",
                () => MuteGame, v => MuteGame = v));
            AddSetting(ModSetting.Dropdown("range", "Which speakers", "Speakers near you, every speaker in the map, or just the closest",
                Ranges, () => Range, v => Range = v));
            AddSetting(ModSetting.Dropdown("screens", "Which TV", "The closest screen or every screen in the map",
                Screens, () => ScreenChoice, v => ScreenChoice = v));
            AddSetting(ModSetting.Toggle("flipy", "Flip TV upside down", "Turn on if the video shows upside down",
                () => FlipY, v => FlipY = v));
            AddSetting(ModSetting.Toggle("flipx", "Flip TV sideways", "Turn on if the video shows mirrored",
                () => FlipX, v => FlipX = v));
            AddSetting(ModSetting.Info("ytdlp", "yt-dlp", "The free tool that downloads YouTube videos",
                MediaFiles.ToolStatus, () => MediaFiles.YtDlpPath == null));
            AddSetting(ModSetting.Button("getytdlp", "Get yt-dlp",
                "Downloads yt-dlp.exe from its official GitHub page into the Media folder", "Download",
                MediaFiles.DownloadYtDlp));
            AddSetting(ModSetting.Button("folder", "Media folder",
                "Open BepInEx/config/NonsenseMenu/Media (put ffmpeg.exe here for HD YouTube)", "Open",
                MediaFiles.OpenFolder));
        }

        public override void OnDisable()
        {
            MediaEngine.Stop("Stopped");
        }
    }
}
