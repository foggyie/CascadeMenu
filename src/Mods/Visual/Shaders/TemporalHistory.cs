using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// Frame-to-frame memory for temporal accumulation: per camera, two textures
    /// per effect (read last frame's, write this frame's, swap) and the camera
    /// matrices of this and the previous frame (per eye) for reprojection.
    /// </summary>
    internal sealed class TemporalHistory
    {
        internal const int Trace = 0, Reflect = 1, Clouds = 2;

        private sealed class Slot
        {
            public RTHandle A, B;
            public bool Flip;
            public int LastFrame = -10;
            public int Width, Height, Slices;
            public TextureDimension Dimension;
        }

        private sealed class CameraState
        {
            public readonly Slot[] Slots = { new Slot(), new Slot(), new Slot() };
            public readonly Matrix4x4[] Prev = new Matrix4x4[2];
            public readonly Matrix4x4[] Cur = new Matrix4x4[2];
            public int MatrixFrame = -10;
            public bool HasPrev;
            public int LastUsed;
        }

        private readonly Dictionary<int, CameraState> _cameras = new Dictionary<int, CameraState>();
        private CameraState _current;

        /// <summary>Picks the camera's history and steps its matrices once per frame.</summary>
        internal void Begin(UniversalCameraData camera, bool stereo)
        {
            int key = camera.camera != null ? camera.camera.GetInstanceID() : 0;
            CameraState state;
            if (!_cameras.TryGetValue(key, out state))
            {
                state = new CameraState();
                _cameras[key] = state;
            }
            _current = state;
            state.LastUsed = Time.frameCount;

            if (state.MatrixFrame == Time.frameCount) return;
            bool continuous = state.MatrixFrame == Time.frameCount - 1;
            int views = stereo ? 2 : 1;
            for (int i = 0; i < 2; i++)
            {
                state.Prev[i] = state.Cur[i];
                int view = Mathf.Min(i, views - 1);
                // Same as UNITY_MATRIX_VP while rendering into URP's intermediate textures.
                // (Not camera.GetGPUProjectionMatrix: it reads cameraColorTargetHandle, which
                // throws inside render-graph recording and corrupted the graph -> crash.)
                state.Cur[i] = GL.GetGPUProjectionMatrix(camera.GetProjectionMatrix(view), true) * camera.GetViewMatrix(view);
            }
            state.HasPrev = continuous;
            state.MatrixFrame = Time.frameCount;
            Prune();
        }

        internal Matrix4x4[] PrevMatrices { get { return _current.HasPrev ? _current.Prev : _current.Cur; } }
        internal Matrix4x4[] CurMatrices { get { return _current.Cur; } }

        /// <summary>
        /// The textures to read (last frame) and write (this frame) for one effect,
        /// and whether the read one is usable (same size, filled last frame).
        /// </summary>
        internal bool Get(RenderGraph renderGraph, int effect, TextureDesc desc,
            out TextureHandle read, out TextureHandle write)
        {
            Slot slot = _current.Slots[effect];
            int slices = Mathf.Max(1, desc.slices);
            bool fits = slot.A != null && slot.Width == desc.width && slot.Height == desc.height &&
                        slot.Slices == slices && slot.Dimension == desc.dimension;
            if (!fits)
            {
                Release(slot);
                slot.A = Alloc(desc, slices, "Nonsense History A" + effect);
                slot.B = Alloc(desc, slices, "Nonsense History B" + effect);
                slot.Width = desc.width;
                slot.Height = desc.height;
                slot.Slices = slices;
                slot.Dimension = desc.dimension;
                slot.LastFrame = -10;
            }

            bool valid = _current.HasPrev && slot.LastFrame == Time.frameCount - 1;
            slot.Flip = !slot.Flip;
            RTHandle readHandle = slot.Flip ? slot.A : slot.B;
            RTHandle writeHandle = slot.Flip ? slot.B : slot.A;
            slot.LastFrame = Time.frameCount;
            read = renderGraph.ImportTexture(readHandle);
            write = renderGraph.ImportTexture(writeHandle);
            return valid;
        }

        private static RTHandle Alloc(TextureDesc desc, int slices, string name)
        {
            var d = new RenderTextureDescriptor(desc.width, desc.height, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
            {
                dimension = desc.dimension,
                volumeDepth = slices,
                msaaSamples = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            return RTHandles.Alloc(d, FilterMode.Bilinear, TextureWrapMode.Clamp, name: name);
        }

        private static void Release(Slot slot)
        {
            if (slot.A != null) slot.A.Release();
            if (slot.B != null) slot.B.Release();
            slot.A = slot.B = null;
        }

        /// <summary>Frees the history of cameras that stopped rendering (menus, portraits, old scenes).</summary>
        private void Prune()
        {
            if (Time.frameCount % 300 != 0) return;
            List<int> dead = null;
            foreach (KeyValuePair<int, CameraState> pair in _cameras)
            {
                if (Time.frameCount - pair.Value.LastUsed < 300) continue;
                if (dead == null) dead = new List<int>();
                dead.Add(pair.Key);
            }
            if (dead == null) return;
            foreach (int key in dead)
            {
                foreach (Slot slot in _cameras[key].Slots) Release(slot);
                _cameras.Remove(key);
            }
        }

        internal void Dispose()
        {
            foreach (CameraState state in _cameras.Values)
            {
                foreach (Slot slot in state.Slots) Release(slot);
            }
            _cameras.Clear();
            _current = null;
        }
    }
}
