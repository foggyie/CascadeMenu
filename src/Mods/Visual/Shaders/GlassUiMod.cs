using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>A menu panel or HUD background that can turn into frosted glass.</summary>
    internal sealed class GlassTarget : MonoBehaviour
    {
        internal static readonly List<GlassTarget> All = new List<GlassTarget>();

        internal Image Image;
        internal bool Hud;
        internal bool Glassed;
        internal Material Original;

        /// <summary>Marks a background image (call once when it's built).</summary>
        internal static void Mark(Image image, bool hud)
        {
            if (image == null) return;
            GlassTarget t = image.GetComponent<GlassTarget>();
            if (t == null) t = image.gameObject.AddComponent<GlassTarget>();
            t.Image = image;
            t.Hud = hud;
        }

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }
    }

    /// <summary>
    /// Frosted Glass UI: menu panels and HUD backgrounds show a real blurred
    /// view of the world behind them (a shader from Nonsense's bundle), tinted
    /// dark, light or with your accent color.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class GlassUiMod : Mod
    {
        private static readonly string[] TintNames = { "Dark", "Light", "Accent color", "None (pure blur)" };

        private bool _panels = true;
        private bool _huds = true;
        private int _tint;
        private float _amount = 0.4f;

        public GlassUiMod()
        {
            Name = "Frosted Glass UI";
            isToggle = true;
            AddSetting(ModSetting.Toggle("panels", "Menu panels",
                "Menu backgrounds (macOS window, Flow and the newer skins) turn into frosted glass", () => _panels, v => _panels = v));
            AddSetting(ModSetting.Toggle("huds", "HUDs",
                "HUD backgrounds (info HUDs, the text HUD, Error Log window) turn into frosted glass", () => _huds, v => _huds = v));
            AddSetting(ModSetting.Dropdown("tint", "Tint",
                "The color laid over the blur", TintNames, () => _tint, v => _tint = Mathf.Clamp(v, 0, TintNames.Length - 1)));
            AddSetting(ModSetting.Slider("amount", "Tint strength",
                "How much tint over the blur (low = clearer glass)", 0f, 0.9f,
                () => _amount, v => _amount = v, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Info("status", "Glass shader",
                "Whether the glass shader loaded from Nonsense's shader bundle",
                () => PostShaders.Find("Nonsense/UI/Glass") != null
                    ? (GlassBackdrop.Live ? "Running" : "Ready")
                    : "Not available: " + PostShaders.Problem,
                () => PostShaders.Find("Nonsense/UI/Glass") == null));
        }

        public override void OnDisable()
        {
            for (int i = 0; i < GlassTarget.All.Count; i++) Restore(GlassTarget.All[i]);
        }

        public override void LateUpdate()
        {
            bool any = false;
            for (int i = GlassTarget.All.Count - 1; i >= 0; i--)
            {
                GlassTarget t = GlassTarget.All[i];
                if (t == null || t.Image == null) continue;
                bool want = t.Hud ? _huds : _panels;
                if (!want) { Restore(t); continue; }
                Canvas canvas = t.Image.canvas;
                Material glass = GlassUI.For(canvas);
                if (glass == null) { Restore(t); continue; }
                if (!t.Glassed)
                {
                    t.Original = t.Image.material == t.Image.defaultMaterial ? null : t.Image.material;
                    t.Glassed = true;
                }
                if (t.Image.material != glass) t.Image.material = glass;
                any = true;
            }
            if (!any) return;
            GlassUI.Tick();
            Color tint;
            float amount = _amount;
            switch (_tint)
            {
                case 1: tint = new Color(0.9f, 0.92f, 0.96f, 1f); break;
                case 2:
                    Color accent = NonsenseTheme.Active != null ? (Color)NonsenseTheme.Active.Accent : new Color(0.35f, 0.6f, 1f, 1f);
                    tint = accent * 0.55f;
                    tint.a = 1f;
                    break;
                case 3: tint = Color.black; amount = 0f; break;
                default: tint = new Color(0.05f, 0.06f, 0.08f, 1f); break;
            }
            GlassUI.Tint(tint, amount);
        }

        private static void Restore(GlassTarget t)
        {
            if (t == null || !t.Glassed) return;
            t.Glassed = false;
            if (t.Image != null) t.Image.material = t.Original;
            t.Original = null;
        }
    }
}
