using System;
using NonsenseMenu.Mods.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NonsenseMenu.Mods.Visual.World
{
    /// <summary>
    /// Screen shaders that work in Gorilla Tag.
    ///
    /// The game ships without URP's post-processing shaders (no UberPost /
    /// Bloom), so a Volume does nothing. Instead this stacks full-screen quads
    /// just in front of the camera. Each uses a hardware blend mode that
    /// transforms what is already on screen:
    ///
    ///   Curve      multiply then dst*dst  ->  (1-k)*x + k*x^2  (vibrance / contrast)
    ///   Balance    2 * color * x                               (exposure, white balance, filter)
    ///   Highlights color * x        (tints bright areas most)
    ///   Shadows    color + x - color*x  "screen" (tints dark areas most)
    ///   Haze       screen with a soft color                    (glow / atmosphere)
    ///   Flatten    lerp toward mid grey                        (negative contrast)
    ///   Vignette   alpha-blended edge texture
    ///   Grain      alpha-blended animated noise
    ///
    /// Squaring each channel raises saturation as well as contrast, which is
    /// where the "vibrant" look comes from; Balance brightens it back up.
    /// </summary>
    internal sealed class WorldGrade
    {
        private enum Layer
        {
            CurveScale = 0,
            CurveSquare,
            Balance,
            Highlights,
            Shadows,
            Haze,
            Flatten,
            Vignette,
            Grain,
            Count
        }

        private const int QueueBase = 4400;

        private GameObject _root;
        private Camera _camera;
        private Mesh _quad;
        private readonly Material[] _materials = new Material[(int)Layer.Count];
        private readonly MeshRenderer[] _renderers = new MeshRenderer[(int)Layer.Count];
        private Texture2D _vignetteTexture;
        private Texture2D _grainTexture;
        private bool _failed;

        /// <summary>Extra exposure in stops for this frame (lightning flash).</summary>
        internal float FlashStops;

        internal bool Active { get; private set; }
        internal bool Hdr { get; private set; }
        internal int LayerCount { get; private set; }

        internal void Update(WorldFxSettings s)
        {
            bool wanted = (s.PostEnabled || FlashStops > 0.001f) && !_failed;
            Camera camera = wanted ? ModKit.ViewCamera : null;
            if (camera == null)
            {
                Hide();
                return;
            }

            if (_root == null && !Build()) return;
            Attach(camera);
            if (Time.frameCount % 30 == 0) Fit(camera); // FOV / near plane can change

            Hdr = DetectHdr(camera);
            bool grade = s.PostEnabled;
            int used = 0;

            // ---- Curve: vibrance + positive contrast -----------------------
            float vibrance = grade ? Mathf.Clamp01(s.Vibrance / 100f) * 0.7f : 0f;
            float punch = grade ? Mathf.Clamp01(s.Contrast / 100f) * 0.6f : 0f;
            float k = Mathf.Clamp(vibrance + punch, 0f, 0.95f);
            float compensation = 1f;
            if (k > 0.01f)
            {
                // LDR targets clamp shader output to 1, which needs k >= 0.382 for s <= 1.
                if (!Hdr) k = Mathf.Max(k, 0.382f);
                float m = Mathf.Sqrt(k);
                float sq = (1f - k) / m;
                if (!Hdr) sq = Mathf.Min(sq, 1f);
                SetColor(Layer.CurveScale, new Color(m, m, m, 1f));
                SetColor(Layer.CurveSquare, new Color(sq, sq, sq, 1f));
                Show(Layer.CurveScale, true);
                Show(Layer.CurveSquare, true);
                used += 2;

                // The curve darkens mid-tones (0.5 -> 0.5 - k/4); brighten the
                // vibrance share back so the image keeps its overall level.
                float share = (vibrance + punch) > 0f ? vibrance / (vibrance + punch) : 0f;
                compensation = 1f / Mathf.Max(0.3f, 1f - 0.5f * k * share);
            }
            else
            {
                Show(Layer.CurveScale, false);
                Show(Layer.CurveSquare, false);
            }

            // ---- Balance: exposure, white balance, color filter -------------
            float stops = (grade ? s.Exposure : 0f) + FlashStops;
            float gain = Mathf.Pow(2f, stops) * compensation;
            Color balance = grade ? WhiteBalance(s.Temperature, s.Tint) * s.ColorFilter : Color.white;
            Color c = new Color(0.5f * gain * balance.r, 0.5f * gain * balance.g, 0.5f * gain * balance.b, 1f);
            if (!Hdr)
            {
                c.r = Mathf.Min(c.r, 1f);
                c.g = Mathf.Min(c.g, 1f);
                c.b = Mathf.Min(c.b, 1f);
            }
            bool balanceOn = Mathf.Abs(c.r - 0.5f) > 0.002f || Mathf.Abs(c.g - 0.5f) > 0.002f || Mathf.Abs(c.b - 0.5f) > 0.002f;
            SetColor(Layer.Balance, c);
            Show(Layer.Balance, balanceOn);
            if (balanceOn) used++;

            // ---- Split toning -------------------------------------------------
            bool split = grade && s.SplitToning;
            if (split)
            {
                float bal = Mathf.Clamp(s.SplitBalance / 100f, -1f, 1f);
                float high = 0.4f * (0.5f + 0.5f * bal);
                float low = 0.3f * (0.5f - 0.5f * bal);
                SetColor(Layer.Highlights, Color.Lerp(Color.white, s.SplitHighlights, high));
                Color shadow = s.SplitShadows * low;
                shadow.a = 1f;
                SetColor(Layer.Shadows, shadow);
                used += 2;
            }
            Show(Layer.Highlights, split);
            Show(Layer.Shadows, split);

            // ---- Haze -----------------------------------------------------------
            bool haze = grade && s.Haze && s.HazeAmount > 0.001f;
            if (haze)
            {
                Color h = s.HazeColor * (Mathf.Clamp01(s.HazeAmount) * 0.6f);
                h.a = 1f;
                SetColor(Layer.Haze, h);
                used++;
            }
            Show(Layer.Haze, haze);

            // ---- Flatten (negative contrast) ----------------------------------
            bool flatten = grade && s.Contrast < -0.5f;
            if (flatten)
            {
                SetColor(Layer.Flatten, new Color(0.5f, 0.5f, 0.5f, Mathf.Clamp01(-s.Contrast / 100f) * 0.5f));
                used++;
            }
            Show(Layer.Flatten, flatten);

            // ---- Vignette -------------------------------------------------------
            bool vignette = grade && s.Vignette && s.VignetteIntensity > 0.001f;
            if (vignette)
            {
                Color v = s.VignetteColor;
                v.a = Mathf.Clamp01(s.VignetteIntensity);
                SetColor(Layer.Vignette, v);
                used++;
            }
            Show(Layer.Vignette, vignette);

            // ---- Film grain ---------------------------------------------------
            bool grain = grade && s.FilmGrain > 0.001f;
            if (grain)
            {
                SetColor(Layer.Grain, new Color(1f, 1f, 1f, Mathf.Clamp01(s.FilmGrain) * 0.22f));
                Material mat = _materials[(int)Layer.Grain];
                if (mat != null) mat.mainTextureOffset = new Vector2(UnityEngine.Random.value, UnityEngine.Random.value);
                used++;
            }
            Show(Layer.Grain, grain);

            LayerCount = used;
            Active = used > 0;
        }

        internal void Destroy()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            for (int i = 0; i < _materials.Length; i++)
            {
                if (_materials[i] != null) UnityEngine.Object.Destroy(_materials[i]);
                _materials[i] = null;
                _renderers[i] = null;
            }
            if (_quad != null) UnityEngine.Object.Destroy(_quad);
            if (_vignetteTexture != null) UnityEngine.Object.Destroy(_vignetteTexture);
            if (_grainTexture != null) UnityEngine.Object.Destroy(_grainTexture);
            _root = null;
            _camera = null;
            _quad = null;
            _vignetteTexture = null;
            _grainTexture = null;
            Active = false;
            LayerCount = 0;
        }

        private void Hide()
        {
            if (_root != null && _root.activeSelf) _root.SetActive(false);
            Active = false;
            LayerCount = 0;
        }

        // -----------------------------------------------------------------

        private bool Build()
        {
            try
            {
                Shader colored = Shader.Find("Hidden/Internal-Colored");
                Shader sprite = Shader.Find("Sprites/Default");
                if (colored == null || sprite == null)
                {
                    _failed = true;
                    Debug.LogWarning("[Nonsense World FX] Screen shaders unavailable: Internal-Colored or Sprites/Default missing.");
                    return false;
                }

                _quad = BuildQuad();
                _root = new GameObject("NonsenseWorldGrade");

                // dst = what is on screen, src = this layer's color.
                MakeBlend(Layer.CurveScale, colored, BlendMode.DstColor, BlendMode.Zero);        // src * dst
                MakeBlend(Layer.CurveSquare, colored, BlendMode.DstColor, BlendMode.DstColor);   // src*dst + dst*dst
                MakeBlend(Layer.Balance, colored, BlendMode.DstColor, BlendMode.SrcColor);       // 2 * src * dst
                MakeBlend(Layer.Highlights, colored, BlendMode.DstColor, BlendMode.Zero);        // src * dst
                MakeBlend(Layer.Shadows, colored, BlendMode.OneMinusDstColor, BlendMode.One);    // screen
                MakeBlend(Layer.Haze, colored, BlendMode.OneMinusDstColor, BlendMode.One);       // screen
                MakeBlend(Layer.Flatten, colored, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha);

                _vignetteTexture = BuildVignetteTexture();
                _grainTexture = BuildGrainTexture();
                MakeTextured(Layer.Vignette, sprite, _vignetteTexture, Vector2.one);
                MakeTextured(Layer.Grain, sprite, _grainTexture, new Vector2(7f, 7f));
                return true;
            }
            catch (Exception exception)
            {
                _failed = true;
                Debug.LogWarning("[Nonsense World FX] Screen shader setup failed: " + exception);
                Destroy();
                return false;
            }
        }

        private void MakeBlend(Layer layer, Shader shader, BlendMode src, BlendMode dst)
        {
            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            mat.SetInt("_SrcBlend", (int)src);
            mat.SetInt("_DstBlend", (int)dst);
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_ZTest", (int)CompareFunction.Always);
            mat.SetInt("_Cull", (int)CullMode.Off);
            Finish(layer, mat);
        }

        private void MakeTextured(Layer layer, Shader shader, Texture2D texture, Vector2 tiling)
        {
            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            mat.mainTexture = texture;
            mat.mainTextureScale = tiling;
            Finish(layer, mat);
        }

        private void Finish(Layer layer, Material mat)
        {
            mat.renderQueue = QueueBase + (int)layer;
            _materials[(int)layer] = mat;

            var go = new GameObject("Grade_" + layer);
            go.transform.SetParent(_root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _quad;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.allowOcclusionWhenDynamic = false;
            renderer.enabled = false;
            _renderers[(int)layer] = renderer;
        }

        private void Attach(Camera camera)
        {
            if (!_root.activeSelf) _root.SetActive(true);
            if (_camera == camera && _root.transform.parent == camera.transform) return;

            _camera = camera;
            Transform t = _root.transform;
            t.SetParent(camera.transform, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            _root.layer = 0;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].gameObject.layer = 0;
            }
            Fit(camera);
        }

        /// <summary>
        /// Blend layers just need to cover everything, so they are huge. The
        /// vignette and grain must match the visible view, so they are sized
        /// from the camera's field of view (slightly oversized for both eyes).
        /// </summary>
        private void Fit(Camera camera)
        {
            float z = Mathf.Max(camera.nearClipPlane * 1.6f, 0.012f);
            float height = 2f * z * Mathf.Tan(Mathf.Clamp(camera.fieldOfView, 30f, 170f) * 0.5f * Mathf.Deg2Rad) * 1.15f;
            float width = height * Mathf.Max(0.5f, camera.aspect) * 1.1f;

            for (int i = 0; i < _renderers.Length; i++)
            {
                MeshRenderer renderer = _renderers[i];
                if (renderer == null) continue;
                Transform layer = renderer.transform;
                bool textured = i == (int)Layer.Vignette || i == (int)Layer.Grain;
                layer.localPosition = new Vector3(0f, 0f, z);
                layer.localRotation = Quaternion.identity;
                layer.localScale = textured ? new Vector3(width, height, 1f) : Vector3.one * (z * 60f);
            }
        }

        private void SetColor(Layer layer, Color color)
        {
            Material mat = _materials[(int)layer];
            if (mat != null) mat.color = color;
        }

        private void Show(Layer layer, bool on)
        {
            MeshRenderer renderer = _renderers[(int)layer];
            if (renderer != null && renderer.enabled != on) renderer.enabled = on;
        }

        private static bool DetectHdr(Camera camera)
        {
            try
            {
                var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                return camera.allowHDR && asset != null && asset.supportsHDR;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Warm/cool and green/magenta multipliers, normalized so brightness stays put.</summary>
        private static Color WhiteBalance(float temperature, float tint)
        {
            float t = Mathf.Clamp(temperature / 100f, -1f, 1f);
            float g = Mathf.Clamp(tint / 100f, -1f, 1f);
            float r = 1f + 0.22f * t + 0.08f * g;
            float gr = 1f + 0.02f * t - 0.16f * g;
            float b = 1f - 0.26f * t + 0.08f * g;
            float luma = r * 0.2126f + gr * 0.7152f + b * 0.0722f;
            return new Color(r / luma, gr / luma, b / luma, 1f);
        }

        // -----------------------------------------------------------------
        // Procedural assets
        // -----------------------------------------------------------------

        /// <summary>A quad with explicit white vertex colors (Internal-Colored multiplies by them).</summary>
        private static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "NonsenseGradeQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            // Never frustum-culled: the quad sits at the near plane.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            return mesh;
        }

        /// <summary>White with alpha rising toward the edges; the material color tints it.</summary>
        private static Texture2D BuildVignetteTexture()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "NonsenseGradeVignette",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // The quad matches the view, so 0 = centre and 1 = edge midpoints.
                    float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                    float dy = ((y + 0.5f) / size - 0.5f) * 2f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.3f, d));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Texture2D BuildGrainTexture()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "NonsenseGradeGrain",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            var random = new System.Random(99);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte v = (byte)random.Next(0, 256);
                byte a = (byte)Mathf.Abs(v - 128);
                pixels[i] = new Color32(v, v, v, (byte)(a * 2));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
