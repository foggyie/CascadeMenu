using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// Loads the compiled Nonsense screen shader ("Hidden/Nonsense/Post") from the
    /// AssetBundle built by shaders\build-shaders.ps1. Looks for it embedded in
    /// NonsenseMenu.dll first, then as nonsensepost.bundle next to the DLL.
    /// Unity can't compile shaders at runtime, and Gorilla Tag ships without
    /// URP's own post-processing shaders, so this bundle is what makes real
    /// bloom, sharpening and tone mapping possible.
    /// </summary>
    internal static class PostShaders
    {
        private const string ResourceName = "NonsenseMenu.nonsensepost.bundle";
        private const string FileName = "nonsensepost.bundle";
        private const string ShaderName = "Hidden/Nonsense/Post";

        private static bool _tried;
        private static AssetBundle _bundle;
        private static Shader _shader;
        private static readonly System.Collections.Generic.Dictionary<string, Shader> _all =
            new System.Collections.Generic.Dictionary<string, Shader>();

        /// <summary>
        /// Any shader from the bundle by name ("Nonsense/Chams/Reflect",
        /// "Nonsense/UI/Glass", ...). Null when the bundle or that shader is
        /// missing, or the GPU can't run it.
        /// </summary>
        internal static Shader Find(string name)
        {
            if (!_tried) Load();
            Shader s;
            return _all.TryGetValue(name, out s) && s != null && s.isSupported ? s : null;
        }

        /// <summary>Why the shader isn't available (empty when it is).</summary>
        internal static string Problem { get; private set; } = string.Empty;

        internal static Shader Shader
        {
            get
            {
                if (!_tried) Load();
                return _shader;
            }
        }

        private static void Load()
        {
            _tried = true;
            try
            {
                byte[] bytes = null;
                Assembly self = Assembly.GetExecutingAssembly();
                using (Stream stream = self.GetManifestResourceStream(ResourceName))
                {
                    if (stream != null)
                    {
                        bytes = new byte[stream.Length];
                        int read = 0;
                        while (read < bytes.Length)
                        {
                            int n = stream.Read(bytes, read, bytes.Length - read);
                            if (n <= 0) break;
                            read += n;
                        }
                    }
                }
                if (bytes != null) _bundle = AssetBundle.LoadFromMemory(bytes);
                if (_bundle == null) _bundle = AlreadyLoaded();

                string path = string.Empty;
                if (_bundle == null)
                {
                    string dir = Path.GetDirectoryName(self.Location) ?? string.Empty;
                    path = Path.Combine(dir, FileName);
                    if (File.Exists(path)) _bundle = AssetBundle.LoadFromFile(path);
                }

                if (_bundle == null)
                {
                    if (bytes == null)
                        Problem = "This NonsenseMenu.dll has no shaders inside (" + self.Location + "). Rebuild Nonsense with Unity 6000.2.9f1 installed and copy the new DLL.";
                    else
                        Problem = "The shaders inside NonsenseMenu.dll (" + bytes.Length + " bytes) could not be opened by the game. Restart the game; if it stays, rebuild them.";
                    Report();
                    return;
                }

                foreach (Shader shader in _bundle.LoadAllAssets<Shader>())
                {
                    if (shader == null) continue;
                    _all[shader.name] = shader;
                    if (shader.name == ShaderName) _shader = shader;
                }
                if (_shader == null)
                {
                    Problem = "The shader bundle has no \"" + ShaderName + "\" in it. Rebuild it with shaders\\build-shaders.ps1.";
                }
                else if (!_shader.isSupported)
                {
                    Problem = "The screen shader isn't supported on this GPU / graphics API.";
                    _shader = null;
                }
                else
                {
                    Problem = string.Empty;
                    Plugin.Always?.LogInfo("[Shaders] Screen shader loaded (" + _shader.passCount + " passes).");
                }
                Report();
            }
            catch (Exception exception)
            {
                Problem = "Could not load the shader bundle: " + exception.Message;
                _shader = null;
                Report();
            }
        }

        private static void Report()
        {
            if (!string.IsNullOrEmpty(Problem)) Plugin.Always?.LogWarning("[Shaders] " + Problem);
        }

        /// <summary>
        /// A bundle can only be loaded once per game session: after a hot reload of
        /// the DLL, reuse the one that is already open instead of failing.
        /// </summary>
        private static AssetBundle AlreadyLoaded()
        {
            foreach (AssetBundle bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (bundle == null) continue;
                foreach (string name in bundle.GetAllAssetNames())
                {
                    if (name.EndsWith("nonsensepost.shader", StringComparison.OrdinalIgnoreCase)) return bundle;
                }
            }
            return null;
        }
    }
}
