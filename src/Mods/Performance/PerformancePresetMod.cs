using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Performance
{
    /// <summary>
    /// Performance Preset: one switch for three levels of FPS boost.
    /// Lite keeps the game looking the same, Normal turns off shadows and
    /// smoothing, Aggressive also lowers texture and model detail. Every
    /// setting goes back to how it was when this is turned off, and the preset
    /// is put back after a map loads.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Performance")]
    public sealed class PerformancePresetMod : Mod
    {
        private static readonly string[] Presets = { "Lite (looks the same)", "Normal (balanced)", "Aggressive (most FPS)" };

        private int _preset = 1;
        private bool _uncap = true;

        private bool _saved;
        private int _vsync;
        private int _targetFps;
        private bool _softParticles;
        private ShadowQuality _shadows;
        private int _antiAliasing;
        private AnisotropicFiltering _aniso;
        private int _mipLimit;
        private float _lodBias;
        private bool _reflectionProbes;

        private float _fps;
        private float _nextCheck;

        public PerformancePresetMod()
        {
            Name = "Performance Preset";
            isToggle = true;
            AddSetting(ModSetting.Dropdown("preset", "Preset", "Lite: no visible change. Normal: no shadows or smoothing. Aggressive: also blurrier textures and simpler far models",
                Presets, () => _preset, v => { _preset = Mathf.Clamp(v, 0, Presets.Length - 1); if (Enabled) Apply(); }));
            AddSetting(ModSetting.Toggle("uncap", "Uncap frame rate (PC)", "Turns off V-Sync and the frame cap on a monitor. VR headsets keep their own refresh rate",
                () => _uncap, v => { _uncap = v; if (Enabled) Apply(); }));
            AddSetting(ModSetting.Info("fps", "FPS", "Frames per second right now", () => Mathf.RoundToInt(_fps).ToString()));
        }

        public override void OnEnable()
        {
            Save();
            Apply();
            ModKit.Notify("Performance Preset", Presets[_preset] + " on (turn off to restore)");
        }

        public override void OnDisable()
        {
            if (!_saved) return;
            _saved = false;
            QualitySettings.vSyncCount = _vsync;
            Application.targetFrameRate = _targetFps;
            QualitySettings.softParticles = _softParticles;
            QualitySettings.shadows = _shadows;
            QualitySettings.antiAliasing = _antiAliasing;
            QualitySettings.anisotropicFiltering = _aniso;
            QualitySettings.globalTextureMipmapLimit = _mipLimit;
            QualitySettings.lodBias = _lodBias;
            QualitySettings.realtimeReflectionProbes = _reflectionProbes;
        }

        public override void Update()
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            _fps = Mathf.Lerp(_fps <= 0f ? 1f / dt : _fps, 1f / dt, 0.1f);

            // A map load or another mod can reset quality: put the preset back.
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 2f;
            if (_preset > 0 && QualitySettings.shadows != ShadowQuality.Disable) Apply();
        }

        private void Save()
        {
            if (_saved) return;
            _saved = true;
            _vsync = QualitySettings.vSyncCount;
            _targetFps = Application.targetFrameRate;
            _softParticles = QualitySettings.softParticles;
            _shadows = QualitySettings.shadows;
            _antiAliasing = QualitySettings.antiAliasing;
            _aniso = QualitySettings.anisotropicFiltering;
            _mipLimit = QualitySettings.globalTextureMipmapLimit;
            _lodBias = QualitySettings.lodBias;
            _reflectionProbes = QualitySettings.realtimeReflectionProbes;
        }

        private void Apply()
        {
            if (!_saved) Save();
            if (_uncap && !ModKit.IsVr)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            else
            {
                QualitySettings.vSyncCount = _vsync;
                Application.targetFrameRate = _targetFps;
            }

            switch (_preset)
            {
                case 0: // Lite: keep the look, drop only what nobody notices
                    QualitySettings.softParticles = false;
                    QualitySettings.shadows = _shadows;
                    QualitySettings.antiAliasing = Mathf.Min(_antiAliasing, 2);
                    QualitySettings.anisotropicFiltering = _aniso == AnisotropicFiltering.ForceEnable ? AnisotropicFiltering.Enable : _aniso;
                    QualitySettings.globalTextureMipmapLimit = _mipLimit;
                    QualitySettings.lodBias = _lodBias;
                    QualitySettings.realtimeReflectionProbes = _reflectionProbes;
                    break;
                case 1: // Normal
                    QualitySettings.softParticles = false;
                    QualitySettings.shadows = ShadowQuality.Disable;
                    QualitySettings.antiAliasing = 0;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                    QualitySettings.globalTextureMipmapLimit = _mipLimit;
                    QualitySettings.lodBias = Mathf.Min(_lodBias, 0.8f);
                    QualitySettings.realtimeReflectionProbes = false;
                    break;
                default: // Aggressive
                    QualitySettings.softParticles = false;
                    QualitySettings.shadows = ShadowQuality.Disable;
                    QualitySettings.antiAliasing = 0;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                    QualitySettings.globalTextureMipmapLimit = Mathf.Max(_mipLimit, 2);
                    QualitySettings.lodBias = Mathf.Min(_lodBias, 0.4f);
                    QualitySettings.realtimeReflectionProbes = false;
                    break;
            }
        }
    }
}
