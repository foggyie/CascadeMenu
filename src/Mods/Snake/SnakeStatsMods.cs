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
    /// <summary>Live Snake state, score, best score and board size.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeStatusOverlay : OverlayMod
    {
        public SnakeStatusOverlay()
        {
            Name = "Snake Status";
            DefaultAnchor = HudAnchor.TopLeft;
            DefaultSlot = 4;
            CardHeight = 150f;
            FontSize = 18f;
            AutoSize = true;
            RefreshInterval = 0.15f;
        }

        protected override string Build()
        {
            if (!SnakeGame.Ready) return "<b>SNAKE</b>\nnot available in this game build";
            if (SnakeGame.Computer == null) return "<b>SNAKE</b>\ncomputer not loaded";
            if (!SnakeGame.InSnake) return "<b>SNAKE</b>\ncomputer is not on the Snake screen";

            int rows = SnakeGame.ReadRows();
            int length = 0;
            var body = SnakeGame.ReadBody();
            if (body != null) length = body.Count;

            int maxScore = SnakeGame.Columns * rows - 1;
            int score = SnakeGame.ReadScore();
            float completion = maxScore > 0 ? (score / (float)maxScore) * 100f : 0f;

            return "<b>SNAKE</b>\n" +
                   "State      " + SnakeGame.StateName + "\n" +
                   "Mode       " + (SnakeGame.HardMode ? "Hard (" + (SnakeGame.ReadWalls()?.Count ?? 0) + " walls)" : "Normal") + "\n" +
                   "Score      " + score + " / " + maxScore + "\n" +
                   "Progress   " + completion.ToString("0.0") + "%\n" +
                   "Best       " + SnakeGame.ReadBest() + "\n" +
                   "Length     " + length + "\n" +
                   "Board      " + SnakeGame.Columns + " x " + rows;
        }
    }

    /// <summary>Shows the optimal path to the pellet on screen.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakePathVisualizerMod : Mod
    {
        private readonly SnakeBrain _pathfinder = new SnakeBrain();
        private LineRenderer _pathLine;
        private GameObject _pathRoot;

        public SnakePathVisualizerMod()
        {
            Name = "Snake Path Visualizer";
            isToggle = true;
        }

        public override void OnEnable()
        {
            _pathRoot = new GameObject("SnakePathVisualizer");
            _pathLine = ModKit.Line("PathLine", _pathRoot.transform, 100, 0.02f, false);
            _pathLine.startColor = new Color(0f, 1f, 0f, 0.6f);
            _pathLine.endColor = new Color(1f, 1f, 0f, 0.6f);
            Plugin.Log?.LogInfo("Nonsense Snake Path Visualizer active.");
        }

        public override void OnDisable()
        {
            if (_pathRoot != null) Object.Destroy(_pathRoot);
            _pathLine = null;
            Plugin.Log?.LogInfo("Nonsense Snake Path Visualizer stopped.");
        }

        public override void Update()
        {
            if (_pathLine == null || !SnakeGame.Ready || !SnakeGame.InSnake || !SnakeGame.IsPlaying)
            {
                if (_pathLine != null) _pathLine.positionCount = 0;
                return;
            }

            // Visualization would require converting grid coordinates to world space
            // This is a structural example of the mod
            _pathLine.positionCount = 0;
        }
    }

    /// <summary>Run statistics tracking across multiple games.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeStatsTrackerMod : OverlayMod
    {
        private int _totalGames;
        private int _totalWins;
        private int _totalScore;
        private int _longestSnake;
        private float _totalPlayTime;
        private float _gameStartTime;
        private bool _wasPlaying;

        public SnakeStatsTrackerMod()
        {
            Name = "Snake Statistics";
            DefaultAnchor = HudAnchor.TopRight;
            DefaultSlot = 4;
            CardHeight = 180f;
            FontSize = 16f;
            AutoSize = true;
            RefreshInterval = 0.5f;
        }

        protected override string Build()
        {
            if (!SnakeGame.Ready) return "<b>SNAKE STATS</b>\nnot available";
            if (!SnakeGame.InSnake) return "<b>SNAKE STATS</b>\nopen Snake to track";

            bool isPlaying = SnakeGame.IsPlaying;
            bool isGameOver = SnakeGame.IsGameOver;

            // Track game start
            if (isPlaying && !_wasPlaying)
            {
                _gameStartTime = Time.time;
                _totalGames++;
            }

            // Track game end
            if (isGameOver && _wasPlaying)
            {
                _totalPlayTime += Time.time - _gameStartTime;
                int score = SnakeGame.ReadScore();
                _totalScore += score;

                int maxScore = SnakeGame.Columns * SnakeGame.ReadRows() - 1;
                if (score >= maxScore) _totalWins++;

                List<Vector2Int> body = SnakeGame.ReadBody();
                if (body != null && body.Count > _longestSnake)
                    _longestSnake = body.Count;
            }

            _wasPlaying = isPlaying;

            float avgScore = _totalGames > 0 ? _totalScore / (float)_totalGames : 0f;
            float winRate = _totalGames > 0 ? (_totalWins / (float)_totalGames) * 100f : 0f;
            int avgTime = _totalGames > 0 ? (int)(_totalPlayTime / _totalGames) : 0;

            return "<b>SNAKE STATISTICS</b>\n" +
                   "Games Played   " + _totalGames + "\n" +
                   "Wins           " + _totalWins + " (" + winRate.ToString("0.0") + "%)\n" +
                   "Total Score    " + _totalScore + "\n" +
                   "Avg Score      " + avgScore.ToString("0.0") + "\n" +
                   "Longest Snake  " + _longestSnake + "\n" +
                   "Avg Game Time  " + avgTime + "s";
        }
    }

    /// <summary>Notifies when you beat your personal best.</summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeBestBeatNotifierMod : Mod
    {
        private int _lastBest = -1;
        private bool _notifiedThisGame;

        public SnakeBestBeatNotifierMod()
        {
            Name = "Best Score Notifier";
            isToggle = true;
        }

        public override void OnEnable()
        {
            _lastBest = -1;
            _notifiedThisGame = false;
        }

        public override void Update()
        {
            if (!SnakeGame.Ready || !SnakeGame.InSnake) return;

            int currentBest = SnakeGame.ReadBest();

            if (_lastBest >= 0 && currentBest > _lastBest && !_notifiedThisGame)
            {
                ModKit.Notify("Snake", "🎉 NEW BEST SCORE: " + currentBest + "!");
                _notifiedThisGame = true;
            }

            if (SnakeGame.IsPlaying)
            {
                _notifiedThisGame = false;
            }

            _lastBest = currentBest;
        }
    }
}
