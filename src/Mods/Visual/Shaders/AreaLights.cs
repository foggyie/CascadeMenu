using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// Area lights you place in the world: glowing rectangular panels that light
    /// the surfaces in front of them softly, like a window or a light box. The
    /// shader works out each panel's light exactly (Lambert's polygon formula),
    /// so big panels give big, soft light and small ones act almost like a lamp.
    /// Only you see them (they are a screen effect plus a visible panel).
    /// </summary>
    internal static class AreaLights
    {
        internal const int Max = 4;

        internal static readonly string[] ColorNames =
        {
            "Warm white", "Cool white", "Sunset orange", "Pink", "Sky blue", "Green", "Purple", "Custom"
        };

        private static readonly Color[] Colors =
        {
            new Color(1f, 0.86f, 0.68f), new Color(0.82f, 0.9f, 1f), new Color(1f, 0.55f, 0.25f),
            new Color(1f, 0.45f, 0.75f), new Color(0.4f, 0.7f, 1f), new Color(0.45f, 1f, 0.55f), new Color(0.7f, 0.45f, 1f)
        };

        // What the next panel gets (from the settings).
        internal static int NewColor;
        internal static Color CustomColor = new Color(1f, 0.9f, 0.8f);
        internal static float NewWidth = 1f;
        internal static float NewHeight = 0.6f;
        internal static float NewBrightness = 2f;
        internal static bool NewTwoSided;
        internal static bool ShowPanels = true;

        private sealed class Panel
        {
            public GameObject Go;
            public Material Mat;
            public Color Color;
            public float Brightness;
            public float Width, Height;
            public bool TwoSided;
        }

        private static readonly List<Panel> Panels = new List<Panel>();

        internal static int Count
        {
            get { Prune(); return Panels.Count; }
        }

        private static Color ColorOf(int index)
        {
            return index >= 0 && index < Colors.Length ? Colors[index] : CustomColor;
        }

        /// <summary>
        /// A new panel: in VR at your right hand, shining the way your hand points;
        /// on PC a little in front of the camera, shining forward. The oldest goes
        /// when there are already <see cref="Max"/>.
        /// </summary>
        internal static void AddAtHand()
        {
            Prune();
            if (Panels.Count >= Max) Remove(0);

            Vector3 pos, normal;
            Transform hand = GorillaTagger.Instance != null ? GorillaTagger.Instance.rightHandTransform : null;
            Camera cam = Camera.main;
            if (XRSettings.isDeviceActive && hand != null)
            {
                normal = hand.forward;
                pos = hand.position + hand.forward * 0.2f;
            }
            else if (cam != null)
            {
                normal = cam.transform.forward;
                pos = cam.transform.position + cam.transform.forward * 1.2f;
            }
            else return;

            Vector3 up = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            var panel = new Panel
            {
                Color = ColorOf(NewColor),
                Brightness = NewBrightness,
                Width = Mathf.Clamp(NewWidth, 0.1f, 6f),
                Height = Mathf.Clamp(NewHeight, 0.1f, 6f),
                TwoSided = NewTwoSided
            };
            panel.Go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.Go.name = "Nonsense Area Light";
            Collider col = panel.Go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            panel.Go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(normal, up));
            panel.Go.transform.localScale = new Vector3(panel.Width, panel.Height, 1f);
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            if (shader != null)
            {
                panel.Mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                Renderer r = panel.Go.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = panel.Mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }
            Panels.Add(panel);
            Refresh();
        }

        internal static void RemoveLast()
        {
            Prune();
            if (Panels.Count > 0) Remove(Panels.Count - 1);
        }

        internal static void RemoveAll()
        {
            Prune();
            while (Panels.Count > 0) Remove(0);
        }

        /// <summary>Applies the panel settings (color, size, brightness, sides) to the newest panel.</summary>
        internal static void UpdateLast()
        {
            Prune();
            if (Panels.Count == 0) return;
            Panel p = Panels[Panels.Count - 1];
            p.Color = ColorOf(NewColor);
            p.Brightness = NewBrightness;
            p.Width = Mathf.Clamp(NewWidth, 0.1f, 6f);
            p.Height = Mathf.Clamp(NewHeight, 0.1f, 6f);
            p.TwoSided = NewTwoSided;
            if (p.Go != null) p.Go.transform.localScale = new Vector3(p.Width, p.Height, 1f);
            Refresh();
        }

        /// <summary>Shows or hides the glowing panels themselves (their light stays).</summary>
        internal static void Refresh()
        {
            foreach (Panel p in Panels)
            {
                if (p.Go == null) continue;
                Renderer r = p.Go.GetComponent<Renderer>();
                if (r != null) r.enabled = ShowPanels;
                if (p.Mat != null)
                {
                    float k = Mathf.Clamp(p.Brightness * 0.6f, 0.25f, 1f);
                    p.Mat.color = new Color(p.Color.r * k, p.Color.g * k, p.Color.b * k, 1f);
                }
            }
        }

        /// <summary>Hands every panel to the shader; returns how many.</summary>
        internal static int Fill(Vector4[] pos, Vector4[] xAxis, Vector4[] yAxis, Vector4[] color)
        {
            Prune();
            int n = 0;
            foreach (Panel p in Panels)
            {
                if (n >= Max || p.Go == null) break;
                Transform t = p.Go.transform;
                Vector3 c = t.position;
                Vector3 ax = t.right * (p.Width * 0.5f);
                Vector3 ay = t.up * (p.Height * 0.5f);
                float reach = Mathf.Max(p.Width, p.Height) * 5f + 3f + p.Brightness;
                Color lc = p.Color.linear * p.Brightness;
                pos[n] = new Vector4(c.x, c.y, c.z, p.TwoSided ? 1f : 0f);
                xAxis[n] = new Vector4(ax.x, ax.y, ax.z, 0f);
                yAxis[n] = new Vector4(ay.x, ay.y, ay.z, reach);
                color[n] = new Vector4(lc.r, lc.g, lc.b, 1f);
                n++;
            }
            for (int i = n; i < Max; i++) pos[i] = xAxis[i] = yAxis[i] = color[i] = Vector4.zero;
            return n;
        }

        private static void Remove(int index)
        {
            Panel p = Panels[index];
            if (p.Go != null) Object.Destroy(p.Go);
            if (p.Mat != null) Object.Destroy(p.Mat);
            Panels.RemoveAt(index);
        }

        private static void Prune()
        {
            for (int i = Panels.Count - 1; i >= 0; i--)
            {
                if (Panels[i].Go != null) continue;
                if (Panels[i].Mat != null) Object.Destroy(Panels[i].Mat);
                Panels.RemoveAt(i);
            }
        }
    }
}
