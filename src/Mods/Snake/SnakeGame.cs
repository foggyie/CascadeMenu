using System;
using System.Collections.Generic;
using System.Reflection;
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
    /// <summary>
    /// Reflection bridge to the computer's Snake minigame. Everything in
    /// GorillaComputer is private, so members are resolved once and cached.
    /// A missing member leaves <see cref="Ready"/> false instead of throwing,
    /// which keeps the mods inert on game builds without the game.
    /// </summary>
    internal static class SnakeGame
    {
        private const int FallbackColumns = 42;

        private static bool _resolved;
        private static bool _ready;

        private static FieldInfo _body;
        private static FieldInfo _pellet;
        private static FieldInfo _direction;
        private static FieldInfo _lastDirection;
        private static FieldInfo _state;
        private static FieldInfo _rows;
        private static FieldInfo _score;
        private static FieldInfo _best;
        private static FieldInfo _columnsField;
        private static FieldInfo _hard;
        private static FieldInfo _walls;

        private static MethodInfo _switchState;
        private static MethodInfo _reset;
        private static MethodInfo _turn;
        private static MethodInfo _end;
        private static MethodInfo _updateScreen;

        private static int _columns = FallbackColumns;
        private static float _suppressRestartUntil;

        internal static bool Ready
        {
            get
            {
                Resolve();
                return _ready;
            }
        }

        internal static int Columns
        {
            get
            {
                Resolve();
                return _columns;
            }
        }

        internal static GorillaComputer Computer
        {
            get { return GorillaComputer.instance; }
        }

        internal static bool InSnake
        {
            get
            {
                GorillaComputer computer = Computer;
                return computer != null && computer.currentState == GorillaComputer.ComputerState.Snake;
            }
        }

        internal static string StateName
        {
            get
            {
                GorillaComputer computer = Computer;
                if (computer == null || _state == null) return string.Empty;
                try { return _state.GetValue(computer)?.ToString() ?? string.Empty; }
                catch { return string.Empty; }
            }
        }

        internal static bool IsPlaying
        {
            get
            {
                string state = StateName;
                return state == "Playing" || state == "Waiting";
            }
        }

        internal static bool IsGameOver
        {
            get { return StateName == "GameOver"; }
        }

        internal static List<Vector2Int> ReadBody()
        {
            GorillaComputer computer = Computer;
            if (computer == null || _body == null) return null;
            try { return (List<Vector2Int>)_body.GetValue(computer); }
            catch { return null; }
        }

        internal static Vector2Int ReadPellet()
        {
            return ReadVector(_pellet);
        }

        internal static Vector2Int ReadDirection()
        {
            return ReadVector(_direction);
        }

        internal static Vector2Int ReadLastDirection()
        {
            return ReadVector(_lastDirection);
        }

        internal static int ReadRows()
        {
            GorillaComputer computer = Computer;
            if (computer == null || _rows == null) return 0;
            try { return (int)_rows.GetValue(computer); }
            catch { return 0; }
        }

        internal static int ReadScore()
        {
            return ReadInt(_score);
        }

        internal static int ReadBest()
        {
            GorillaComputer computer = Computer;
            if (computer == null || _best == null) return 0;
            try
            {
                object value = _best.GetValue(computer);
                int[] perDifficulty = value as int[];
                if (perDifficulty != null)
                {
                    int i = Difficulty;
                    return i >= 0 && i < perDifficulty.Length ? perDifficulty[i] : 0;
                }
                return value is int single ? single : 0;
            }
            catch { return 0; }
        }

        /// <summary>True when the game's new Hard mode (walls) is running.</summary>
        internal static bool HardMode
        {
            get
            {
                GorillaComputer computer = Computer;
                if (computer == null || _hard == null) return false;
                try { return (bool)_hard.GetValue(computer); }
                catch { return false; }
            }
        }

        /// <summary>0 = normal, 1 = hard (index into the game's best-score arrays).</summary>
        internal static int Difficulty
        {
            get { return HardMode ? 1 : 0; }
        }

        /// <summary>Hard-mode wall cells, or null on builds without walls.</summary>
        internal static HashSet<Vector2Int> ReadWalls()
        {
            GorillaComputer computer = Computer;
            if (computer == null || _walls == null) return null;
            try { return _walls.GetValue(computer) as HashSet<Vector2Int>; }
            catch { return null; }
        }

        /// <summary>
        /// Builds an argument list for a game method whose signature changed
        /// between updates: known values first, then defaults for the rest
        /// (e.g. EndSnakeGame(bool) became EndSnakeGame(bool crashed, bool won)).
        /// </summary>
        private static object[] Args(MethodInfo method, params object[] given)
        {
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length == 0) return null;
            var args = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                if (given != null && i < given.Length) args[i] = given[i];
                else if (parameters[i].HasDefaultValue) args[i] = parameters[i].DefaultValue;
                else if (parameters[i].ParameterType.IsValueType) args[i] = Activator.CreateInstance(parameters[i].ParameterType);
            }
            return args;
        }

        internal static void Turn(Vector2Int direction)
        {
            GorillaComputer computer = Computer;
            if (computer == null || _turn == null) return;
            if (direction == Vector2Int.zero) return;

            try { _turn.Invoke(computer, new object[] { direction }); }
            catch (Exception exception) { Plugin.Log?.LogError("Nonsense snake turn failed: " + exception.Message); }
        }

        internal static void Reset()
        {
            GorillaComputer computer = Computer;
            if (computer == null || _reset == null) return;

            try
            {
                _reset.Invoke(computer, Args(_reset, HardMode));
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
            }
            catch (Exception exception) { Plugin.Log?.LogError("Nonsense snake reset failed: " + exception.Message); }
        }

        /// <summary>The game's new title screen (pick 1 = Normal, 2 = Hard).</summary>
        internal static bool IsTitle
        {
            get { return StateName == "Title"; }
        }

        /// <summary>
        /// Starts a fresh run from the title screen, like pressing 1 (Normal)
        /// or 2 (Hard) on the computer. The run waits for the first turn.
        /// </summary>
        internal static void StartGame(bool hard)
        {
            GorillaComputer computer = Computer;
            if (computer == null || _reset == null) return;
            try
            {
                _reset.Invoke(computer, Args(_reset, hard));
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
            }
            catch (Exception exception) { Plugin.Log?.LogError("Nonsense snake start failed: " + exception.Message); }
        }

        internal static void Open()
        {
            GorillaComputer computer = Computer;
            if (computer == null || _switchState == null) return;

            try
            {
                _switchState.Invoke(computer, new object[]
                {
                    GorillaComputer.ComputerState.Snake, true
                });
                if (_reset != null) _reset.Invoke(computer, Args(_reset, HardMode));
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
            }
            catch (Exception exception) { Plugin.Log?.LogError("Nonsense snake open failed: " + exception.Message); }
        }

        internal static void Exit()
        {
            GorillaComputer computer = Computer;
            if (computer == null) return;

            try
            {
                computer.PressButton(GorillaKeyboardBindings.delete);
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
            }
            catch (Exception exception) { Plugin.Log?.LogError("Nonsense snake exit failed: " + exception.Message); }
        }

        internal static void PressRestart()
        {
            GorillaComputer computer = Computer;
            if (computer == null) return;

            try { computer.PressButton(GorillaKeyboardBindings.enter); }
            catch (Exception exception) { Plugin.Log?.LogError("Nonsense snake restart failed: " + exception.Message); }
        }

        internal static void End(bool newBest)
        {
            GorillaComputer computer = Computer;
            if (computer == null || _end == null) return;

            try
            {
                // Old builds: EndSnakeGame(bool newBest). New: EndSnakeGame(bool crashed, bool won).
                _end.Invoke(computer, _end.GetParameters().Length >= 2
                    ? Args(_end, false, newBest)
                    : Args(_end, newBest));
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
            }
            catch (Exception exception) { Plugin.Log?.LogError("Nonsense snake end failed: " + exception.Message); }
        }

        /// <summary>
        /// Sets the best score to a custom value.
        /// Returns false if the field is not accessible.
        /// </summary>
        internal static bool SetBestScore(int score)
        {
            GorillaComputer computer = Computer;
            if (computer == null || _best == null) return false;

            try
            {
                int value = Mathf.Max(0, score);
                int[] perDifficulty = _best.GetValue(computer) as int[];
                if (perDifficulty != null)
                {
                    int i = Difficulty;
                    if (i < 0 || i >= perDifficulty.Length) return false;
                    perDifficulty[i] = value;
                }
                else
                {
                    _best.SetValue(computer, value);
                }
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense snake set best score failed: " + exception.Message);
                return false;
            }
        }

        /// <summary>
        /// Moves the pellet to a specific position.
        /// Returns false if the field is not accessible or position is invalid.
        /// </summary>
        internal static bool SetPelletPosition(Vector2Int position)
        {
            GorillaComputer computer = Computer;
            if (computer == null || _pellet == null) return false;

            int rows = ReadRows();
            if (position.x < 0 || position.x >= _columns || position.y < 0 || position.y >= rows)
                return false;

            // Don't place pellet on snake body
            List<Vector2Int> body = ReadBody();
            if (body != null && body.Contains(position))
                return false;

            try
            {
                _pellet.SetValue(computer, position);
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense snake set pellet failed: " + exception.Message);
                return false;
            }
        }

        /// <summary>
        /// Fills the body with every cell so the run ends at the maximum score.
        /// Returns false when the game is not actually running.
        /// </summary>
        internal static bool FillBoardForWin()
        {
            GorillaComputer computer = Computer;
            if (computer == null) return false;
            if (!InSnake || !IsPlaying) return false;

            List<Vector2Int> body = ReadBody();
            int rows = ReadRows();
            if (body == null || rows <= 0) return false;

            try
            {
                body.Clear();
                for (int y = 0; y < rows; y++)
                {
                    for (int x = 0; x < _columns; x++)
                    {
                        body.Add(new Vector2Int(x, y));
                    }
                }

                if (_score != null) _score.SetValue(computer, body.Count - 1);
                if (_updateScreen != null) _updateScreen.Invoke(computer, null);
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogError("Nonsense snake instant win failed: " + exception.Message);
                return false;
            }
        }

        /// <summary>Stops auto restart from re-entering a game right after a win.</summary>
        internal static void SuppressRestart(float seconds)
        {
            _suppressRestartUntil = Time.time + Mathf.Max(0f, seconds);
        }

        internal static bool RestartSuppressed
        {
            get { return Time.time < _suppressRestartUntil; }
        }

        /// <summary>
        /// Looks a field up by any of its names. The game renames these
        /// between updates (snakeBody → _snakeBody, snakeBestScore →
        /// _snakeBestScores), so each lookup lists old and new spellings.
        /// </summary>
        private static FieldInfo FindField(Type type, params string[] names)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            for (int i = 0; i < names.Length; i++)
            {
                FieldInfo field = type.GetField(names[i], flags);
                if (field != null) return field;
            }
            return null;
        }

        private static MethodInfo FindMethod(Type type, string name)
        {
            return type.GetMethod(
                name,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
        }

        private static int ReadInt(FieldInfo field)
        {
            GorillaComputer computer = Computer;
            if (computer == null || field == null) return 0;
            try { return (int)field.GetValue(computer); }
            catch { return 0; }
        }

        private static Vector2Int ReadVector(FieldInfo field)
        {
            GorillaComputer computer = Computer;
            if (computer == null || field == null) return Vector2Int.zero;
            try { return (Vector2Int)field.GetValue(computer); }
            catch { return Vector2Int.zero; }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;

            try
            {
                Type type = typeof(GorillaComputer);
                _body = FindField(type, "_snakeBody", "snakeBody");
                _pellet = FindField(type, "_snakePellet", "snakePellet");
                _direction = FindField(type, "_snakeDirection", "snakeDirection");
                _lastDirection = FindField(type, "_snakeLastStepDirection", "snakeLastStepDirection");
                _state = FindField(type, "_snakeGameState", "snakeGameState");
                _rows = FindField(type, "_snakeRows", "snakeRows");
                _score = FindField(type, "_snakeScore", "snakeScore");
                _best = FindField(type, "_snakeBestScores", "snakeBestScore");
                _columnsField = FindField(type, "SnakeColumns", "snakeColumns");
                _hard = FindField(type, "_snakeHardMode");
                _walls = FindField(type, "_snakeWalls");

                _switchState = FindMethod(type, "SwitchState");
                _reset = FindMethod(type, "ResetSnakeGame");
                _turn = FindMethod(type, "TurnSnake");
                _end = FindMethod(type, "EndSnakeGame");
                _updateScreen = FindMethod(type, "UpdateScreen");

                if (_columnsField != null)
                {
                    object value = _columnsField.GetValue(null);
                    if (value is int columns && columns > 0) _columns = columns;
                }

                _ready = _body != null && _pellet != null && _direction != null &&
                         _lastDirection != null && _state != null && _rows != null &&
                         _score != null && _turn != null && _end != null &&
                         _switchState != null && _reset != null && _updateScreen != null;
            }
            catch (Exception exception)
            {
                _ready = false;
                Plugin.Log?.LogWarning("Nonsense snake bridge could not be resolved: " + exception.Message);
            }

            if (!_ready)
            {
                Plugin.Log?.LogWarning("Nonsense snake: this game build has no Snake minigame; Snake mods stay disabled.");
            }
        }
    }
}
