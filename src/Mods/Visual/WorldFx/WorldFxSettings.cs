using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Every value the World FX page edits. Public fields only: the store
    /// serializes them by name, so adding a field later keeps old saves valid.
    /// </summary>
    internal sealed class WorldFxSettings
    {
        // ---- Time & date ------------------------------------------------
        public bool TimeOverride = true;
        public int TimeMode = 0;              // 0 fixed, 1 real clock, 2 fast cycle
        public float TimeOfDay = 0.45f;       // 0..1 position inside Gorilla Tag's day cycle
        public float CycleMinutes = 8f;       // real minutes per full in-game day
        public bool SeasonOverride = false;
        public int Season = 4;                // Winter, Spring, Summer, Fall, From real date

        // ---- Lighting -------------------------------------------------------
        public bool AmbientOverride = false;
        public Color AmbientSky = new Color(0.62f, 0.70f, 0.90f, 1f);
        public Color AmbientEquator = new Color(0.55f, 0.52f, 0.50f, 1f);
        public Color AmbientGround = new Color(0.30f, 0.26f, 0.22f, 1f);
        public float AmbientIntensity = 1f;

        // ---- Fog & atmosphere ----------------------------------------------
        public bool FogEnabled = false;
        public int FogStyle = 2;              // 0 ground fog, 1 distance fog, 2 both
        public Color FogColor = new Color(0.72f, 0.78f, 0.86f, 1f);
        public float FogDensity = 0.55f;      // 0..1
        public float FogDistance = 60f;       // metres until the fog is fully opaque
        public float FogHeight = 12f;         // ground fog ceiling (world Y)
        public float FogHeightFade = 18f;     // softness of the ground fog ceiling

        // ---- Screen shaders (blend layers in front of the camera) ---------
        // Gorilla Tag ships without URP's post-processing shaders, so these are
        // full-screen layers that blend with what is already on screen.
        public bool PostEnabled = true;
        public float Exposure = 0f;           // stops, -3..+1
        public float Vibrance = 30f;          // 0..100: deeper, more saturated color
        public float Contrast = 0f;           // -100 flatter .. +100 punchier
        public Color ColorFilter = Color.white;
        public float Temperature = 0f;        // -100 cool .. +100 warm
        public float Tint = 0f;               // -100 green .. +100 magenta
        public bool SplitToning = false;
        public Color SplitShadows = new Color(0.25f, 0.45f, 0.75f, 1f);
        public Color SplitHighlights = new Color(1f, 0.72f, 0.45f, 1f);
        public float SplitBalance = 0f;       // -100 shadows .. +100 highlights

        // ---- Glow, haze & lens --------------------------------------------
        public bool Haze = false;
        public float HazeAmount = 0.15f;      // 0..1
        public Color HazeColor = new Color(1f, 0.92f, 0.8f, 1f);
        public bool Vignette = false;
        public float VignetteIntensity = 0.35f;
        public Color VignetteColor = Color.black;
        public float FilmGrain = 0f;

        // ---- Weather ------------------------------------------------------
        public bool WeatherEnabled = false;
        public int WeatherType = 0;           // see WorldWeather.Presets
        public float WeatherIntensity = 1f;
        public float WeatherArea = 18f;       // radius around you in metres
        public float WeatherHeight = 18f;     // spawn height above your head
        public float WeatherSpeed = 1f;
        public float WeatherSize = 1f;
        public float WindStrength = 1.5f;
        public float WindAngle = 35f;
        public bool WeatherCollisions = true;
        public int CollisionQuality = 1;      // Low, Balanced, Exact
        public bool Splashes = true;
        public bool CustomWeatherColor = false;
        public Color WeatherColor = new Color(0.75f, 0.82f, 0.95f, 1f);
        public bool HideGameRain = false;
        public bool WeatherSound = true;
        public float WeatherVolume = 0.6f;
        public bool IndoorMuffle = true;

        // ---- Step splashes ------------------------------------------------
        public bool StepSplashes = true;      // droplets fly up where hands hit the ground
        public int SplashWhen = 0;            // 0 every step, 1 only when wet (rain)
        public bool SplashEveryone = true;    // other gorillas' steps splash too
        public float SplashSize = 1f;
        public bool SplashRipples = true;

        // ---- Lightning ------------------------------------------------------
        public bool LightningEnabled = false;
        public float LightningInterval = 9f;
        public float LightningDistance = 80f;
        public float LightningHeight = 140f;
        public float BoltThickness = 0.45f;
        public float Jaggedness = 0.55f;
        public int Branches = 5;
        public float FlashStrength = 1f;
        public Color BoltColor = new Color(0.78f, 0.86f, 1f, 1f);
        public bool Sparks = true;
        public int SparkCount = 18;
        public bool ThunderSound = true;
        public float ThunderVolume = 0.8f;
    }

    /// <summary>
    /// Loads and saves <see cref="WorldFxSettings"/> as one config entry and
    /// debounces writes so dragging a slider does not hit the disk each frame.
    /// </summary>
    internal static class WorldFx
    {
        internal static WorldFxSettings S = new WorldFxSettings();

        /// <summary>Raised after a preset or reset replaces several values at once.</summary>
        internal static event Action Changed;

        private static ConfigEntry<string> _entry;
        private static bool _dirty;
        private static float _saveAt;

        private static readonly FieldInfo[] Fields =
            typeof(WorldFxSettings).GetFields(BindingFlags.Instance | BindingFlags.Public);

        internal static void EnsureLoaded()
        {
            if (_entry != null) return;
            try
            {
                ConfigFile file = Plugin.Instance != null ? Plugin.Instance.Config : null;
                if (file == null) return;
                bool previous = file.SaveOnConfigSet;
                file.SaveOnConfigSet = false;
                _entry = file.Bind("World FX", "State", string.Empty,
                    "Internal: every World FX value (time, fog, post processing, weather, lightning).");
                file.SaveOnConfigSet = previous;
                Deserialize(_entry.Value, S);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("World FX: could not load settings: " + exception.Message);
            }
        }

        /// <summary>Marks a change; the value is written about a second after the last edit.</summary>
        internal static void MarkDirty()
        {
            _saveAt = Time.unscaledTime + 1f;
            if (_dirty) return;
            _dirty = true;
            try
            {
                if (Plugin.Instance != null) Plugin.Instance.StartCoroutine(SaveLater());
            }
            catch
            {
                SaveNow();
            }
        }

        private static IEnumerator SaveLater()
        {
            while (_dirty && Time.unscaledTime < _saveAt) yield return null;
            if (_dirty) SaveNow();
        }

        internal static void SaveNow()
        {
            _dirty = false;
            EnsureLoaded();
            if (_entry == null) return;
            try
            {
                _entry.Value = Serialize(S);
                _entry.ConfigFile.Save();
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("World FX: could not save settings: " + exception.Message);
            }
        }

        /// <summary>Replaces every value (used by presets and reset).</summary>
        internal static void Replace(WorldFxSettings next)
        {
            if (next == null) return;
            S = next;
            MarkDirty();
            Changed?.Invoke();
        }

        internal static string Serialize(WorldFxSettings settings)
        {
            var builder = new StringBuilder();
            foreach (FieldInfo field in Fields)
            {
                object value = field.GetValue(settings);
                string text;
                if (value is bool flag) text = flag ? "1" : "0";
                else if (value is int number) text = number.ToString(CultureInfo.InvariantCulture);
                else if (value is float amount) text = amount.ToString("R", CultureInfo.InvariantCulture);
                else if (value is Color color) text = "#" + ColorUtility.ToHtmlStringRGBA(color);
                else continue;

                if (builder.Length > 0) builder.Append(';');
                builder.Append(field.Name).Append('=').Append(text);
            }
            return builder.ToString();
        }

        internal static void Deserialize(string data, WorldFxSettings settings)
        {
            if (string.IsNullOrEmpty(data) || settings == null) return;

            var lookup = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
            foreach (FieldInfo field in Fields) lookup[field.Name] = field;

            foreach (string pair in data.Split(';'))
            {
                int split = pair.IndexOf('=');
                if (split <= 0) continue;
                FieldInfo field;
                if (!lookup.TryGetValue(pair.Substring(0, split), out field)) continue;
                string text = pair.Substring(split + 1);

                try
                {
                    if (field.FieldType == typeof(bool))
                    {
                        field.SetValue(settings, text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                    else if (field.FieldType == typeof(int))
                    {
                        int number;
                        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                            field.SetValue(settings, number);
                    }
                    else if (field.FieldType == typeof(float))
                    {
                        float amount;
                        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out amount) &&
                            !float.IsNaN(amount) && !float.IsInfinity(amount))
                            field.SetValue(settings, amount);
                    }
                    else if (field.FieldType == typeof(Color))
                    {
                        Color color;
                        if (ColorUtility.TryParseHtmlString(text, out color)) field.SetValue(settings, color);
                    }
                }
                catch
                {
                    // A damaged value keeps its default.
                }
            }
        }
    }
}
