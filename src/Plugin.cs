using BepInEx;
using BepInEx.Logging;
using UnityEngine;
using NonsenseMenu.Menu;

namespace NonsenseMenu
{
    /// <summary>
    /// Central gated logger for NonsenseMenu.
    /// When <see cref="Enabled"/> is false (controlled by the Debug Log toggle
    /// in Settings), all <c>Plugin.Log</c> calls are suppressed with zero overhead.
    /// </summary>
    internal sealed class NonsenseLogger
    {
        private readonly ManualLogSource _source;

        /// <summary>Master switch synced with <see cref="MenuConfig.VerboseLogging"/>.</summary>
        public static bool Enabled { get; set; }

        public NonsenseLogger(ManualLogSource source)
        {
            _source = source;
        }

        public void LogInfo(object data)
        {
            if (Enabled && _source != null) _source.LogInfo(data);
        }

        public void LogWarning(object data)
        {
            if (Enabled && _source != null) _source.LogWarning(data);
        }

        public void LogError(object data)
        {
            if (Enabled && _source != null) _source.LogError(data);
        }

        public void LogDebug(object data)
        {
            if (Enabled && _source != null) _source.LogDebug(data);
        }

        public void LogMessage(object data)
        {
            if (Enabled && _source != null) _source.LogMessage(data);
        }

        public void LogFatal(object data)
        {
            if (Enabled && _source != null) _source.LogFatal(data);
        }
    }

    [BepInPlugin(PluginInfo.GUID, PluginInfo.NAME, PluginInfo.VERSION)]
    [BepInIncompatibility(OldNameUpgrade.OldGuid)] // never two copies of the menu at once
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance { get; private set; }
        internal static NonsenseLogger Log { get; private set; }

        /// <summary>Always-on log for problems the user has to see, even with Debug log off.</summary>
        internal static BepInEx.Logging.ManualLogSource Always { get; private set; }

        /// <summary>Convenient static reference to the root GameObject so other systems can hook in.</summary>
        public static GameObject Root;

        private void Awake()
        {
            Instance = this;
            Log = new NonsenseLogger(Logger);
            Always = Logger;

            // Settings saved under the menu's old name move over on the first start.
            if (OldNameUpgrade.Run(Config.ConfigFilePath)) Config.Reload();

            // Lets the embedded Dear ImGui binding resolve (menu style "Dear ImGui").
            NonsenseMenu.ImGuiMenu.ImGuiRuntime.Register();

            NonsenseMenu.Mods.Tools.DebugLogListener.Attach();

            EnsureRoot();

            Log.LogInfo(PluginInfo.NAME + " v" + PluginInfo.VERSION + " loaded.");
        }

        private void EnsureRoot()
        {
            if (Root != null) return;

            Root = new GameObject("NonsenseMenu_Root");
            DontDestroyOnLoad(Root);
            Root.AddComponent<NonsenseMenuBehaviour>();
        }

        private void OnDestroy()
        {
            if (Root != null)
            {
                Destroy(Root);
                Root = null;
            }

            // Keep Log assigned for other components to write during shutdown
            Instance = null;
        }
    }
}
