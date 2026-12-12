using System.Collections.Generic;

namespace CascadeMenu.Mods.Core
{
    /// <summary>
    /// Where every mod sits in the menu: page (tab), group (sub-tab) and an
    /// optional sub-group (sub-sub-tab). One table, so pages read organized
    /// instead of by source folder. Mods not listed keep their category and
    /// land in their page's "More" group.
    /// </summary>
    internal static class ModLayout
    {
        internal struct Place
        {
            public string Page;
            public string Group;
            public string Sub;
            public int Order;
        }

        private static readonly Dictionary<string, Place> Places = new Dictionary<string, Place>();

        private static void Put(string page, string group, string sub, params string[] mods)
        {
            for (int i = 0; i < mods.Length; i++)
            {
                Places[mods[i]] = new Place { Page = page, Group = group, Sub = sub, Order = Places.Count };
            }
        }

        static ModLayout()
        {
            // ---- Movement & Flight ------------------------------------------
            Put("Movement", "Jumping", null,
                "DoubleJumpMod", "MoonJumpMod", "SuperJumpMod", "HighJumpSpeedMod", "BouncyFeetMod",
                "AirDashMod", "RocketJumpMod", "SlingshotLaunchMod", "Acrobatics");
            Put("Movement", "Gravity", null,
                "CustomGravityMod", "GravityScaleMod", "WeightlessMod", "HeavyGravityMod", "AirFreezeMod");
            Put("Movement", "Speed", null,
                "ExampleSpeedBoostMod", "SpeedBoostMod", "SpeedCapMod", "NoSlideMod", "IceSkatesMod",
                "AutoWalkMod", "SlowMotionMod", "BulletTimeMod");
            Put("Movement", "Hands & Climbing", null,
                "WallWalkMod", "GrappleHookMod", "AirPlatformsMod", "HandJetpackMod", "LongArmsMod");
            Put("Movement", "Body", null, "TinyBodyMod", "GiantBodyMod", "Noclip", "CheckpointMod");
            Put("Movement", "Hoverboard", null, "HoverboardMod");
            Put("Movement", "Flight", "Fly", "JoystickFly", "WASDFly", "JumpJetMod", "RocketBootsMod");
            Put("Movement", "Flight", "Glide", "GlideMod", "FeatherFallMod");
            Put("Movement", "PC Controls", null, "WalkSimMod", "HandTouchMod");

            // ---- Visual -----------------------------------------------------
            Put("Visual", "ESP", "Players",
                "PlayerChamsEspMod", "PlayerTracerEspMod", "PlayerBoxEspMod", "PlayerMarkerEspMod",
                "PlayerSkeletonEspMod", "BodyEstimationMod", "OutlineEspMod");
            Put("Visual", "ESP", "Radar & Tags",
                "GhostRadarOverlay", "PulseRadarMod", "CosmeticTagsEspMod", "PersonalSpaceMod");
            Put("Visual", "Camera", null,
                "FovBoostMod", "FovNarrowMod", "ExtendedViewMod", "SpeedLinesMod", "JumpArcPreviewMod");
            Put("Visual", "Screen Filters", null,
                "VignetteMod", "LetterboxMod", "ScanlinesMod", "FilmGrainMod", "NightVisionMod",
                "AlignmentGridMod", "SafeZoneMod");
            Put("Visual", "Light & Fog", null,
                "FullbrightMod", "FullbrightNoFogMod", "FogOffMod", "FogDensityMod", "LongShadowsMod");
            Put("Visual", "Effects", null,
                "StarfieldMod", "TapRipplesMod", "CyberAuraRingsMod", "NeonHandTrailsMod",
                "VoiceAudioVisualizerMod", "LyricsPlusMod");
            Put("Visual", "Clean Up", null, "HideVimMod", "RemoveGumdropsMod");

            // ---- World (its own page; Snake lives here) -----------------------
            Put("World", "Snake", "Play",
                "SnakeOpenMod", "SnakeExitMod", "SnakeAutoPlayMod", "SnakeAutoRestartMod", "SnakeSpeedControlMod");
            Put("World", "Snake", "Cheats",
                "SnakeWallBreakerMod", "SnakeInstantWinMod", "SnakeInvincibilityMod", "SnakeScoreSetterMod", "SnakePelletControlMod");
            Put("World", "Snake", "Stats",
                "SnakeStatusOverlay", "SnakePathVisualizerMod", "SnakeStatsTrackerMod", "SnakeBestBeatNotifierMod");
            Put("World", "Media & Mirror", null, "MediaPlayerMod", "SpotifyMod", "MirrorHdMod");
            Put("World", "Weather", null, "WeatherControlMod");
            Put("World", "Cutscenes", null, "SkipCutscenesMod");
            Put("World", "Shared Blocks", null, "BlockGunMod", "SharedBlocksReturnMod");

            // ---- Fun ----------------------------------------------------------
            Put("Fun", "Trails", null, "MotionTrailMod", "HandTrailMod", "RainbowTrailMod", "BreadcrumbsMod");
            Put("Fun", "Particles", null,
                "SnowfallMod", "RainfallMod", "ConfettiMod", "FireworksMod", "FirefliesMod", "PartyLightsMod", "BubbleBlowerMod");
            Put("Fun", "Around You", null,
                "ChinaHatMod", "OrbitingOrbsMod", "HaloOrbitMod", "GroundRingMod", "BeaconLightMod", "LaserSightMod", "BuddyPetMod");
            Put("Fun", "Games", null, "SpeedrunGhostMod", "SnowballColorMod", "BouncyGorillaMod");

            // ---- Player -------------------------------------------------------
            Put("Player", "You", null, "CosmeticSpoofMod", "GhostMod", "InvisibleMod", "NameChangerMod", "StatSpooferMod", "CustomPropertyMod");
            Put("Player", "Teleport", null,
                "TeleportGunEnhanced", "TeleportToPositionMod", "SavedSpotsMod", "TeleportToNearestMod", "TeleportToRandomMod", "TeleportCycleMod", "FollowPlayerMod");
            Put("Player", "Tag", null, "TagGunMod");
            Put("Player", "Tag", null, "TagAllMod");
            Put("Player", "Room", null, "JoinRoomByCodeMod", "RoomSizeMod");
            Put("Player", "Voice", null, "MuteHandTapsMod", "TextToSpeechMod", "TextToSpeechStopMod");

            // ---- Overlays -----------------------------------------------------
            Put("Overlays", "Motion", null,
                "Speedometer", "VelocityOverlay", "AltitudeOverlay", "AttitudeOverlay", "HandSpeedOverlay",
                "DistanceWalkedOverlay", "JumpCounterOverlay", "AirTimeOverlay", "GForceOverlay", "GroundedOverlay",
                "WaterStateOverlay", "CoordinatesOverlay", "Compass");
            Put("Overlays", "Players", null,
                "NameTags", "PlayerHud", "NearbyPlayersOverlay", "ProximityRadarMod", "VoiceIndicator",
                "TargetOverlay", "RigStateOverlay", "PlatformsOverlay");
            Put("Overlays", "Room & Time", null,
                "NowPlayingOverlay",
                "RoomInfoOverlay", "SessionClockOverlay", "SessionStats", "Clock", "BananaMailOverlay",
                "BananaMailReadAllMod", "CustomPropsOverlay");
            Put("Overlays", "Performance", null, "TooMuchInfoOverlay", "FpsGraph", "FrameTimeOverlay", "MemoryOverlay", "TimeScaleOverlay", "BuildStampOverlay");
            Put("Overlays", "Input", null, "InputMonitorOverlay", "InputVisualizerMod", "KeybindOverlay", "ActiveModsOverlay");
            Put("Overlays", "Screen", null, "Crosshair", "ScreenTint", "FrostedGlassHudMod", "ExampleCustomHudMod");

            // ---- Tools --------------------------------------------------------
            Put("Tools", "Build", null, "Construction", "GunLibMod");
            Put("Tools", "Inspect", null,
                "RulerMod", "LookDistanceMod", "ObjectInfoMod", "ObjectTogglerMod", "RestoreDisabledObjectsMod", "BeaconMod");
            Put("Tools", "Copy", null, "RoomCodeCopyMod", "PlayerListCopyMod", "LocalIdCopyMod", "PositionCopyMod", "RoomPropsCopyMod");
            Put("Tools", "PC & Capture", null,
                "Screenshot", "CursorFreeMod", "FullscreenToggleMod", "HandFlashlightMod", "HighQualityMicMod");

            // ---- Game ---------------------------------------------------------
            Put("Game", "Size", null,
                "NativeSizeLockMod", "SizeChangerMaxMod", "SizeChangerMinMod", "ForcePlayerSizeMod", "SizeChangerInfoOverlay",
                "SizeChangerTeleportMod", "SizeChangerListMod");
            Put("Game", "Safety", null, "LocalRigGuardMod", "SafeQuitBoxMod", "CatchAssistMod");
            Put("Game", "Gadgets", null, "ItemSpawnerMod", "InstantPlatformGadgetMod", "NetworkTriggersMod");
            Put("Game", "Built-in", null, "FreezeMovementMod", "SwimAnywhereMod", "TagReachMod", "SitOutMod");
            Put("Game", "Master", null, "MasterTagTargetGunMod", "MasterHitTargetsMod", "MasterRoomAccessMod", "MasterTagAllMod", "MasterUntagAllMod", "MasterRestartRoundMod", "MasterSwitchModeMod", "MasterTagCooldownMod");

            // ---- Performance --------------------------------------------------
            Put("Tools", "Performance", "Graphics",
                "PotatoGraphicsMod", "ShadowOffMod", "ShadowDistanceLowMod", "LodBiasLowMod", "TextureQualityLowMod",
                "AntiAliasingOffMod", "PixelLightLowMod");
            Put("Tools", "Performance", "Players", "NoMoreCosmetics", "PlayerCullingMod");
            Put("Tools", "Performance", "Frame Rate", "FpsCap60Mod", "FpsCap72Mod", "FpsCap90Mod", "UnlimitedFps");

            // ---- Desktop ------------------------------------------------------
            Put("Tools", "Desktop", "Cursor", "LockCursorMod", "ShowCursorMod");
            Put("Tools", "Desktop", "Menu", "BigMenuMod", "CompactMenuMod", "MenuNearMod");
            Put("Tools", "Desktop", "Windows", "PCButtonClicker", "WindowsOverlayMod");
        }

        internal static bool TryGet(Mod mod, out Place place)
        {
            place = default(Place);
            return mod != null && Places.TryGetValue(mod.GetType().Name, out place);
        }
    }
}
