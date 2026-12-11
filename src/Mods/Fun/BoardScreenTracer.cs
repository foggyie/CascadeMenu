using System;
using System.Collections.Generic;
using UnityEngine;

namespace CascadeMenu.Mods.Fun
{
    /// <summary>
    /// Finds the exact screen area of a board. Gorilla Tag draws a board, its
    /// frame and stand as one mesh with one shared texture, so the screen can
    /// only be told apart by colour: the triangle right under a board's text
    /// gives the screen colour, and every triangle of that mesh facing the same
    /// way, in the same plane and with the same colour belongs to the screen.
    /// Those triangles are copied into an overlay mesh a hair in front of the
    /// board, which is then drawn in any colour.
    /// </summary>
    internal static class BoardScreenTracer
    {
        internal enum Result { Made, Covered, Failed }

        private sealed class Tri
        {
            public Vector3 A, B, C, Normal, Center;
            public Color Color;
        }

        private static readonly Dictionary<Renderer, List<Tri>> Cache = new Dictionary<Renderer, List<Tri>>();
        private static readonly Dictionary<Texture, Texture2D> Readable = new Dictionary<Texture, Texture2D>();

        internal static void ClearCache()
        {
            Cache.Clear();
            foreach (Texture2D copy in Readable.Values) if (copy != null) UnityEngine.Object.Destroy(copy);
            Readable.Clear();
        }

        /// <summary>Traces the screen under <paramref name="point"/> and adds an overlay to <paramref name="into"/>.</summary>
        internal static Result Trace(Vector3 point, MeshRenderer[] all, Renderer exclude, HashSet<string> done,
            Material material, List<GameObject> into)
        {
            var candidates = new List<MeshRenderer>();
            foreach (MeshRenderer r in all)
            {
                if (r == null || r == exclude || !r.enabled) continue;
                if (r.GetComponent<TMPro.TMP_Text>() != null || r.name.StartsWith("Cascade", StringComparison.Ordinal)) continue;
                Bounds b = r.bounds;
                float size = b.size.magnitude;
                if (size < 0.15f || size > 8f) continue;
                b.Expand(0.12f);
                if (b.Contains(point)) candidates.Add(r);
            }
            candidates.Sort((x, y) => x.bounds.size.sqrMagnitude.CompareTo(y.bounds.size.sqrMagnitude));

            foreach (MeshRenderer r in candidates)
            {
                List<Tri> tris = Triangles(r);
                if (tris == null || tris.Count == 0) continue;

                // The triangle right behind the text.
                Tri seed = null;
                float best = 0.1f, side = 1f;
                foreach (Tri t in tris)
                {
                    float d = Vector3.Dot(point - t.A, t.Normal);
                    if (Mathf.Abs(d) >= best) continue;
                    if (!Inside(point - t.Normal * d, t)) continue;
                    best = Mathf.Abs(d);
                    side = d >= 0f ? 1f : -1f;
                    seed = t;
                }
                if (seed == null) continue;

                string key = r.GetInstanceID() + "|" + Quantize(seed.Color) + "|" + Quantize(seed.Normal);
                if (done.Contains(key)) return Result.Covered;

                var vertices = new List<Vector3>();
                var indices = new List<int>();
                // Halfway between the screen and its text, toward the text's side.
                Vector3 lift = seed.Normal * (side * Mathf.Clamp(best * 0.5f, 0.0003f, 0.0015f));
                bool flip = side < 0f;
                foreach (Tri t in tris)
                {
                    if (Vector3.Dot(t.Normal, seed.Normal) < 0.95f) continue;                 // same facing
                    if (Mathf.Abs(Vector3.Dot(t.A - seed.A, seed.Normal)) > 0.03f) continue;   // same plane
                    if (Distance(t.Color, seed.Color) > 0.14f) continue;                       // same colour
                    if ((t.Center - point).sqrMagnitude > 4f) continue;
                    int at = vertices.Count;
                    vertices.Add(t.A + lift);
                    vertices.Add(t.B + lift);
                    vertices.Add(t.C + lift);
                    indices.Add(at);
                    indices.Add(flip ? at + 2 : at + 1);
                    indices.Add(flip ? at + 1 : at + 2);
                }
                if (indices.Count == 0) continue;

                var mesh = new Mesh { name = "Cascade Board Screen" };
                if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                var overlay = new GameObject("CascadeBoardScreen");
                overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = overlay.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                // Follow the board (and vanish with its scene).
                overlay.transform.SetParent(r.transform, true);
                done.Add(key);
                into.Add(overlay);
                return Result.Made;
            }
            return Result.Failed;
        }

        // ------------------------------------------------------------------

        private static List<Tri> Triangles(MeshRenderer r)
        {
            List<Tri> cached;
            if (Cache.TryGetValue(r, out cached)) return cached;
            List<Tri> tris = null;
            try { tris = Build(r); }
            catch (Exception exception) { Plugin.Log?.LogDebug("Board tracer: " + exception.Message); }
            Cache[r] = tris;
            return tris;
        }

