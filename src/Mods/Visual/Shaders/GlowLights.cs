using UnityEngine;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// The lamps the light-glow effect shines from: every point and spot light
    /// in the loaded maps, including the game's own GameLights (which keep their
    /// Light component switched off and light the map through their own system).
    /// The list is refreshed every couple of seconds; each frame the nearest
    /// ones are handed to the shader.
    /// </summary>
    internal sealed class GlowLights
    {
        internal const int Max = 16;
        private const float ScanEvery = 5f;   // a whole-scene search; rarer = fewer VR hitches

        internal readonly Vector4[] Positions = new Vector4[Max];
        internal readonly Vector4[] Colors = new Vector4[Max];

        private Light[] _lights = new Light[0];
        private bool[] _gameLight = new bool[0];
        private float _nextScan;
        private int _frame = -1;
        private int _count;

        private readonly Light[] _best = new Light[Max];
        private readonly float[] _bestDist = new float[Max];

        /// <summary>Fills <see cref="Positions"/> / <see cref="Colors"/> with the nearest lamps; returns how many.</summary>
        internal int Collect(Vector3 eye, float maxDistance)
        {
            if (_frame == Time.frameCount) return _count;
            _frame = Time.frameCount;
            if (Time.unscaledTime >= _nextScan) Scan();

            int found = 0;
            float maxSq = maxDistance * maxDistance;
            for (int i = 0; i < _lights.Length; i++)
            {
                Light light = _lights[i];
                if (light == null) continue;
                if (light.type != LightType.Point && light.type != LightType.Spot) continue;
                if (!light.gameObject.activeInHierarchy) continue;
                if (!light.enabled && !_gameLight[i]) continue;
                float d = (light.transform.position - eye).sqrMagnitude;
                if (d > maxSq) continue;

                // Keep the nearest Max, sorted (insertion).
                int at = found < Max ? found : Max;
                while (at > 0 && _bestDist[at - 1] > d) at--;
                if (at >= Max) continue;
                int last = found < Max ? found : Max - 1;
                for (int k = last; k > at; k--)
                {
                    _best[k] = _best[k - 1];
                    _bestDist[k] = _bestDist[k - 1];
                }
                _best[at] = light;
                _bestDist[at] = d;
                if (found < Max) found++;
            }

            _count = 0;
            for (int i = 0; i < found; i++)
            {
                Light light = _best[i];
                Color c = light.color.linear * Mathf.Clamp(light.intensity, 0f, 8f);
                if (light.type == LightType.Spot) c *= 0.6f;
                if (Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < 0.02f) continue;
                Vector3 p = light.transform.position;
                float reach = Mathf.Clamp(light.range, 1.5f, 18f);
                Positions[_count] = new Vector4(p.x, p.y, p.z, reach);
                Colors[_count] = new Vector4(c.r, c.g, c.b, 1f);
                _count++;
            }
            for (int i = 0; i < Max; i++) _best[i] = null;
            return _count;
        }

        private void Scan()
        {
            _nextScan = Time.unscaledTime + ScanEvery;
            Light[] all = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var keep = new System.Collections.Generic.List<Light>(all.Length);
            var game = new System.Collections.Generic.List<bool>(all.Length);
            foreach (Light light in all)
            {
                if (light == null || light.type == LightType.Directional) continue;
                GameLight gl = light.GetComponent<GameLight>();
                if (gl != null && gl.negativeLight) continue;   // the game's "darkness" lights
                keep.Add(light);
                game.Add(gl != null && gl.isActiveAndEnabled);
            }
            _lights = keep.ToArray();
            _gameLight = game.ToArray();
        }
    }

    /// <summary>
    /// How wet the world is (0..1). It soaks in over ~12 s while it rains (World
    /// FX rain or the game's own rain) and dries over ~75 s after. The Wetness
    /// slider sets a minimum, so you can have wet streets without rain.
    /// </summary>
    internal static class WetState
    {
        private static float _auto;
        private static int _frame = -1;
        private static float _nextCheck;
        private static bool _raining;

        internal static bool Raining { get { return _raining; } }

        internal static float Get(PostLook look)
        {
            float auto = Auto();
            return Mathf.Clamp01(Mathf.Max(look.Wetness, look.WetInRain ? auto : 0f));
        }

        /// <summary>Wetness from rain alone (0..1), updated once per frame whoever asks.</summary>
        internal static float Auto()
        {
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.2f);
                if (Time.unscaledTime >= _nextCheck)
                {
                    _nextCheck = Time.unscaledTime + 0.5f;
                    _raining = IsRaining();
                }
                _auto = Mathf.MoveTowards(_auto, _raining ? 1f : 0f, dt * (_raining ? 1f / 12f : 1f / 75f));
            }
            return _auto;
        }

        private static bool IsRaining()
        {
            try
            {
                World.WorldFxSettings s = World.WorldFx.S;
                if (World.WorldFxMod.IsOn && s.WeatherEnabled && World.WorldWeather.IsRainy(s.WeatherType) && s.WeatherIntensity > 0.05f)
                    return true;

                BetterDayNightManager m = BetterDayNightManager.instance;
                if (m == null) return false;
                if (m.overrideWeather) return m.overrideWeatherType == BetterDayNightManager.WeatherType.Raining;
                BetterDayNightManager.WeatherType[] cycle = m.weatherCycle;
                int i = m.currentWeatherIndex;
                return cycle != null && i >= 0 && i < cycle.Length && cycle[i] == BetterDayNightManager.WeatherType.Raining;
            }
            catch
            {
                return false;
            }
        }
    }
}
