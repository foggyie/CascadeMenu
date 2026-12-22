using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Frosted glass like a Windows window: a blurred copy of the game behind
    /// the ImGui window. The finished game picture is copied right after the
    /// cameras render (before the menu is drawn on top, so the menu never
    /// blurs itself), then blurred on the GPU by halving it a few times and
    /// scaling it back up. Also blurs the background image by any amount.
    /// </summary>
    internal static class ImGuiGlass
    {
        private static bool _hooked;
        private static int _wantedFrame = -100;
        private static float _strength = 0.6f;
        private static CommandBuffer _commands;
        private static RenderTexture _grab;
        private static readonly List<RenderTexture> Chain = new List<RenderTexture>();
        private static RenderTexture _result;
        private static bool _ready;

        /// <summary>
        /// Call every frame the window shows glass. Returns the blurred game
        /// (from the frame just drawn) or null until the first copy is ready.
        /// </summary>
        internal static Texture Screen(float strength)
        {
            _strength = Mathf.Clamp01(strength);
            _wantedFrame = Time.frameCount;
            if (!_hooked)
            {
                RenderPipelineManager.endContextRendering += OnRendered;
                _hooked = true;
            }
            return _ready ? _result : null;
        }

        private static void OnRendered(ScriptableRenderContext context, List<Camera> cameras)
        {
            // Nobody showed glass for a moment: stop copying and free the memory.
            if (Time.frameCount - _wantedFrame > 3)
            {
                RenderPipelineManager.endContextRendering -= OnRendered;
                _hooked = false;
                _ready = false;
                ReleaseAll();
                return;
            }

            // Only the frame that goes to your monitor (not mirror or camera mods).
            bool screen = false;
            for (int i = 0; i < cameras.Count; i++)
            {
                Camera camera = cameras[i];
                if (camera != null && camera.targetTexture == null && camera.cameraType == CameraType.Game) { screen = true; break; }
            }
            if (!screen) return;

            int w = Mathf.Max(16, UnityEngine.Screen.width / 2);
            int h = Mathf.Max(16, UnityEngine.Screen.height / 2);
            Ensure(ref _grab, w, h, "Nonsense Glass Grab");
            if (_commands == null) _commands = new CommandBuffer { name = "Nonsense Glass" };
            _commands.Clear();
            _commands.Blit(BuiltinRenderTextureType.CameraTarget, _grab);
            _result = BlurInto(_commands, _grab, w, h, Levels(_strength));
            context.ExecuteCommandBuffer(_commands);
            context.Submit();
            _ready = true;
        }

        private static int Levels(float strength)
        {
            return Mathf.Clamp(Mathf.RoundToInt(strength * 5f), 0, 5);
        }

        /// <summary>Halve the picture <paramref name="levels"/> times, then scale back up for a smooth blur.</summary>
        private static RenderTexture BlurInto(CommandBuffer commands, RenderTexture source, int w, int h, int levels)
        {
            if (levels <= 0) return source;
            RenderTexture current = source;
            for (int i = 0; i < levels; i++)
            {
                RenderTexture next = ChainAt(i, Mathf.Max(8, w >> (i + 1)), Mathf.Max(8, h >> (i + 1)));
                commands.Blit(current, next);
                current = next;
            }
            for (int i = levels - 2; i >= 0; i--)
            {
                RenderTexture next = Chain[i];
                commands.Blit(current, next);
                current = next;
            }
            return current;
        }

        private static RenderTexture ChainAt(int index, int w, int h)
        {
            while (Chain.Count <= index) Chain.Add(null);
            RenderTexture rt = Chain[index];
            Ensure(ref rt, w, h, "Nonsense Glass Blur " + index);
            Chain[index] = rt;
            return rt;
        }

        private static void Ensure(ref RenderTexture rt, int w, int h, string name)
        {
            if (rt != null && rt.width == w && rt.height == h && rt.IsCreated()) return;
            if (rt != null)
            {
                rt.Release();
                Object.Destroy(rt);
            }
            rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32)
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false
            };
            rt.Create();
        }

        private static void ReleaseAll()
        {
            if (_grab != null) { _grab.Release(); Object.Destroy(_grab); _grab = null; }
            for (int i = 0; i < Chain.Count; i++)
            {
                if (Chain[i] != null) { Chain[i].Release(); Object.Destroy(Chain[i]); }
            }
            Chain.Clear();
            _result = null;
        }

        // -----------------------------------------------------------------
        // Background image frost (0 = sharp ... 1 = heavily frosted)
        // -----------------------------------------------------------------
        private static Texture _imageSource;
        private static int _imageLevels = -1;
        private static RenderTexture _imageBase;
        private static readonly List<RenderTexture> ImageChain = new List<RenderTexture>();
        private static RenderTexture _imageResult;

        internal static Texture FrostImage(Texture image, float amount)
        {
            if (image == null) return null;
            int levels = amount <= 0.01f ? 0 : 1 + Mathf.Clamp(Mathf.RoundToInt(amount * 5f), 0, 5);
            if (levels == 0) return image;
            if (image == _imageSource && levels == _imageLevels && _imageResult != null && _imageResult.IsCreated()) return _imageResult;

            _imageSource = image;
            _imageLevels = levels;
            float fit = Mathf.Min(1f, 1024f / Mathf.Max(image.width, image.height));
            int w = Mathf.Max(16, Mathf.RoundToInt(image.width * fit));
            int h = Mathf.Max(16, Mathf.RoundToInt(image.height * fit));
            Ensure(ref _imageBase, w, h, "Nonsense Image Frost");
            Graphics.Blit(image, _imageBase);
            RenderTexture current = _imageBase;
            for (int i = 0; i < levels; i++)
            {
                while (ImageChain.Count <= i) ImageChain.Add(null);
                RenderTexture next = ImageChain[i];
                Ensure(ref next, Mathf.Max(8, w >> (i + 1)), Mathf.Max(8, h >> (i + 1)), "Nonsense Image Frost " + i);
                ImageChain[i] = next;
                Graphics.Blit(current, next);
                current = next;
            }
            for (int i = levels - 2; i >= 0; i--)
            {
                Graphics.Blit(current, ImageChain[i]);
                current = ImageChain[i];
            }
            if (current != _imageBase) Graphics.Blit(current, _imageBase); // back to full size: smoothest
            _imageResult = _imageBase;
            return _imageResult;
        }
    }
}
