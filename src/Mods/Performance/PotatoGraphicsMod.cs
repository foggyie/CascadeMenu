using NonsenseMenu.Mods.Core;
using UnityEngine;

namespace NonsenseMenu.Mods.Performance
{
    /// <summary>
    /// Potato Graphics: every quality setting at its lowest for the most FPS.
    /// Lowest quality preset, no shadows, no anti-aliasing, no anisotropic
    /// filtering, lowest detail models. Turning it off puts every setting
    /// back exactly as it was.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Performance")]
    public sealed class PotatoGraphicsMod : Mod
    {
        private bool _preset = true;
        private bool _blurryTextures;

        private bool _saved;
        private int _level;
        private float _lodBias;
        private int _antiAliasing;
        private bool _crossFade;
        private AnisotropicFiltering _aniso;
        private int _mipLimit;
        private int _maxLod;
        private ShadowResolution _shadowRes;
        private float _shadowDistance;
        private ShadowQuality _shadows;
        private ShadowProjection _projection;

        public PotatoGraphicsMod()
        {
            Name = "Potato Graphics";
            isToggle = true;
            AddSetting(ModSetting.Toggle("preset", "Lowest quality preset", "Also switch the game to its lowest quality level",
                () => _preset, v => _preset = v));
            AddSetting(ModSetting.Toggle("blurry", "Blurry textures", "Half-resolution textures for even more FPS",
                () => _blurryTextures, v => _blurryTextures = v));
        }

        public override void OnEnable()
        {
            Save();
            if (_preset) QualitySettings.SetQualityLevel(0, true); // first: it resets the settings below
            QualitySettings.lodBias = 0f;
            QualitySettings.antiAliasing = 0;
            QualitySettings.enableLODCrossFade = false;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.globalTextureMipmapLimit = _blurryTextures ? 1 : 0;
            QualitySettings.maximumLODLevel = 0;
            QualitySettings.shadowResolution = ShadowResolution.Low;
            QualitySettings.shadowDistance = 0f;
            QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.shadowProjection = ShadowProjection.CloseFit;
            ModKit.Notify("Potato Graphics", "Lowest graphics on (turn off to restore)");
        }

        public override void OnDisable()
        {
            if (!_saved) return;
            _saved = false;
            if (QualitySettings.GetQualityLevel() != _level) QualitySettings.SetQualityLevel(_level, true);
            QualitySettings.lodBias = _lodBias;
            QualitySettings.antiAliasing = _antiAliasing;
            QualitySettings.enableLODCrossFade = _crossFade;
            QualitySettings.anisotropicFiltering = _aniso;
            QualitySettings.globalTextureMipmapLimit = _mipLimit;
            QualitySettings.maximumLODLevel = _maxLod;
            QualitySettings.shadowResolution = _shadowRes;
            QualitySettings.shadowDistance = _shadowDistance;
            QualitySettings.shadows = _shadows;
            QualitySettings.shadowProjection = _projection;
        }

        private void Save()
        {
            if (_saved) return;
            _saved = true;
            _level = QualitySettings.GetQualityLevel();
            _lodBias = QualitySettings.lodBias;
            _antiAliasing = QualitySettings.antiAliasing;
            _crossFade = QualitySettings.enableLODCrossFade;
            _aniso = QualitySettings.anisotropicFiltering;
            _mipLimit = QualitySettings.globalTextureMipmapLimit;
            _maxLod = QualitySettings.maximumLODLevel;
            _shadowRes = QualitySettings.shadowResolution;
            _shadowDistance = QualitySettings.shadowDistance;
            _shadows = QualitySettings.shadows;
            _projection = QualitySettings.shadowProjection;
        }
    }
}
