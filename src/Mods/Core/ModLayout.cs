using System.Collections.Generic;

namespace NonsenseMenu.Mods.Core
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
            Put("Movement", "PC Controls", null, "ControllerPlayMod", "VRSimMod", "WalkSimMod", "HandTouchMod", "VRInputRemapMod");

            // ---- Visual -----------------------------------------------------
            Put("Visual", "ESP", "Players",
                "PlayerChamsEspMod", "PlayerTracerEspMod", "PlayerBoxEspMod", "PlayerMarkerEspMod",
                "PlayerSkeletonEspMod", "BodyEstimationMod", "OutlineEspMod", "CsgoEspMod");
            Put("Visual", "ESP", "Radar & Tags",
                "GhostRadarOverlay", "PulseRadarMod", "CosmeticTagsEspMod", "PersonalSpaceMod");
            Put("Visual", "Camera", null,
                "FovBoostMod", "FovNarrowMod", "ExtendedViewMod", "SpeedLinesMod", "JumpArcPreviewMod");
            Put("Visual", "Screen Filters", null,
                "VignetteMod", "LetterboxMod", "ScanlinesMod", "FilmGrainMod", "NightVisionMod",
                "AlignmentGridMod", "SafeZoneMod");
            Put("Visual", "Effects", null,
                "StarfieldMod", "TapRipplesMod", "CyberAuraRingsMod", "NeonHandTrailsMod",
                "VoiceAudioVisualizerMod", "LyricsPlusMod");
            Put("Visual", "Map Look", null, "HideVimMod", "RemoveGumdropsMod", "CustomBoardMod", "TextureRandomizerMod");
            Put("Visual", "Interface", null, "GlassUiMod");

            // ---- World (its own main tab) ---------------------------------
            // Each group here is one of the World page's own tabs, so the
            // mods sit next to the controls they belong with.
            Put("World", "Theme Presets", "World FX switch", "WorldFxMod");
            Put("World", "Lighting", "Light & fog switches",
                "FullbrightMod", "FullbrightNoFogMod", "FogOffMod", "FogDensityMod", "LongShadowsMod");
            Put("World", "Shaders", "Shaders switch", "PostShadersMod");
            Put("World", "Sky & Weather", "Game weather", "WeatherControlMod");

            // ---- Snake (a sub-tab of Fun) -----------------------------------
            Put("Snake", "Play", null,
                "SnakeOpenMod", "SnakeExitMod", "SnakeAutoPlayMod", "SnakeAutoRestartMod", "SnakeSpeedControlMod");
            Put("Snake", "Cheats", null,
                "SnakeWallBreakerMod", "SnakeInstantWinMod", "SnakeInvincibilityMod", "SnakeScoreSetterMod", "SnakePelletControlMod");
            Put("Snake", "Stats", null,
                "SnakeStatusOverlay", "SnakePathVisualizerMod", "SnakeStatsTrackerMod", "SnakeBestBeatNotifierMod");

            // ---- Fun ----------------------------------------------------------
            Put("Fun", "Trails", null, "MotionTrailMod", "HandTrailMod", "RainbowTrailMod", "BreadcrumbsMod");
            Put("Fun", "Particles", null,
                "SnowfallMod", "RainfallMod", "ConfettiMod", "FireworksMod", "FirefliesMod", "PartyLightsMod", "BubbleBlowerMod");
            Put("Fun", "Around You", null,
                "ChinaHatMod", "OrbitingOrbsMod", "HaloOrbitMod", "GroundRingMod", "BeaconLightMod", "LaserSightMod", "BuddyPetMod");
            Put("Fun", "Body", null, "GorillaLegsMod");
            Put("Fun", "Games", null, "SpeedrunGhostMod", "BouncyGorillaMod");
            Put("Fun", "Projectiles", null, "ProjectileSpray", "ChangeProjectileType", "SnowballColorMod");
            Put("Fun", "Media & Mirror", null, "MediaPlayerMod", "SpotifyMod", "MirrorHdMod");
            Put("Fun", "Sounds", null, "CustomMenuSoundsMod", "CustomHandTapsMod");

            // ---- Player -------------------------------------------------------
            Put("Player", "You", null, "CosmeticSpoofMod", "GhostMod", "InvisibleMod", "NameChangerMod", "StatSpooferMod", "CustomPropertyMod");
            Put("Player", "Teleport", null,
                "TeleportToPositionMod", "SavedSpotsMod", "TeleportToNearestMod", "TeleportToRandomMod", "TeleportCycleMod", "FollowPlayerMod");
            Put("Player", "Tag", null, "TagAllMod");
            Put("Player", "Rig", null, "SmoothRigMod", "SnappyRigMod");
            Put("Player", "Room", null, "CreateRoomMod", "JoinRoomByCodeMod", "RoomSizeMod");
            Put("Player", "Voice", null, "MuteHandTapsMod", "TextToSpeechMod", "TextToSpeechStopMod");
            // Every safety switch in one place (they used to be split across Player and Game).
            Put("Player", "Safety", null, "AntiCrashMod", "AntiVoiceCrashMod", "TagGuardMod",
                "LocalRigGuardMod", "SafeQuitBoxMod", "CatchAssistMod");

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
            Put("Overlays", "Wrist & Pop-ups", null, "WristMenuMod", "GameAlertsMod");
            Put("Overlays", "Layout", null, "HudEditorMod");
            Put("Overlays", "Screen", null, "Crosshair", "ScreenTint", "FrostedGlassHudMod", "ExampleCustomHudMod");

            // ---- Tools --------------------------------------------------------
            Put("Tools", "Build", null, "Construction", "BundleSpawnerMod");
            Put("Tools", "Inspect", null,
                "RulerMod", "LookDistanceMod", "ObjectInfoMod", "ObjectTogglerMod", "RestoreDisabledObjectsMod", "BeaconMod");
            Put("Tools", "Copy", null, "RoomCodeCopyMod", "PlayerListCopyMod", "LocalIdCopyMod", "PositionCopyMod", "RoomPropsCopyMod");
            Put("Tools", "Debug", null, "ErrorLogMod");
            Put("Tools", "PC & Capture", null,
                "Screenshot", "CursorFreeMod", "FullscreenToggleMod", "HandFlashlightMod", "HighQualityMicMod");

            // ---- Game ---------------------------------------------------------
            Put("Game", "Size", null,
                "NativeSizeLockMod", "SizeChangerMaxMod", "SizeChangerMinMod", "ForcePlayerSizeMod", "SizeChangerInfoOverlay",
                "SizeChangerTeleportMod", "SizeChangerListMod");
            Put("Game", "Gadgets", null, "ItemSpawnerMod", "InstantPlatformGadgetMod", "NetworkTriggersMod");
            Put("Game", "Built-in", null, "FreezeMovementMod", "SwimAnywhereMod", "TagReachMod", "SitOutMod", "SkipCutscenesMod");
            Put("Game", "Shared Blocks", null, "SharedBlocksReturnMod");
            Put("Game", "Master", null, "MasterHitTargetsMod", "MasterRoomAccessMod", "MasterTagAllMod", "MasterUntagAllMod", "MasterRestartRoundMod", "MasterSwitchModeMod", "MasterTagCooldownMod");

            // ---- Performance (its own sub-tab of Client) ----------------------
            Put("Performance", "Graphics", null,
                "PerformancePresetMod", "PotatoGraphicsMod", "ShadowOffMod", "ShadowDistanceLowMod", "LodBiasLowMod", "TextureQualityLowMod",
                "AntiAliasingOffMod", "PixelLightLowMod");
            Put("Performance", "Players", null, "NoMoreCosmetics", "PlayerCullingMod");
            Put("Performance", "Frame Rate", null, "FpsCap60Mod", "FpsCap72Mod", "FpsCap90Mod", "UnlimitedFps");

            // ---- Desktop (one card on the Tools sub-tab) -----------------------
            Put("Tools", "Desktop", null,
                "LockCursorMod", "ShowCursorMod", "BigMenuMod", "CompactMenuMod", "MenuNearMod",
                "PCButtonClicker", "WindowsOverlayMod", "WindowUnlockerMod");

            // ---- Guns (their own tab) ------------------------------------------
            // One list per job, so the Guns tab reads organized too.
            Put("Guns", "Gun Settings", null, "GunLibMod");
            Put("Guns", "Player Guns", null, "TagGunMod", "TeleportGunEnhanced", "MasterTagTargetGunMod");
            Put("Guns", "World Guns", null, "ButtonClickerGunMod", "BlockGunMod");

            // ---- Experimental ---------------------------------------------------
            Put("Experimental", "Fly Brain", null, "FlyBrainMod");
        }

        internal static bool TryGet(Mod mod, out Place place)
        {
            place = default(Place);
            return mod != null && Places.TryGetValue(mod.GetType().Name, out place);
        }
    }
}
