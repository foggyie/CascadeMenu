using System;
using System.Diagnostics;
using System.IO;
using BepInEx;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Experimental
{
    /// <summary>
    /// "Real fly brain only" and starting the brain program for the player.
    /// </summary>
    public sealed partial class FlyBrainMod
    {
        private bool _autoStart = true;
        private Process _program;
        private float _nextLaunch;
        private string _programProblem;

        /// <summary>
        /// The connectome alone: its eyes see every player, the program
        /// answers with what its descending neurons do, and that is all that
        /// moves the gorilla. No goal, mind, path, climbing, flying, wall
        /// reflex or baseline walking. No answer: it stands still.
        /// </summary>
        private void PureStep(GTPlayer player)
        {
            _chase = false;
            _target = null;
            _flying = false;
            _swinging = false;
            _leaping = false;
            _climbing = false;
            _avoidClimb = false;
            _hasNav = false;
            if (_ghosting) StopGhost();

            Sense(player, 1f / 30f);
            EnsureProgram();
            Exchange();
            if (Time.unscaledTime - _lastReply > 1f)
            {
                _forward = 0f;
                _turn = 0f;
                _jumpNow = false;
                _lastBrainActivity = _programProblem ?? "no answer from tools\\flybrain\\flybrain.py yet (it takes a few seconds to load the connectome)";
            }
        }

        /// <summary>Starts flybrain.py in connectome mode when it isn't answering and we may start it.</summary>
        private void EnsureProgram()
        {
            if (!_autoStart || _brain == 2) return;
            if (_program != null)
            {
                bool exited;
                try { exited = _program.HasExited; } catch { exited = true; }
                if (!exited) return;
                _program.Dispose();
                _program = null;
                _programProblem = "the brain program closed (look at its window for the error); trying again soon";
            }
            float now = Time.unscaledTime;
            if (now - _lastReply < 3f || now < _nextLaunch) return;   // something already answers
            _nextLaunch = now + 20f;

            string script = FindScript();
            if (script == null)
            {
                _programProblem = "flybrain.py not found: put its folder path in BepInEx\\plugins\\flybrain.path";
                return;
            }
            // The brain is a Python program (flybrain.py). It runs in its own cmd window so you
            // can see it working, and the window stays open with the error if Python fails.
            string args = "\"" + script + "\" --mode connectome --port " + _port;
            string line = "title Nonsense Fly Brain (Python)"
                        + " & echo Nonsense Fly Brain: running flybrain.py with Python. Keep this window open while it plays."
                        + " & (where python >nul 2>nul && python " + args + " || py -3 " + args + ")"
                        + " || (echo. & echo Python failed: install Python 3 and tools\\flybrain\\requirements.txt & pause)";
            try
            {
                _program = Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/s /c \"" + line + "\"",
                    WorkingDirectory = Path.GetDirectoryName(script),
                    UseShellExecute = true,
                });
                if (_program != null)
                {
                    // Closes with the game, even on a crash (else Steam thinks the game is still running).
                    NonsenseMenu.Mods.Util.ChildProcesses.Track(_program);
                    _programProblem = null;
                    ModKit.Notify("Fly Brain", "Starting the real fly brain in Python (a cmd window opens; loading takes a few seconds)");
                    return;
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogDebug("Fly Brain: couldn't start cmd: " + exception.Message);
            }
            _programProblem = "couldn't start Python: install Python 3 and the packages in tools\\flybrain\\requirements.txt";
        }

        /// <summary>Closes the program only if this mod started it.</summary>
        private void StopProgram()
        {
            if (_program == null) return;
            // Close the cmd window and the Python program inside it (Kill alone would leave Python running).
            try
            {
                if (!_program.HasExited)
                {
                    using (Process kill = Process.Start(new ProcessStartInfo
                    {
                        FileName = "taskkill",
                        Arguments = "/T /F /PID " + _program.Id,
                        CreateNoWindow = true,
                        UseShellExecute = false,
                    }))
                    {
                        kill?.WaitForExit(2000);
                    }
                }
            }
            catch { }
            try { if (!_program.HasExited) _program.Kill(); } catch { }
            try { _program.Dispose(); } catch { }
            _program = null;
            _nextLaunch = 0f;
        }

        private static string FindScript()
        {
            try
            {
                string pointer = Path.Combine(Paths.PluginPath, "flybrain.path");
                if (File.Exists(pointer))
                {
                    string folder = File.ReadAllText(pointer).Trim().Trim('"');
                    string fromPointer = Path.Combine(folder, "flybrain.py");
                    if (File.Exists(fromPointer)) return fromPointer;
                }
                foreach (string folder in new[]
                {
                    Path.Combine(Paths.PluginPath, "flybrain"),
                    Path.Combine(Paths.GameRootPath, "flybrain"),
                })
                {
                    string candidate = Path.Combine(folder, "flybrain.py");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogDebug("Fly Brain: looking for flybrain.py: " + exception.Message);
            }
            return null;
        }

        private string ProgramNote()
        {
            if (_brain == 2) return string.Empty;
            if (_program != null) return " (program started by the menu)";
            return _programProblem != null && Time.unscaledTime - _lastReply > 1f ? " (" + _programProblem + ")" : string.Empty;
        }
    }
}
