using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Fog (Gorilla Tag's ground fog plus Unity distance fog) and the ambient
    /// light colors. Screen color grading lives in <see cref="WorldGrade"/>.
    /// Everything touched is captured first and put back in <see cref="Restore"/>.
    /// </summary>
    internal sealed class WorldLook
    {
        internal static readonly string[] FogStyleNames = { "Ground fog", "Distance fog", "Ground + distance" };

        // Gorilla Tag's zone ground fog globals (see ZoneShaderSettings).
        private static readonly int GroundFogColorId = Shader.PropertyToID("_ZoneGroundFogColor");
        private static readonly int GroundFogDepthFadeSqId = Shader.PropertyToID("_ZoneGroundFogDepthFadeSq");
        private static readonly int GroundFogHeightId = Shader.PropertyToID("_ZoneGroundFogHeight");
        private static readonly int GroundFogHeightFadeId = Shader.PropertyToID("_ZoneGroundFogHeightFade");

        // Fog / ambient capture.
        private bool _fogTaken;
        private bool _savedFog;
        private FogMode _savedFogMode;
        private Color _savedFogColor;
        private float _savedFogStart;
        private float _savedFogEnd;
        private float _savedFogDensity;
        private Color _savedGroundColor;
        private float _savedGroundDepth;
        private float _savedGroundHeight;
        private float _savedGroundHeightFade;

        private bool _ambientTaken;
        private AmbientMode _savedAmbientMode;
        private Color _savedSky;
        private Color _savedEquator;
        private Color _savedGround;
        private Color _savedAmbientLight;
        private float _savedAmbientIntensity;
        private Vector4 _lastAmbient = new Vector4(-1f, -1f, -1f, -1f);


        internal void Update(WorldFxSettings s)
        {
            UpdateFog(s);
            UpdateAmbient(s);
        }

        internal void Restore()
        {
            RestoreFog();
            RestoreAmbient();
        }

        // -----------------------------------------------------------------
        // Fog
        // -----------------------------------------------------------------

        private void UpdateFog(WorldFxSettings s)
        {
            if (!s.FogEnabled)
            {
                RestoreFog();
                return;
            }

            if (!_fogTaken)
            {
                _savedFog = RenderSettings.fog;
                _savedFogMode = RenderSettings.fogMode;
                _savedFogColor = RenderSettings.fogColor;
                _savedFogStart = RenderSettings.fogStartDistance;
                _savedFogEnd = RenderSettings.fogEndDistance;
                _savedFogDensity = RenderSettings.fogDensity;
                _savedGroundColor = Shader.GetGlobalColor(GroundFogColorId);
                _savedGroundDepth = Shader.GetGlobalFloat(GroundFogDepthFadeSqId);
                _savedGroundHeight = Shader.GetGlobalFloat(GroundFogHeightId);
                _savedGroundHeightFade = Shader.GetGlobalFloat(GroundFogHeightFadeId);
                _fogTaken = true;
            }

            float density = Mathf.Clamp01(s.FogDensity);
            // Denser fog closes in: full opacity at FogDistance when density is 1.
            float distance = Mathf.Max(2f, s.FogDistance / Mathf.Lerp(0.25f, 1f, density));

            bool ground = s.FogStyle == 0 || s.FogStyle == 2;
            bool unity = s.FogStyle == 1 || s.FogStyle == 2;

            if (ground)
            {
                Color fog = s.FogColor;
                fog.a = density;
                Shader.SetGlobalColor(GroundFogColorId, fog);
                Shader.SetGlobalFloat(GroundFogDepthFadeSqId, 1f / Mathf.Max(1e-5f, distance * distance));
                Shader.SetGlobalFloat(GroundFogHeightId, s.FogHeight);
                Shader.SetGlobalFloat(GroundFogHeightFadeId, 1f / Mathf.Max(1e-5f, s.FogHeightFade));
            }
            else
            {
                Shader.SetGlobalColor(GroundFogColorId, new Color(0f, 0f, 0f, 0f));
                Shader.SetGlobalFloat(GroundFogHeightId, -9999f);
            }

            RenderSettings.fog = unity;
            if (unity)
            {
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = s.FogColor;
                RenderSettings.fogStartDistance = distance * 0.08f;
                RenderSettings.fogEndDistance = distance;
                RenderSettings.fogDensity = density * 0.05f;
            }
        }

        private void RestoreFog()
        {
            if (!_fogTaken) return;
            _fogTaken = false;

            RenderSettings.fog = _savedFog;
            RenderSettings.fogMode = _savedFogMode;
            RenderSettings.fogColor = _savedFogColor;
            RenderSettings.fogStartDistance = _savedFogStart;
            RenderSettings.fogEndDistance = _savedFogEnd;
            RenderSettings.fogDensity = _savedFogDensity;

            Shader.SetGlobalColor(GroundFogColorId, _savedGroundColor);
            Shader.SetGlobalFloat(GroundFogDepthFadeSqId, _savedGroundDepth);
            Shader.SetGlobalFloat(GroundFogHeightId, _savedGroundHeight);
            Shader.SetGlobalFloat(GroundFogHeightFadeId, _savedGroundHeightFade);

            // If the zone changed while fog was on, let the game re-apply its own values.
            ReapplyZoneFog();
        }

        private static void ReapplyZoneFog()
        {
            try
            {
                Type type = HarmonyLib.AccessTools.TypeByName("GorillaTag.Rendering.ZoneShaderSettings");
                if (type == null) return;
                PropertyInfo active = type.GetProperty("activeInstance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                object instance = active != null ? active.GetValue(null, null) : null;
                if (instance == null) return;
                MethodInfo apply = type.GetMethod("ApplyValues", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                apply?.Invoke(instance, null);
            }
            catch { }
        }

        // -----------------------------------------------------------------
        // Ambient light
        // -----------------------------------------------------------------

        private void UpdateAmbient(WorldFxSettings s)
        {
            if (!s.AmbientOverride)
            {
                RestoreAmbient();
                return;
            }

            if (!_ambientTaken)
            {
                _savedAmbientMode = RenderSettings.ambientMode;
                _savedSky = RenderSettings.ambientSkyColor;
                _savedEquator = RenderSettings.ambientEquatorColor;
                _savedGround = RenderSettings.ambientGroundColor;
                _savedAmbientLight = RenderSettings.ambientLight;
                _savedAmbientIntensity = RenderSettings.ambientIntensity;
                _ambientTaken = true;
            }

            float k = Mathf.Max(0f, s.AmbientIntensity);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = s.AmbientSky * k;
            RenderSettings.ambientEquatorColor = s.AmbientEquator * k;
            RenderSettings.ambientGroundColor = s.AmbientGround * k;
            RenderSettings.ambientIntensity = k;

            // URP lights objects from the ambient probe, which Unity only rebuilds
            // from these colors when asked: without this the change never shows.
            Vector4 now = new Vector4(
                s.AmbientSky.r + s.AmbientSky.g * 3f + s.AmbientSky.b * 9f,
                s.AmbientEquator.r + s.AmbientEquator.g * 3f + s.AmbientEquator.b * 9f,
                s.AmbientGround.r + s.AmbientGround.g * 3f + s.AmbientGround.b * 9f, k);
            if (now != _lastAmbient)
            {
                _lastAmbient = now;
                DynamicGI.UpdateEnvironment();
            }
        }

        private void RestoreAmbient()
        {
            if (!_ambientTaken) return;
            _ambientTaken = false;
            RenderSettings.ambientMode = _savedAmbientMode;
            RenderSettings.ambientSkyColor = _savedSky;
            RenderSettings.ambientEquatorColor = _savedEquator;
            RenderSettings.ambientGroundColor = _savedGround;
            RenderSettings.ambientLight = _savedAmbientLight;
            RenderSettings.ambientIntensity = _savedAmbientIntensity;
            _lastAmbient = new Vector4(-1f, -1f, -1f, -1f);
            DynamicGI.UpdateEnvironment();
        }
    }
}
