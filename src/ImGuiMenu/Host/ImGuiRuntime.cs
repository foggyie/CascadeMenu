using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Makes Dear ImGui available inside the single NonsenseMenu.dll.
    ///
    ///  - ImGui.NET (managed binding) is embedded and served from memory
    ///    through AppDomain.AssemblyResolve, so nothing extra goes in plugins.
    ///  - cimgui.dll (the native Dear ImGui build) is embedded, extracted once
    ///    to BepInEx\cache\NonsenseMenu\, and loaded with LoadLibrary. ImGui.NET's
    ///    [DllImport("cimgui")] then binds to the already-loaded module.
    ///
    /// This class must not touch any ImGuiNET type: it runs before the binding
    /// is resolvable. Everything that does lives in classes JIT-compiled only
    /// after <see cref="Prepare"/> returned true.
    /// </summary>
    internal static class ImGuiRuntime
    {
        private const string ManagedResource = "NonsenseMenu.ImGui.NET.dll";
        private const string NativeResource = "NonsenseMenu.cimgui.dll";

        private static bool _tried;
        private static bool _ready;
        private static Assembly _binding;

        /// <summary>Why ImGui could not start, for the Settings page and the log.</summary>
        internal static string Error { get; private set; }

        internal static bool Ready
        {
            get { return _ready; }
        }

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryW(string path);

        /// <summary>Hooks the resolver. Called from Plugin.Awake, costs nothing.</summary>
        internal static void Register()
        {
            AppDomain.CurrentDomain.AssemblyResolve -= Resolve;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        /// <summary>Extracts and loads the native library once. True when ImGui can run.</summary>
        internal static bool Prepare()
        {
            if (_tried) return _ready;
            _tried = true;

            try
            {
                if (IntPtr.Size != 8)
                {
                    Error = "Dear ImGui needs the 64-bit game.";
                    return false;
                }

                Register();
                if (LoadBinding() == null)
                {
                    Error = "The embedded ImGui.NET binding is missing from this build.";
                    return false;
                }

                string path = ExtractNative();
                if (path == null) return false;

                IntPtr handle = LoadLibraryW(path);
                if (handle == IntPtr.Zero)
                {
                    Error = "Windows could not load cimgui.dll (error " + Marshal.GetLastWin32Error() + ").";
                    return false;
                }

                _ready = true;
                Plugin.Log?.LogInfo("Dear ImGui ready (" + path + ").");
            }
            catch (Exception exception)
            {
                Error = exception.GetType().Name + ": " + exception.Message;
                Plugin.Log?.LogError("Dear ImGui failed to start: " + exception);
            }
            return _ready;
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            return string.Equals(name, "ImGui.NET", StringComparison.OrdinalIgnoreCase) ? LoadBinding() : null;
        }

        private static Assembly LoadBinding()
        {
            if (_binding != null) return _binding;
            using (Stream stream = typeof(ImGuiRuntime).Assembly.GetManifestResourceStream(ManagedResource))
            {
                if (stream == null) return null;
                var bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                _binding = Assembly.Load(bytes);
            }
            return _binding;
        }

        /// <summary>
        /// Writes cimgui.dll next to the BepInEx cache, re-using an existing
        /// copy when it is the same size (it is locked while the game runs).
        /// </summary>
        private static string ExtractNative()
        {
            using (Stream stream = typeof(ImGuiRuntime).Assembly.GetManifestResourceStream(NativeResource))
            {
                if (stream == null)
                {
                    Error = "The embedded cimgui.dll is missing from this build.";
                    return null;
                }

                string dir = Path.Combine(Paths.CachePath, "NonsenseMenu");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "cimgui.dll");

                var existing = new FileInfo(path);
                if (existing.Exists && existing.Length == stream.Length) return path;

                try
                {
                    using (FileStream file = File.Create(path))
                    {
                        stream.CopyTo(file);
                    }
                }
                catch (IOException)
                {
                    // Locked by another game instance: use a versioned name instead.
                    path = Path.Combine(dir, "cimgui-" + stream.Length + ".dll");
                    if (!File.Exists(path))
                    {
                        stream.Position = 0;
                        using (FileStream file = File.Create(path))
                        {
                            stream.CopyTo(file);
                        }
                    }
                }
                return path;
            }
        }
    }
}
