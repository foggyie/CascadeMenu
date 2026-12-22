using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ImGuiNET;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Draws Dear ImGui's output into a RenderTexture.
    ///
    /// Every frame the draw lists are packed into one dynamic Mesh (one
    /// sub-mesh per ImGui draw command) and rendered by a CommandBuffer that is
    /// executed immediately, so it works the same under URP and in VR.
    ///
    /// Clipping uses the UI/Default shader's _ClipRect (UNITY_UI_CLIP_RECT),
    /// which compares in mesh space. That sidesteps scissor-rect orientation
    /// differences between graphics APIs entirely. Whether the resulting
    /// texture is upside down is measured once (see <see cref="DetectFlip"/>).
    /// </summary>
    internal sealed class ImGuiRenderer : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public Vector3 Position;
            public Color Color;
            public Vector2 Uv;
        }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        };

        private const MeshUpdateFlags NoChecks =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int ClipRect = Shader.PropertyToID("_ClipRect");

        private readonly Material _material;
        private readonly Mesh _mesh;
        private readonly CommandBuffer _commands = new CommandBuffer { name = "Nonsense ImGui" };
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private readonly Dictionary<IntPtr, Texture> _textures = new Dictionary<IntPtr, Texture>();
        private readonly float[] _toLinear = new float[256];

        private Texture2D _font;
        private Vertex[] _vertices = new Vertex[4096];
        private int[] _indices = new int[8192];
        private readonly List<DrawItem> _draws = new List<DrawItem>(64);

        private struct DrawItem
        {
            public int IndexStart;
            public int IndexCount;
            public Vector4 Clip;
            public IntPtr Texture;
        }

        /// <summary>The output texture (null until the first <see cref="Render"/>).</summary>
        internal RenderTexture Target { get; private set; }

        /// <summary>True when ImGui's top row ended up at the texture's bottom.</summary>
        internal bool Flipped { get; private set; }

        internal bool Ok { get; private set; }

        internal ImGuiRenderer()
        {
            Shader shader = Shader.Find("UI/Default");
            if (shader == null)
            {
                Plugin.Log?.LogError("Dear ImGui: UI/Default shader not found.");
                return;
            }

            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = "Nonsense ImGui" };
            _material.EnableKeyword("UNITY_UI_CLIP_RECT");
            _material.SetColor("_Color", Color.white);

            _mesh = new Mesh { name = "Nonsense ImGui", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();

            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            for (int i = 0; i < 256; i++)
            {
                float c = i / 255f;
                _toLinear[i] = linear ? Mathf.GammaToLinearSpace(c) : c;
            }

            Ok = true;
        }

        /// <summary>Uploads ImGui's font atlas. Call after fonts are added.</summary>
        internal unsafe void BuildFont(ImGuiIOPtr io)
        {
            byte* pixels;
            int width, height, bpp;
            io.Fonts.GetTexDataAsRGBA32(out pixels, out width, out height, out bpp);

            if (_font != null && _ownsFont) UnityEngine.Object.Destroy(_font);
            _font = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "Nonsense ImGui Font"
            };
            // ImGui row 0 is uploaded as Unity row 0, so ImGui's UVs map 1:1.
            _font.LoadRawTextureData((IntPtr)pixels, width * height * bpp);
            _font.Apply(false, true);

            var id = new IntPtr(1);
            _textures[id] = _font;
            _ownsFont = true;
            io.Fonts.SetTexID(id);
            io.Fonts.ClearTexData();
        }

        private bool _ownsFont;
        private readonly Dictionary<Texture, IntPtr> _textureIds = new Dictionary<Texture, IntPtr>();
        private int _nextTextureId = 100;

        /// <summary>An ImGui texture ID for a Unity texture (for ImGui.Image / AddImage).</summary>
        internal IntPtr TextureId(Texture texture)
        {
            if (texture == null) return IntPtr.Zero;
            IntPtr id;
            if (_textureIds.TryGetValue(texture, out id))
            {
                _textures[id] = texture;
                return id;
            }
            // Forget textures that were destroyed (a background image was replaced).
            if (_textureIds.Count > 16)
            {
                var dead = new List<Texture>();
                foreach (var pair in _textureIds) if (pair.Key == null) dead.Add(pair.Key);
                foreach (Texture d in dead)
                {
                    _textures.Remove(_textureIds[d]);
                    _textureIds.Remove(d);
                }
            }
            id = new IntPtr(_nextTextureId++);
            _textureIds[texture] = id;
            _textures[id] = texture;
            return id;
        }

        /// <summary>Uses another renderer's font texture (a second context sharing the same atlas).</summary>
        internal void ShareFontFrom(ImGuiRenderer other)
        {
            if (other == null) return;
            _font = other._font;
            _ownsFont = false;
            _textures[new IntPtr(1)] = _font;
        }

        /// <summary>Renders the current ImGui draw data into a texture of this size.</summary>
        internal unsafe void Render(ImDrawDataPtr data, int width, int height)
        {
            if (!Ok) return;
            EnsureTarget(width, height);

            int totalVtx = data.TotalVtxCount;
            int totalIdx = data.TotalIdxCount;
            if (_vertices.Length < totalVtx) Array.Resize(ref _vertices, Mathf.NextPowerOfTwo(totalVtx));
            if (_indices.Length < totalIdx) Array.Resize(ref _indices, Mathf.NextPowerOfTwo(totalIdx));
            _draws.Clear();

            System.Numerics.Vector2 offset = data.DisplayPos;
            int vtxBase = 0;
            int idxBase = 0;
            for (int n = 0; n < data.CmdListsCount; n++)
            {
                ImDrawListPtr list = data.CmdLists[n];
                int vtxCount = list.VtxBuffer.Size;
                int idxCount = list.IdxBuffer.Size;
                var src = (ImDrawVert*)list.VtxBuffer.Data;
                var idx = (ushort*)list.IdxBuffer.Data;

                for (int i = 0; i < vtxCount; i++)
                {
                    ImDrawVert v = src[i];
                    uint col = v.col;
                    _vertices[vtxBase + i] = new Vertex
                    {
                        Position = new Vector3(v.pos.X - offset.X, v.pos.Y - offset.Y, 0f),
                        Color = new Color(
                            _toLinear[col & 0xFF],
                            _toLinear[(col >> 8) & 0xFF],
                            _toLinear[(col >> 16) & 0xFF],
                            ((col >> 24) & 0xFF) / 255f),
                        Uv = new Vector2(v.uv.X, v.uv.Y)
                    };
                }

                for (int c = 0; c < list.CmdBuffer.Size; c++)
                {
                    ImDrawCmdPtr cmd = list.CmdBuffer[c];
                    if (cmd.UserCallback != IntPtr.Zero || cmd.ElemCount == 0) continue;

                    int start = idxBase + (int)cmd.IdxOffset;
                    int count = (int)cmd.ElemCount;
                    int vOffset = vtxBase + (int)cmd.VtxOffset;
                    for (int i = 0; i < count; i++)
                    {
                        _indices[start + i] = idx[cmd.IdxOffset + i] + vOffset;
                    }

                    System.Numerics.Vector4 r = cmd.ClipRect;
                    _draws.Add(new DrawItem
                    {
                        IndexStart = start,
                        IndexCount = count,
                        Clip = new Vector4(r.X - offset.X, r.Y - offset.Y, r.Z - offset.X, r.W - offset.Y),
                        Texture = cmd.TextureId
                    });
                }

                vtxBase += vtxCount;
                idxBase += idxCount;
            }

            UploadMesh(totalVtx, totalIdx);
            Draw(width, height);
        }

        // GPU buffer sizes. They only grow (to the next power of two), so a
        // busy page does not reallocate the mesh every frame.
        private int _vtxCapacity;
        private int _idxCapacity;

        private SubMeshDescriptor[] _subMeshes = new SubMeshDescriptor[64];
        private bool _uploadErrorLogged;

        private void UploadMesh(int vtxCount, int idxCount)
        {
            try
            {
                // Vertex buffer: grows only (Unity keeps its size).
                if (vtxCount > _vtxCapacity || _vtxCapacity == 0 || _mesh.vertexCount < vtxCount)
                {
                    _vtxCapacity = Mathf.NextPowerOfTwo(Mathf.Max(vtxCount, 1024));
                    _mesh.SetVertexBufferParams(_vtxCapacity, Layout);
                }
                // Index buffer: sized every frame. Unity 6 shrinks it to fit the
                // sub-meshes when their number changes, so a size remembered from
                // an earlier frame could be too small (that threw every frame and
                // froze the image, mostly when hovering buttons).
                if (idxCount > _idxCapacity || _idxCapacity == 0)
                {
                    _idxCapacity = Mathf.NextPowerOfTwo(Mathf.Max(idxCount, 2048));
                }
                _mesh.SetIndexBufferParams(_idxCapacity, IndexFormat.UInt32);

                if (_vertices.Length < _vtxCapacity) Array.Resize(ref _vertices, _vtxCapacity);
                if (_indices.Length < _idxCapacity) Array.Resize(ref _indices, _idxCapacity);
                _mesh.SetVertexBufferData(_vertices, 0, 0, vtxCount, 0, NoChecks);
                _mesh.SetIndexBufferData(_indices, 0, 0, idxCount, NoChecks);

                // All sub-meshes in one call: setting them one by one briefly
                // overlapped last frame's ranges (Unity warned on every frame).
                int count = Mathf.Max(_draws.Count, 1);
                if (_subMeshes.Length < count) _subMeshes = new SubMeshDescriptor[Mathf.NextPowerOfTwo(count)];
                if (_draws.Count == 0) _subMeshes[0] = new SubMeshDescriptor(0, 0);
                for (int i = 0; i < _draws.Count; i++)
                {
                    _subMeshes[i] = new SubMeshDescriptor(_draws[i].IndexStart, _draws[i].IndexCount);
                }
                _mesh.SetSubMeshes(_subMeshes, 0, count, NoChecks);
                _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            }
            catch (Exception exception)
            {
                // Never spam: log once, then rebuild the buffers from scratch next frame.
                if (!_uploadErrorLogged)
                {
                    _uploadErrorLogged = true;
                    Plugin.Log?.LogWarning("Dear ImGui mesh upload failed, rebuilding buffers: " + exception.Message);
                }
                _vtxCapacity = 0;
                _idxCapacity = 0;
                _mesh.Clear(false);
                _draws.Clear();
            }
        }

        private void Draw(int width, int height)
        {
            _commands.Clear();
            _commands.SetRenderTarget(Target);
            _commands.ClearRenderTarget(true, true, Color.clear);
            _commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(0f, width, height, 0f, -1f, 1f));

            for (int i = 0; i < _draws.Count; i++)
            {
                DrawItem item = _draws[i];
                Texture texture;
                if (!_textures.TryGetValue(item.Texture, out texture) || texture == null) texture = _font;
                _block.Clear();
                if (texture != null) _block.SetTexture(MainTex, texture);
                _block.SetVector(ClipRect, item.Clip);
                _commands.DrawMesh(_mesh, Matrix4x4.identity, _material, i, 0, _block);
            }

            Graphics.ExecuteCommandBuffer(_commands);
        }

        private void EnsureTarget(int width, int height)
        {
            width = Mathf.Max(16, width);
            height = Mathf.Max(16, height);
            if (Target != null && Target.width == width && Target.height == height) return;

            if (Target != null)
            {
                Target.Release();
                UnityEngine.Object.Destroy(Target);
            }
            Target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                hideFlags = HideFlags.HideAndDontSave,
                name = "Nonsense ImGui",
                // Mipmaps + trilinear keep the panel smooth (not shimmering) when seen from afar in VR.
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                antiAliasing = 1,
                useMipMap = true,
                autoGenerateMips = true
            };
            Target.Create();
        }

        /// <summary>
        /// Draws a red bar over ImGui's top half into a tiny texture and reads
        /// back the bottom-left pixel. Red there means ImGui's top landed at
        /// the texture's bottom, so the display has to flip it.
        /// </summary>
        internal void DetectFlip()
        {
            if (!Ok) return;
            const int size = 8;
            RenderTexture rt = null;
            Texture2D read = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                rt.Create();

                var vertices = new[]
                {
                    new Vertex { Position = new Vector3(0, 0, 0), Color = Color.red, Uv = Vector2.zero },
                    new Vertex { Position = new Vector3(size, 0, 0), Color = Color.red, Uv = Vector2.zero },
                    new Vertex { Position = new Vector3(size, size / 2f, 0), Color = Color.red, Uv = Vector2.zero },
                    new Vertex { Position = new Vector3(0, size / 2f, 0), Color = Color.red, Uv = Vector2.zero }
                };
                var indices = new[] { 0, 1, 2, 0, 2, 3 };
                var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                mesh.SetVertexBufferParams(4, Layout);
                mesh.SetVertexBufferData(vertices, 0, 0, 4, 0, NoChecks);
                mesh.SetIndexBufferParams(6, IndexFormat.UInt32);
                mesh.SetIndexBufferData(indices, 0, 0, 6, NoChecks);
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, 6), NoChecks);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);

                var white = Texture2D.whiteTexture;
                _commands.Clear();
                _commands.SetRenderTarget(rt);
                _commands.ClearRenderTarget(true, true, Color.black);
                _commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(0f, size, size, 0f, -1f, 1f));
                _block.Clear();
                _block.SetTexture(MainTex, white);
                _block.SetVector(ClipRect, new Vector4(-10000f, -10000f, 10000f, 10000f));
                _commands.DrawMesh(mesh, Matrix4x4.identity, _material, 0, 0, _block);
                Graphics.ExecuteCommandBuffer(_commands);

                RenderTexture.active = rt;
                read = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                read.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                read.Apply(false);
                Color bottom = read.GetPixel(size / 2, 1);   // Unity row 1 = near the bottom
                Color top = read.GetPixel(size / 2, size - 2);
                Flipped = bottom.r > 0.5f && top.r < 0.5f;
                Plugin.Log?.LogInfo("Dear ImGui orientation: " + (Flipped ? "flipped" : "normal") +
                                    " (bottom " + bottom + ", top " + top + ")");
                UnityEngine.Object.Destroy(mesh);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Dear ImGui flip check failed: " + exception.Message);
            }
            finally
            {
                RenderTexture.active = previous;
                if (read != null) UnityEngine.Object.Destroy(read);
                if (rt != null)
                {
                    rt.Release();
                    UnityEngine.Object.Destroy(rt);
                }
            }
        }

        public void Dispose()
        {
            _commands.Release();
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_material != null) UnityEngine.Object.Destroy(_material);
            if (_font != null && _ownsFont) UnityEngine.Object.Destroy(_font);
            if (Target != null)
            {
                Target.Release();
                UnityEngine.Object.Destroy(Target);
            }
            Target = null;
            Ok = false;
        }
    }
}
