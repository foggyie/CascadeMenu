using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// A blurred copy of the scene for frosted glass (menu panels, HUDs and the
    /// Glass chams look), shared as the global texture _NonsenseGlassTex.
    /// Runs only while something asked for it in the last couple of seconds
    /// (<see cref="Request"/>), so it costs nothing otherwise.
    /// Each camera gets its own copy, made before transparent things draw, so
    /// glass in the world shows what's behind it in the same frame; screen
    /// menus (drawn after the cameras) use the last camera's copy.
    /// </summary>
    internal static class GlassBackdrop
    {
        private static readonly GlassPass Pass = new GlassPass();
        private static bool _hooked;
        private static float _wantedUntil = -1f;
        private static bool _failedNotice;

        internal static readonly int IdTex = Shader.PropertyToID("_NonsenseGlassTex");
        internal static readonly int IdReady = Shader.PropertyToID("_NonsenseGlassReady");
        internal static readonly int IdScreen = Shader.PropertyToID("_NonsenseGlassScreen");

        /// <summary>True when the copy is being made (glass shows the blurred scene, not just a tint).</summary>
        internal static bool Live { get { return _hooked && Pass.Failure == null && Pass.Ready; } }

        /// <summary>Call every frame something shows glass.</summary>
        internal static void Request()
        {
            _wantedUntil = Time.unscaledTime + 2f;
            if (_hooked) return;
            if (!Pass.Init()) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            _hooked = true;
        }

        private static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            try
            {
                if (Time.unscaledTime > _wantedUntil)
                {
                    Stop();
                    return;
                }
                if (Pass.Failure != null)
                {
                    if (!_failedNotice) { _failedNotice = true; Plugin.Log?.LogWarning("[Glass] Stopped: " + Pass.Failure); }
                    Stop();
                    return;
                }
                if (camera == null || camera.cameraType != CameraType.Game || camera.targetTexture != null) return;
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                if (data == null || data.renderType != CameraRenderType.Base) return;
                ScriptableRenderer renderer = data.scriptableRenderer;
                if (renderer == null) return;
                Pass.Camera = camera;
                renderer.EnqueuePass(Pass);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogError("[Glass] " + e);
                Stop();
            }
        }

        private static void Stop()
        {
            if (!_hooked) return;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            _hooked = false;
            Shader.SetGlobalFloat(IdReady, 0f);
            Pass.Release();
        }
    }

    /// <summary>Scene color → quarter size → two Gaussian passes → the camera's glass texture.</summary>
    internal sealed class GlassPass : ScriptableRenderPass
    {
        private const string StereoKeyword = "NONSENSE_XR";
        private static readonly int IdTexel = Shader.PropertyToID("_SourceTexel");

        private Material _down, _blurH1, _blurV1, _blurH2, _blurV2;
        private bool _stereo;
        internal Camera Camera;
        internal string Failure;

        private sealed class Target
        {
            public RTHandle Handle;
            public int Width, Height;
            public bool Array;
            public GraphicsFormat Format;
        }

        private readonly Dictionary<int, Target> _targets = new Dictionary<int, Target>();

        private sealed class BlitData
        {
            public TextureHandle Source;
            public Material Material;
            public int Pass;
            public bool Publish;
            public Vector4 Screen;
        }

        internal GlassPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
        }

        internal bool Ready { get { return _down != null; } }

        internal bool Init()
        {
            if (_down != null) return true;
            Shader shader = PostShaders.Find("Hidden/Nonsense/GlassBlur");
            if (shader == null) return false;
            _down = Make(shader);
            _blurH1 = Make(shader);
            _blurV1 = Make(shader);
            _blurH2 = Make(shader);
            _blurV2 = Make(shader);
            Failure = null;
            return true;
        }

        private static Material Make(Shader shader)
        {
            return new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        private void SetStereo(bool on)
        {
            if (on == _stereo) return;
            _stereo = on;
            foreach (Material m in new[] { _down, _blurH1, _blurV1, _blurH2, _blurV2 })
            {
                if (m == null) continue;
                if (on) m.EnableKeyword(StereoKeyword); else m.DisableKeyword(StereoKeyword);
            }
        }

        internal void Release()
        {
            foreach (KeyValuePair<int, Target> kv in _targets)
                if (kv.Value.Handle != null) kv.Value.Handle.Release();
            _targets.Clear();
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_down == null || Failure != null) return;
            try
            {
                Record(renderGraph, frameData);
            }
            catch (Exception e)
            {
                // A half-built render graph can take the game down: stop instead.
                Failure = e.GetType().Name + ": " + e.Message;
                Plugin.Always?.LogError("[Glass] Stopped to protect the game: " + e);
            }
        }

        private void Record(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            UniversalCameraData camera = frameData.Get<UniversalCameraData>();
            if (resources.isActiveTargetBackBuffer) return;
            TextureHandle source = resources.activeColorTexture;
            if (!source.IsValid()) return;

            bool xr = camera.xr != null && camera.xr.enabled && camera.xr.singlePassEnabled;
            SetStereo(xr);

            TextureDesc full = renderGraph.GetTextureDesc(source);
            int w = Mathf.Max(1, full.width / 4);
            int h = Mathf.Max(1, full.height / 4);

            TextureDesc d = full;
            d.width = w;
            d.height = h;
            d.sizeMode = TextureSizeMode.Explicit;
            d.clearBuffer = false;
            d.msaaSamples = MSAASamples.None;
            d.bindTextureMS = false;
            d.filterMode = FilterMode.Bilinear;
            d.wrapMode = TextureWrapMode.Clamp;
            d.name = "NonsenseGlassA";
            TextureHandle a = renderGraph.CreateTexture(d);
            d.name = "NonsenseGlassB";
            TextureHandle b = renderGraph.CreateTexture(d);

            Target target = TargetFor(Camera, w, h, xr, full.format);
            TextureHandle output = renderGraph.ImportTexture(target.Handle);

            var srcTexel = new Vector4(1f / Mathf.Max(1, full.width), 1f / Mathf.Max(1, full.height), full.width, full.height);
            var smallTexel = new Vector4(1f / w, 1f / h, w, h);
            _down.SetVector(IdTexel, srcTexel);
            _blurH1.SetVector(IdTexel, smallTexel);
            _blurV1.SetVector(IdTexel, smallTexel);
            _blurH2.SetVector(IdTexel, smallTexel * 2f);
            _blurV2.SetVector(IdTexel, smallTexel * 2f);

            var screen = new Vector4(full.width, full.height, 1f / Mathf.Max(1, full.width), 1f / Mathf.Max(1, full.height));
            Blit(renderGraph, "Nonsense Glass Down", source, a, _down, 0, false, screen, -1);
            Blit(renderGraph, "Nonsense Glass Blur H", a, b, _blurH1, 1, false, screen, -1);
            Blit(renderGraph, "Nonsense Glass Blur V", b, a, _blurV1, 2, false, screen, -1);
            Blit(renderGraph, "Nonsense Glass Blur H2", a, b, _blurH2, 1, false, screen, -1);
            Blit(renderGraph, "Nonsense Glass Blur V2", b, output, _blurV2, 2, true, screen, GlassBackdrop.IdTex);
        }

        private Target TargetFor(Camera cam, int w, int h, bool array, GraphicsFormat format)
        {
            int key = cam != null ? cam.GetInstanceID() : 0;
            Target t;
            if (_targets.TryGetValue(key, out t) && t.Handle != null && t.Width == w && t.Height == h && t.Array == array && t.Format == format)
                return t;
            if (t != null && t.Handle != null) t.Handle.Release();
            t = new Target { Width = w, Height = h, Array = array, Format = format };
            t.Handle = RTHandles.Alloc(w, h, array ? 2 : 1, DepthBits.None, format, FilterMode.Bilinear, TextureWrapMode.Clamp,
                array ? TextureDimension.Tex2DArray : TextureDimension.Tex2D, name: "NonsenseGlass_" + key);
            _targets[key] = t;
            return t;
        }

        private static void Blit(RenderGraph renderGraph, string name, TextureHandle source, TextureHandle destination,
            Material material, int pass, bool publish, Vector4 screen, int globalId)
        {
            using (var builder = renderGraph.AddRasterRenderPass<BlitData>(name, out BlitData data))
            {
                data.Source = source;
                data.Material = material;
                data.Pass = pass;
                data.Publish = publish;
                data.Screen = screen;
                builder.UseTexture(source, AccessFlags.Read);
                builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
                if (publish)
                {
                    // The finished copy becomes _NonsenseGlassTex for everything drawn after it.
                    builder.AllowGlobalStateModification(true);
                    builder.SetGlobalTextureAfterPass(destination, globalId);
                }
                builder.SetRenderFunc((BlitData p, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, p.Source, new Vector4(1f, 1f, 0f, 0f), p.Material, p.Pass);
                    if (p.Publish)
                    {
                        context.cmd.SetGlobalFloat(GlassBackdrop.IdReady, 1f);
                        context.cmd.SetGlobalVector(GlassBackdrop.IdScreen, p.Screen);
                    }
                });
            }
        }
    }

    /// <summary>Materials for the frosted-glass UI look (menu panels and HUDs).</summary>
    internal static class GlassUI
    {
        private static Material _world, _overlay;
        private static bool _stereo;

        /// <summary>The glass material for a canvas, or null when the shader isn't available.</summary>
        internal static Material For(Canvas canvas)
        {
            bool overlay = canvas != null && canvas.renderMode == RenderMode.ScreenSpaceOverlay;
            Shader shader = PostShaders.Find("Nonsense/UI/Glass");
            if (shader == null) return null;
            if (_world == null)
            {
                _world = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = "NonsenseGlassWorld" };
                _overlay = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = "NonsenseGlassOverlay" };
                _overlay.SetFloat("_Overlay", 1f);
            }
            Material m = overlay ? _overlay : _world;
            GlassBackdrop.Request();
            SyncStereo();
            return m;
        }

        /// <summary>Glass tint (dark, light or accent) and how much of it shows over the blur.</summary>
        internal static void Tint(Color tint, float amount)
        {
            foreach (Material m in new[] { _world, _overlay })
            {
                if (m == null) continue;
                m.SetColor("_GlassTint", tint);
                m.SetFloat("_TintAmount", Mathf.Clamp01(amount));
            }
        }

        /// <summary>Call each frame glass is shown (keeps the blur running and VR in step).</summary>
        internal static void Tick()
        {
            if (_world == null) return;
            GlassBackdrop.Request();
            SyncStereo();
        }

        private static void SyncStereo()
        {
            bool xr = UnityEngine.XR.XRSettings.isDeviceActive && UnityEngine.XR.XRSettings.stereoRenderingMode != UnityEngine.XR.XRSettings.StereoRenderingMode.MultiPass;
            if (xr == _stereo) return;
            _stereo = xr;
            if (_world != null) { if (xr) _world.EnableKeyword("NONSENSE_XR"); else _world.DisableKeyword("NONSENSE_XR"); }
        }
    }
}

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// Player Chams looks from the shader bundle: 1 chrome, 2 glass, 3 glow
    /// outline, 4 hologram, 5 wireframe (0 = the old flat color, made elsewhere).
    /// </summary>
    internal static class ChamsLooks
    {
        private static readonly string[] Shaders =
        {
            null, "Nonsense/Chams/Reflect", "Nonsense/Chams/Glass", "Nonsense/Chams/Fresnel", "Nonsense/Chams/Hologram", "Nonsense/Chams/Wireframe"
        };

        private static readonly HashSet<Material> Made = new HashSet<Material>();

        internal static bool Available { get { return PostShaders.Find("Nonsense/Chams/Reflect") != null; } }

        internal static bool Owns(Material m)
        {
            if (m == null) return false;
            Made.RemoveWhere(x => x == null);
            return Made.Contains(m);
        }

        /// <summary>A new material for one player, or null for the flat look / no bundle.</summary>
        internal static Material Create(int look, Color color, bool throughWalls)
        {
            if (look <= 0 || look >= Shaders.Length) return null;
            Shader shader = PostShaders.Find(Shaders[look]);
            if (shader == null) return null;
            var m = new Material(shader) { hideFlags = HideFlags.DontSave, name = "NonsenseChams_" + look };
            m.renderQueue = 3500;
            m.SetFloat("_ZTest", (float)(throughWalls ? CompareFunction.Always : CompareFunction.LessEqual));
            bool xr = UnityEngine.XR.XRSettings.isDeviceActive;
            if (xr) m.EnableKeyword("NONSENSE_XR");
            if (look == 2) GlassBackdrop.Request();
            SetColor(m, look, color);
            Made.Add(m);
            return m;
        }

        /// <summary>Player color in; each look picks how to use it. Alpha = the opacity slider.</summary>
        internal static void SetColor(Material m, int look, Color color)
        {
            if (m == null) return;
            float a = Mathf.Clamp01(color.a);
            Color solid = new Color(color.r, color.g, color.b, 1f);
            switch (look)
            {
                case 1: // chrome: mostly mirror, a touch of the player's color
                    m.SetColor("_Color", new Color(Mathf.Lerp(1f, color.r, 0.45f), Mathf.Lerp(1f, color.g, 0.45f), Mathf.Lerp(1f, color.b, 0.45f), Mathf.Lerp(0.6f, 1f, a)));
                    m.SetColor("_Color2", solid);
                    break;
                case 2: // glass: tinted by the player color
                    GlassBackdrop.Request();
                    m.SetColor("_Color", new Color(Mathf.Lerp(1f, color.r, 0.6f), Mathf.Lerp(1f, color.g, 0.6f), Mathf.Lerp(1f, color.b, 0.6f), Mathf.Lerp(0.7f, 1f, a)));
                    m.SetColor("_Color2", Color.white);
                    break;
                default: // glow, hologram, wireframe: the color itself
                    m.SetColor("_Color", new Color(color.r, color.g, color.b, Mathf.Lerp(0.5f, 1f, a)));
                    m.SetColor("_Color2", solid * 0.8f);
                    break;
            }
        }
    }
}