        private static List<Tri> Build(MeshRenderer r)
        {
            MeshFilter filter = r.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) return null;

            Matrix4x4 matrix = r.isPartOfStaticBatch ? Matrix4x4.identity : r.localToWorldMatrix;
            int first = r.isPartOfStaticBatch ? r.subMeshStartIndex : 0;
            Material[] materials = r.sharedMaterials;
            int count = r.isPartOfStaticBatch ? materials.Length : mesh.subMeshCount;

            Vector3[] vertices = mesh.vertices;
            var uvs = new List<Vector2>();
            mesh.GetUVs(0, uvs);
            Color[] colors = mesh.colors;
            bool hasUv = uvs.Count == vertices.Length;
            bool hasColors = colors != null && colors.Length == vertices.Length;

            var tris = new List<Tri>();
            for (int s = 0; s < count; s++)
            {
                int sub = first + s;
                if (sub < 0 || sub >= mesh.subMeshCount) continue;
                Material material = s < materials.Length ? materials[s] : null;
                Texture2D texture = null;
                Vector4 st = new Vector4(1f, 1f, 0f, 0f);
                Color tint = Color.white;
                if (material != null)
                {
                    Texture tex = material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : null;
                    if (tex == null && material.HasProperty("_MainTex")) tex = material.GetTexture("_MainTex");
                    texture = ReadableCopy(tex);
                    if (material.HasProperty("_BaseMap_ST")) st = material.GetVector("_BaseMap_ST");
                    else if (material.HasProperty("_MainTex_ST")) st = material.GetVector("_MainTex_ST");
                    if (material.HasProperty("_BaseColor")) tint = material.GetColor("_BaseColor");
                    else if (material.HasProperty("_Color")) tint = material.GetColor("_Color");
                }

                int[] indices = mesh.GetTriangles(sub);
                if (indices.Length > 300000) continue;
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    int ia = indices[i], ib = indices[i + 1], ic = indices[i + 2];
                    var t = new Tri
                    {
                        A = matrix.MultiplyPoint3x4(vertices[ia]),
                        B = matrix.MultiplyPoint3x4(vertices[ib]),
                        C = matrix.MultiplyPoint3x4(vertices[ic])
                    };
                    Vector3 n = Vector3.Cross(t.B - t.A, t.C - t.A);
                    if (n.sqrMagnitude < 1e-12f) continue;
                    t.Normal = n.normalized;
                    t.Center = (t.A + t.B + t.C) / 3f;

                    Color c = tint;
                    if (texture != null && hasUv)
                    {
                        Vector2 uv = (uvs[ia] + uvs[ib] + uvs[ic]) / 3f;
                        c *= texture.GetPixelBilinear(uv.x * st.x + st.z, uv.y * st.y + st.w);
                    }
                    if (hasColors) c *= (colors[ia] + colors[ib] + colors[ic]) / 3f;
                    t.Color = c;
                    tris.Add(t);
                }
            }
            return tris;
        }

        private static Texture2D ReadableCopy(Texture texture)
        {
            if (texture == null) return null;
            Texture2D copy;
            if (Readable.TryGetValue(texture, out copy)) return copy;
            copy = null;
            try
            {
                RenderTexture rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
                RenderTexture previous = RenderTexture.active;
                Graphics.Blit(texture, rt);
                RenderTexture.active = rt;
                copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false) { name = "Cascade Board Sample" };
                copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                copy.Apply(false);
                copy.wrapMode = texture.wrapMode;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogDebug("Board tracer texture: " + exception.Message);
                copy = null;
            }
            Readable[texture] = copy;
            return copy;
        }

        private static bool Inside(Vector3 p, Tri t)
        {
            Vector3 v0 = t.C - t.A, v1 = t.B - t.A, v2 = p - t.A;
            float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d02 = Vector3.Dot(v0, v2);
            float d11 = Vector3.Dot(v1, v1), d12 = Vector3.Dot(v1, v2);
            float denom = d00 * d11 - d01 * d01;
            if (Mathf.Abs(denom) < 1e-12f) return false;
            float u = (d11 * d02 - d01 * d12) / denom;
            float v = (d00 * d12 - d01 * d02) / denom;
            const float slack = 0.02f;
            return u >= -slack && v >= -slack && u + v <= 1f + slack;
        }

        private static float Distance(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        }

        private static string Quantize(Color c)
        {
            return Mathf.RoundToInt(c.r * 10f) + "," + Mathf.RoundToInt(c.g * 10f) + "," + Mathf.RoundToInt(c.b * 10f);
        }

        private static string Quantize(Vector3 v)
        {
            return Mathf.RoundToInt(v.x * 10f) + "," + Mathf.RoundToInt(v.y * 10f) + "," + Mathf.RoundToInt(v.z * 10f);
        }
    }
}
