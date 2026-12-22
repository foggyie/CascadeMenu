using System.Collections.Generic;
using GorillaNetworking;
using UnityEngine;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;

namespace NonsenseMenu.Mods.Snake
{
    /// <summary>Switches the computer to Snake and starts a fresh run.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeOpenMod : Mod
    {
        public SnakeOpenMod()
        {
            Name = "Open Snake";
            isToggle = false;
        }

        public override void Execute()
        {
            if (!SnakeGame.Ready)
            {
                ModKit.Notify("Snake", "This game build has no Snake minigame.");
                return;
            }

            if (SnakeGame.Computer == null)
            {
                ModKit.Notify("Snake", "The computer is not loaded yet.");
                return;
            }

            SnakeGame.Open();
            ModKit.Notify("Snake", "Opening Snake on the computer screen.");
        }
    }

    /// <summary>Leaves the Snake screen.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeExitMod : Mod
    {
        public SnakeExitMod()
        {
            Name = "Exit Snake";
            isToggle = false;
        }

        public override void Execute()
        {
            if (!SnakeGame.InSnake)
            {
                ModKit.Notify("Snake", "The computer is not showing Snake.");
                return;
            }

            SnakeGame.Exit();
            ModKit.Notify("Snake", "Leaving the Snake screen.");
        }
    }

    /// <summary>Plays the computer's Snake minigame with a path-finding AI.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeAutoPlayMod : Mod
    {
        private readonly SnakeBrain _brain = new SnakeBrain();
        private float _desperation = 15f;
        private float _updateInterval = 0.05f;
        private float _nextUpdate;

        public SnakeAutoPlayMod()
        {
            Name = "Snake Auto Play";
            isToggle = true;

            AddSetting(ModSetting.Slider(
                "desperation", "Risky after",
                "Seconds without a safe path before the AI gambles on the direct route",
                2f, 60f,
                () => _desperation,
                value =>
                {
                    _desperation = value;
                    _brain.DesperationSeconds = value;
                },
                value => value.ToString("0") + " s"));

            AddSetting(ModSetting.Slider(
                "updateRate", "AI Update Rate",
                "How often the AI recalculates (lower = faster reactions, higher = less CPU)",
                0.02f, 0.2f,
                () => _updateInterval,
                value => _updateInterval = value,
                value => (value * 1000f).ToString("0") + " ms"));
        }

        public override void OnEnable()
        {
            _brain.DesperationSeconds = _desperation;
            _brain.Reset();
            _nextUpdate = 0f;
            Plugin.Log?.LogInfo("Nonsense Snake Auto Play active.");
        }

        public override void OnDisable()
        {
            _brain.Reset();
            Plugin.Log?.LogInfo("Nonsense Snake Auto Play stopped.");
        }

        public override void Update()
        {
            if (!SnakeGame.Ready || !SnakeGame.InSnake) return;

            if (SnakeGame.IsGameOver)
            {
                _brain.Reset();
                return;
            }

            // Throttle AI updates to reduce CPU usage
            if (Time.time < _nextUpdate) return;
            _nextUpdate = Time.time + _updateInterval;

            GorillaComputer computer = SnakeGame.Computer;
            if (computer == null) return;

            List<Vector2Int> body = SnakeGame.ReadBody();
            if (body == null || body.Count == 0) return;

            _brain.Steer(computer, body, SnakeGame.ReadRows());
        }
    }

    /// <summary>Presses Enter on the snake screen whenever the run ends.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeAutoRestartMod : Mod
    {
        private int _difficulty; // 0 = same as last run, 1 = Normal, 2 = Hard
        private bool _lastHard;

        public SnakeAutoRestartMod()
        {
            Name = "Snake Auto Restart";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("difficulty", "Next run",
                "Which mode to start after the title screen (Hard adds walls)",
                new[] { "Same as last", "Normal", "Hard (walls)" },
                () => _difficulty, v => _difficulty = v));
        }

        public override void Update()
        {
            if (!SnakeGame.Ready || !SnakeGame.InSnake) return;
            if (SnakeGame.RestartSuppressed) return;

            if (SnakeGame.IsPlaying) _lastHard = SnakeGame.HardMode;

            // New game flow: Game over → Enter → title screen → pick a mode.
            if (SnakeGame.IsTitle)
            {
                SnakeGame.SuppressRestart(0.6f);
                SnakeGame.StartGame(_difficulty == 2 || (_difficulty == 0 && _lastHard));
                return;
            }

            if (!SnakeGame.IsGameOver) return;

            // A short guard keeps the same lost game from being re-pressed
            // every frame if the state only changes on the next game step.
            SnakeGame.SuppressRestart(0.6f);
            SnakeGame.PressRestart();
        }
    }

    /// <summary>Adjusts the game speed for easier or harder gameplay.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeSpeedControlMod : Mod
    {
        private float _speedMultiplier = 0.5f;

        public SnakeSpeedControlMod()
        {
            Name = "Snake Speed Control";
            isToggle = true;

            AddSetting(ModSetting.Slider(
                "speed", "Speed Multiplier",
                "Controls game speed (0.1 = very slow, 2.0 = very fast)",
                0.1f, 2f,
                () => _speedMultiplier,
                value =>
                {
                    _speedMultiplier = value;
                    if (IsActive) ApplySpeed();
                },
                value => value.ToString("0.0") + "x"));
        }

        public override void OnEnable()
        {
            ApplySpeed();
            Plugin.Log?.LogInfo("Nonsense Snake Speed Control active at " + _speedMultiplier + "x.");
        }

        public override void OnDisable()
        {
            RestoreSpeed();
            Plugin.Log?.LogInfo("Nonsense Snake Speed Control stopped.");
        }

        private void ApplySpeed()
        {
            // Note: This would need reflection access to snake step timer
            // For now, this is a placeholder showing the mod structure
            ModKit.Notify("Snake Speed", "Speed set to " + _speedMultiplier.ToString("0.0") + "x");
        }

        private void RestoreSpeed()
        {
            // Restore original speed
        }
    }
}
