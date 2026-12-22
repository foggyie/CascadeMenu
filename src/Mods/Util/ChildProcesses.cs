using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NonsenseMenu.Mods.Util
{
    /// <summary>
    /// Programs the mod starts that must not outlive the game (the Fly Brain
    /// Python program, the Spotify helper, yt-dlp, text to speech).
    ///
    /// Steam counts every program the game started as part of the game, so one
    /// left running keeps Gorilla Tag "running" in Steam after it closes. They
    /// go in a Windows job object set to close everything in it when the job
    /// closes, and Windows closes the job when the game process ends: a normal
    /// quit, a crash or End task. (Not for Restart game: that one has to
    /// outlive the game to start it again.)
    /// </summary>
    internal static class ChildProcesses
    {
        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JobObjectLimitKillOnJobClose = 0x2000;

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimits
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ExtendedLimits
        {
            public BasicLimits BasicLimitInformation;
            public IoCounters IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string name);

        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint length);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        // Never closed on purpose: Windows closes it when the game exits, which closes the programs.
        private static IntPtr _job = IntPtr.Zero;
        private static bool _failed;

        /// <summary>Ties a program the mod just started to the game's lifetime. Safe to call on any platform.</summary>
        internal static void Track(Process process)
        {
            if (process == null) return;
            try
            {
                if (!EnsureJob()) return;
                if (!AssignProcessToJobObject(_job, process.Handle))
                    Plugin.Log?.LogDebug("Child process not tied to the game (error " + Marshal.GetLastWin32Error() + ")");
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogDebug("Child process not tied to the game: " + exception.Message);
            }
        }

        private static bool EnsureJob()
        {
            if (_job != IntPtr.Zero) return true;
            if (_failed || Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            IntPtr job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) { _failed = true; return false; }
            var info = new ExtendedLimits();
            info.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
            if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref info, (uint)Marshal.SizeOf(typeof(ExtendedLimits))))
            {
                _failed = true;
                return false;
            }
            _job = job;
            return true;
        }
    }
}
