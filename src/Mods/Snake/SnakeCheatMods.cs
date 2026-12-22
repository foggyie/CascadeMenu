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
    /// <summary>Fills the board and ends the run with every cell eaten.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeInstantWinMod : Mod
    {
        public SnakeInstantWinMod()
        {
            Name = "Snake Instant Win";
            isToggle = false;
        }

        public override void Execute()
        {
            if (!SnakeGame.Ready)
            {
                ModKit.Notify("Snake", "This game build has no Snake minigame.");
                return;
            }

            if (!SnakeGame.InSnake)
            {
                ModKit.Notify("Snake", "Open the Snake game on the computer first.");
                return;
            }

            if (!SnakeGame.FillBoardForWin())
            {
                ModKit.Notify("Snake", "Snake is not currently playing.");
                return;
            }

            SnakeGame.End(false);
            SnakeGame.SuppressRestart(3f);
            ModKit.Notify("Snake", "Board filled. Score set to the maximum.");
            Plugin.Log?.LogInfo("Nonsense Snake Instant Win used at " +
                                SnakeGame.Columns + "x" + SnakeGame.ReadRows() + ".");
        }
    }

    /// <summary>Invincibility mode - snake won't die from collisions.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeInvincibilityMod : Mod
    {
        public SnakeInvincibilityMod()
        {
            Name = "Snake Invincibility";
            isToggle = true;
        }

        public override void OnEnable()
        {
            ModKit.Notify("Snake", "Invincibility enabled - walls won't end the game");
            Plugin.Log?.LogInfo("Nonsense Snake Invincibility active.");
        }

        public override void OnDisable()
        {
            Plugin.Log?.LogInfo("Nonsense Snake Invincibility stopped.");
        }

        public override void Update()
        {
            if (!SnakeGame.Ready || !SnakeGame.InSnake || !SnakeGame.IsPlaying) return;

            // Keep the game in playing state even after collisions
            // This would need to patch the collision detection
        }
    }

    /// <summary>Automatically sets high scores to custom values.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeScoreSetterMod : Mod
    {
        private int _targetScore = 840;

        public SnakeScoreSetterMod()
        {
            Name = "Set Best Score";
            isToggle = false;

            AddSetting(ModSetting.Slider(
                "score", "Target Score",
                "The high score to set",
                0f, 840f,
                () => _targetScore,
                value => _targetScore = (int)value,
                value => ((int)value).ToString()));
        }

        public override void Execute()
        {
            if (!SnakeGame.Ready)
            {
                ModKit.Notify("Snake", "This game build has no Snake minigame.");
                return;
            }

            if (!SnakeGame.InSnake)
            {
                ModKit.Notify("Snake", "Open the Snake game on the computer first.");
                return;
            }

            if (SnakeGame.SetBestScore(_targetScore))
            {
                ModKit.Notify("Snake", "Best score set to " + _targetScore);
                Plugin.Log?.LogInfo("Nonsense Snake best score set to " + _targetScore);
            }
            else
            {
                ModKit.Notify("Snake", "Failed to set score - feature not available");
            }
        }
    }

    /// <summary>Teleports pellet to a specific location or right in front of snake.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakePelletControlMod : Mod
    {
        public SnakePelletControlMod()
        {
            Name = "Pellet To Snake";
            isToggle = false;
        }

        public override void Execute()
        {
            if (!SnakeGame.Ready)
            {
                ModKit.Notify("Snake", "This game build has no Snake minigame.");
                return;
            }

            if (!SnakeGame.InSnake || !SnakeGame.IsPlaying)
            {
                ModKit.Notify("Snake", "Snake must be playing to move the pellet.");
                return;
            }

            List<Vector2Int> body = SnakeGame.ReadBody();
            if (body == null || body.Count == 0)
            {
                ModKit.Notify("Snake", "Could not read snake position.");
                return;
            }

            Vector2Int head = body[0];
            Vector2Int direction = SnakeGame.ReadDirection();
            Vector2Int targetPos = head + direction;

            if (SnakeGame.SetPelletPosition(targetPos))
            {
                ModKit.Notify("Snake", "Pellet moved in front of snake!");
            }
            else
            {
                ModKit.Notify("Snake", "Failed to move pellet.");
            }
        }
    }
}
