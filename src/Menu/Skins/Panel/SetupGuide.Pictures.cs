using NonsenseMenu.ImGuiMenu;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// The setup guide's small moving pictures of every menu, drawn from boxes
    /// (no image files). Units: 100 wide, about 56 high.
    /// </summary>
    internal sealed partial class SetupGuide
    {
        private sealed class Pic
        {
            public RectTransform Root;
            public float U;   // pixels per unit
            public float Hu;  // height in units
        }

        private static Color C(byte r, byte g, byte b, byte a = 255) { return new Color32(r, g, b, a); }
        private static Color White(float a) { return new Color(1f, 1f, 1f, a); }

        private Image Fill(Pic p, float x, float y, float w, float h, Color c, int radius = 0)
        {
            return Box(x * p.U, y * p.U, w * p.U, h * p.U, c, radius, p.Root);
        }

        private void Edge(Pic p, float x, float y, float w, float h, Color c, int radius, int thick = 1)
        {
            Outline(x * p.U, y * p.U, w * p.U, h * p.U, c, radius, thick, p.Root);
        }

        private Image Dot(Pic p, float x, float y, float size, Color c)
        {
            return Sprite(x * p.U, y * p.U, size * p.U, size * p.U, NonsenseSprites.Circle(), c, Image.Type.Simple, p.Root);
        }

        private TextMeshProUGUI Word(Pic p, float x, float y, float w, float h, string text, Color c,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, float size = 3.6f)
        {
            return Text(x * p.U, y * p.U, w * p.U, h * p.U, text, size * p.U, c, align, true, p.Root);
        }

        /// <summary>Row <paramref name="i"/> is on for part of a slow loop, so switches flip one by one.</summary>
        private static bool OnNow(float t, int i) { return Mathf.Repeat(t * 0.45f + i * 0.37f, 1f) < 0.55f; }
        /// <summary>0..count-1, stepping about once a second.</summary>
        private static int Cycle(float t, int count, float speed = 0.9f) { return (int)Mathf.Repeat(t * speed, count); }

        private void MoveTo(Pic p, RectTransform r, float x, float y) { r.anchoredPosition = new Vector2(x * p.U, -y * p.U); }

        private void Glide(Pic p, Image img, float x, float y0, float step, int count)
        {
            RectTransform r = img.rectTransform;
            float at = 0f;
            _moving.Add(t => { at = Mathf.Lerp(at, Cycle(t, count), 0.14f); MoveTo(p, r, x, y0 + at * step); });
        }

        private void Blink(Image img, Color off, Color on, int i)
        {
            _moving.Add(t => img.color = OnNow(t, i) ? on : off);
        }

        private void Switch(Pic p, float x, float y, Color on, int i)
        {
            Image track = Fill(p, x, y, 7f, 3.6f, White(0.16f), 6);
            RectTransform knob = Dot(p, x + 0.4f, y + 0.4f, 2.8f, Color.white).rectTransform;
            float k = 0f;
            _moving.Add(t =>
            {
                bool lit = OnNow(t, i);
                k = Mathf.Lerp(k, lit ? 1f : 0f, 0.2f);
                track.color = Color.Lerp(White(0.16f), on, k);
                MoveTo(p, knob, x + 0.4f + 3.4f * k, y + 0.4f);
            });
        }

        private void StylePicture(Pic p, int style)
        {
            switch (style)
            {
                case 0: MacPicture(p); break;
                case 1: HandheldPicture(p); break;
                case 2: ImGuiPicture(p, 0); break;
                case 3: WavePicture(p); break;
                case 4: FatefulPicture(p); break;
                case 5: FlowPicture(p); break;
                case 6: SketchPicture(p); break;
                case 7: ClickGuiPicture(p); break;
                case 8: AuraPicture(p); break;
                case 9: OrbitPicture(p); break;
                case 10: HeldPicture(p, C(23, 16, 46), C(110, 88, 232), C(31, 23, 54), false); break;
                case 11: HeldPicture(p, C(38, 26, 66), C(168, 120, 255), C(58, 42, 96), true); break;
                case 12: OnyxPicture(p); break;
                default: Word(p, 0f, 20f, 100f, 12f, MenuStyles.Name(style), Ink, TextAlignmentOptions.Center, 6f); break;
            }
        }

        private void MacPicture(Pic p)
        {
            Fill(p, 9f, 5f, 82f, 46f, C(38, 39, 48), 12);
            Fill(p, 9f, 5f, 23f, 46f, C(50, 51, 63), 12);
            Dot(p, 12f, 7.5f, 2.6f, C(255, 95, 87)); Dot(p, 15.8f, 7.5f, 2.6f, C(254, 188, 46)); Dot(p, 19.6f, 7.5f, 2.6f, C(40, 200, 64));
            Glide(p, Fill(p, 11f, 14f, 19f, 5f, C(70, 130, 255), 6), 11f, 14f, 6.5f, 5);
            for (int i = 0; i < 5; i++) Fill(p, 14f, 15.8f + i * 6.5f, 11f, 1.5f, White(0.75f), 2);
            for (int i = 0; i < 4; i++)
            {
                Fill(p, 35f, 10f + i * 9.6f, 53f, 8f, White(0.06f), 7);
                Fill(p, 38f, 12f + i * 9.6f, 20f, 1.6f, White(0.7f), 2);
                Fill(p, 38f, 15f + i * 9.6f, 28f, 1.1f, White(0.25f), 2);
                Switch(p, 78f, 12.2f + i * 9.6f, C(52, 199, 89), i);
            }
        }

        private void HandheldPicture(Pic p)
        {
            Image glow = Dot(p, 26f, 2f, 48f, C(110, 170, 255, 40));
            _moving.Add(t => { float s = 1f + 0.05f * Mathf.Sin(t * 2.4f); glow.color = new Color(0.43f, 0.67f, 1f, 0.10f + 0.07f * Mathf.Sin(t * 2.4f)); glow.rectTransform.localScale = new Vector3(s, s, 1f); });
            Fill(p, 34f, 7f, 32f, 42f, C(60, 74, 104, 220), 16);
            Edge(p, 34f, 7f, 32f, 42f, White(0.35f), 16, 2);
            Fill(p, 38f, 10.5f, 15f, 2f, White(0.85f), 2);
            for (int i = 0; i < 6; i++)
            {
                Image dot = Dot(p, 38f + i % 3 * 8.6f, 16f + i / 3 * 9f, 7f, White(0.15f));
                Blink(dot, White(0.15f), C(110, 170, 255), i);
            }
            for (int i = 0; i < 2; i++) Fill(p, 37.5f, 35.5f + i * 6f, 25f, 4.6f, White(0.12f), 6);
        }

        private void WavePicture(Pic p)
        {
            string[] tabs = { "MOVE", "VISUAL", "WORLD", "FUN" };
            Color cyan = C(90, 220, 255);
            for (int i = 0; i < tabs.Length; i++)
            {
                TextMeshProUGUI tab = Word(p, 9f, 12f + i * 9f, 26f, 6f, tabs[i], White(0.5f), TextAlignmentOptions.MidlineLeft, 4.2f);
                int n = i;
                _moving.Add(t => tab.color = Cycle(t, 4) == n ? cyan : White(0.5f));
            }
            Fill(p, 36f, 9f, 0.5f, 38f, White(0.25f));
            string[] mods = { "FLY", "ESP", "LONG ARMS", "PLATFORMS", "TRAILS" };
            for (int i = 0; i < mods.Length; i++)
            {
                string mod = mods[i];
                TextMeshProUGUI line = Word(p, 41f, 9f + i * 7.8f, 52f, 6f, mod, White(0.8f), TextAlignmentOptions.MidlineLeft, 4f);
                int n = i;
                bool last = false, set = false;
                _moving.Add(t =>
                {
                    bool on = OnNow(t, n);
                    if (set && on == last) return;
                    set = true; last = on;
                    line.text = mod + (on ? " [ON]" : " [OFF]");
                    line.color = on ? cyan : White(0.7f);
                });
            }
        }

        private void FatefulPicture(Pic p)
        {
            Fill(p, 26f, 3f, 48f, 6f, C(28, 29, 36), 8);
            for (int i = 0; i < 5; i++) Dot(p, 30f + i * 9.5f, 4.7f, 2.6f, i == 1 ? C(242, 182, 85) : White(0.3f));
            Fill(p, 12f, 12f, 76f, 40f, C(20, 21, 27), 12);
            for (int i = 0; i < 5; i++) Dot(p, 15.5f, 16f + i * 7f, 3.6f, White(0.28f));
            Glide(p, Fill(p, 13f, 15f, 0.9f, 5.6f, C(242, 182, 85), 2), 13f, 15f, 7f, 5);
            for (int i = 0; i < 4; i++)
            {
                Fill(p, 24f, 15f + i * 9f, 60f, 7.2f, White(0.05f), 7);
                Fill(p, 27f, 17.8f + i * 9f, 22f, 1.6f, White(0.65f), 2);
                Switch(p, 74.5f, 16.8f + i * 9f, C(242, 182, 85), i + 2);
            }
        }

        private void FlowPicture(Pic p)
        {
            Color red = C(229, 72, 77);
            Fill(p, 8f, 4f, 84f, 48f, C(18, 18, 21), 10);
            Glide(p, Fill(p, 10f, 14f, 22f, 6f, new Color(red.r, red.g, red.b, 0.35f), 6), 10f, 14f, 7f, 5);
            Fill(p, 11f, 8f, 13f, 2f, red, 2);
            for (int i = 0; i < 5; i++)
            {
                Fill(p, 12f, 16.2f + i * 7f, 11f, 1.5f, White(0.6f), 2);
                Fill(p, 26.5f, 15.4f + i * 7f, 4f, 3f, White(0.12f), 4);
            }
            for (int i = 0; i < 3; i++)
            {
                Fill(p, 35f, 8f + i * 9f, 54f, 7.4f, White(0.05f), 6);
                Fill(p, 38f, 11f + i * 9f, 19f, 1.5f, White(0.7f), 2);
                Switch(p, 79.5f, 9.9f + i * 9f, red, i);
            }
            for (int i = 0; i < 2; i++)
            {
                float y = 39f + i * 6f;
                Fill(p, 38f, y, 48f, 1.4f, White(0.12f), 3);
                RectTransform fill = Fill(p, 38f, y, 20f, 1.4f, red, 3).rectTransform;
                RectTransform knob = Dot(p, 57f, y - 1f, 3.4f, Color.white).rectTransform;
                float phase = i * 1.7f;
                _moving.Add(t =>
                {
                    float w = 24f + 19f * Mathf.Sin(t * 1.1f + phase);
                    fill.sizeDelta = new Vector2(w * p.U, 1.4f * p.U);
                    MoveTo(p, knob, 38f + w - 1.7f, y - 1f);
                });
            }
        }

        private void SketchPicture(Pic p)
        {
            Fill(p, 13f, 4f, 74f, 48f, C(34, 58, 66), 6);
            Edge(p, 13f, 4f, 74f, 48f, White(0.9f), 6, 3);
            Word(p, 13f, 6f, 74f, 7f, "SETTINGS", Color.white, TextAlignmentOptions.Center, 4.6f);
            for (int i = 0; i < 4; i++)
            {
                float y = 15.5f + i * 8.6f;
                Fill(p, 18f, y + 2.2f, 30f - i * 3f, 1.7f, White(0.8f), 2);
                Edge(p, 74f, y, 6f, 6f, White(0.9f), 3, 2);
                TextMeshProUGUI x = Word(p, 74f, y, 6f, 6f, "X", Color.white, TextAlignmentOptions.Center, 4.4f);
                int n = i;
                _moving.Add(t => x.alpha = OnNow(t, n) ? 1f : 0f);
            }
        }

        private void ClickGuiPicture(Pic p)
        {
            Color blue = C(86, 140, 255);
            for (int c = 0; c < 4; c++)
            {
                float x = 7f + c * 22f;
                int rows = 5 - c % 2;
                Fill(p, x, 6f, 20f, 6f, blue, 4);
                Fill(p, x + 3f, 8.3f, 10f, 1.5f, White(0.95f), 2);
                for (int r = 0; r < rows; r++)
                {
                    Image row = Fill(p, x, 12.5f + r * 6.6f, 20f, 6f, C(28, 30, 38), 0);
                    Blink(row, C(28, 30, 38), C(48, 74, 134), c * 2 + r);
                    Fill(p, x + 3f, 14.8f + r * 6.6f, 9f + (r * 3 + c) % 5, 1.4f, White(0.65f), 2);
                }
            }
        }

        private void AuraPicture(Pic p)
        {
            Sprite(9f * p.U, 4f * p.U, 82f * p.U, 48f * p.U, NonsenseSprites.Gradient("setup_aura", C(72, 38, 110), C(22, 26, 62)), Color.white, Image.Type.Simple, p.Root);
            Fill(p, 11f, 7f, 8f, 42f, new Color(0f, 0f, 0f, 0.3f), 12);
            for (int i = 0; i < 5; i++) Dot(p, 13f, 10f + i * 7.8f, 4f, White(0.3f));
            Glide(p, Dot(p, 12.5f, 9.5f, 5f, C(255, 130, 200)), 12.5f, 9.5f, 7.8f, 5);
            for (int i = 0; i < 4; i++)
            {
                Image pill = Fill(p, 23f, 8f + i * 10.6f, 38f, 8.6f, White(0.09f), 13);
                Blink(pill, White(0.09f), C(214, 96, 190), i);
                Fill(p, 27f, 11.5f + i * 10.6f, 17f, 1.7f, White(0.9f), 2);
            }
            Fill(p, 65f, 8f, 23f, 40.4f, new Color(0f, 0f, 0f, 0.28f), 12);
            for (int i = 0; i < 4; i++) Fill(p, 68f, 12f + i * 8f, 17f - i * 2f, 1.5f, White(0.45f), 2);
        }

        private void OrbitPicture(Pic p)
        {
            for (int i = 0; i < 3; i++)
            {
                float x = i == 1 ? 34f : i == 0 ? 7f : 69f, w = i == 1 ? 32f : 24f, y = i == 1 ? 6f : 9f, h = i == 1 ? 32f : 27f;
                RectTransform card = Fill(p, x, y, w, h, i == 1 ? C(38, 44, 70) : C(27, 31, 50), 11).rectTransform;
                var side = new Pic { Root = card, U = p.U, Hu = h };
                for (int r = 0; r < 3; r++)
                {
                    Image row = Fill(side, 2.5f, 4f + r * (h / 3.6f), w - 5f, 5.4f, White(0.08f), 6);
                    Blink(row, White(0.08f), C(92, 200, 230), i * 3 + r);
                }
                float phase = i * 1.2f, bx = x, by = y;
                _moving.Add(t => MoveTo(p, card, bx, by + 0.8f * Mathf.Sin(t * 1.6f + phase)));
            }
            Fill(p, 24f, 43f, 52f, 8f, C(30, 35, 56), 14);
            for (int i = 0; i < 6; i++) Dot(p, 28f + i * 7.6f, 45f, 4f, White(0.25f));
            RectTransform pick = Dot(p, 27.5f, 44.5f, 5f, C(92, 200, 230)).rectTransform;
            float at = 0f;
            _moving.Add(t => { at = Mathf.Lerp(at, Cycle(t, 6), 0.14f); MoveTo(p, pick, 27.5f + at * 7.6f, 44.5f); });
        }

        /// <summary>Template and Synapse: a tall menu that sways with the hand holding it.</summary>
        private void HeldPicture(Pic p, Color bg, Color on, Color off, bool stars)
        {
            RectTransform all = NonsenseUI.TopLeft("Held", p.Root, 0f, 0f, 100f * p.U, p.Hu * p.U);
            var q = new Pic { Root = all, U = p.U, Hu = p.Hu };
            Fill(q, 31f, 2.5f, 38f, 44f, bg, stars ? 14 : 4);
            Word(q, 31f, 3f, 38f, 6f, stars ? "Synapse" : "<i>Template [1]</i>", Color.white, TextAlignmentOptions.Center, 4f);
            for (int i = 0; i < 5; i++)
            {
                Image row = Fill(q, 34f, 10.5f + i * 7f, 32f, 5.8f, off, stars ? 9 : 3);
                Blink(row, off, on, i);
                Fill(q, 37f, 12.6f + i * 7f, 14f + i % 3 * 3f, 1.5f, White(0.85f), 2);
                if (stars) Icon(60.5f * p.U, (11.6f + i * 7f) * p.U, 3.6f * p.U, NonsenseIcon.Star, White(0.7f), all);
            }
            if (!stars)
            {
                Fill(q, 25f, 10f, 4.5f, 30f, off, 3); Word(q, 25f, 10f, 4.5f, 30f, "<", Color.white, TextAlignmentOptions.Center, 4f);
                Fill(q, 70.5f, 10f, 4.5f, 30f, off, 3); Word(q, 70.5f, 10f, 4.5f, 30f, ">", Color.white, TextAlignmentOptions.Center, 4f);
            }
            Hand(q, 45.8f, 46.8f, 0.7f);
            _moving.Add(t => { all.anchoredPosition = new Vector2(1.6f * p.U * Mathf.Sin(t * 1.3f), -0.6f * p.U * (1f + Mathf.Sin(t * 1.9f))); });
        }

        private void OnyxPicture(Pic p)
        {
            Color blue = C(79, 124, 255);
            Fill(p, 7f, 4f, 86f, 48f, C(20, 21, 25), 10);
            Fill(p, 7f, 4f, 21f, 48f, C(26, 27, 32), 10);
            Fill(p, 10f, 7f, 5f, 5f, blue, 5); Fill(p, 17f, 8.7f, 8f, 1.6f, White(0.8f), 2);
            Glide(p, Fill(p, 9f, 15.5f, 17f, 5f, White(0.1f), 5), 9f, 15.5f, 6.2f, 5);
            for (int i = 0; i < 5; i++) Fill(p, 11.5f, 17.3f + i * 6.2f, 10f, 1.4f, White(0.55f), 2);
            for (int i = 0; i < 4; i++)
            {
                float x = 31f + i % 2 * 30f, y = 8f + i / 2 * 21.5f;
                Fill(p, x, y, 28.5f, 20f, C(29, 31, 37), 7);
                Fill(p, x + 2.5f, y + 2.6f, 11f, 1.6f, White(0.8f), 2);
                for (int r = 0; r < 2; r++)
                {
                    Fill(p, x + 2.5f, y + 8.8f + r * 5.4f, 11f, 1.3f, White(0.35f), 2);
                    Switch(p, x + 19f, y + 7.6f + r * 5.4f, blue, i * 2 + r);
                }
            }
        }

        /// <summary>Dear ImGui: 0 = Simple mode, then the skins, in each skin's own colours.</summary>
        private void ImGuiPicture(Pic p, int look)
        {
            ImGuiSkin skin = look > 1 ? ImGuiSkin.At(look - 1) : null;
            bool simple = look == 0;
            Color bg = skin != null ? skin.Bg : simple ? C(15, 15, 15) : C(24, 25, 33);
            Color bar = skin != null ? skin.Bar : simple ? C(41, 74, 122) : C(32, 34, 45);
            Color panel = skin != null ? skin.PanelBg : simple ? bg : C(33, 35, 47);
            Color accent = skin != null && skin.HasAccent ? skin.Accent : simple ? C(66, 150, 250) : C(124, 108, 255);
            Color text = skin != null ? skin.Text : C(235, 235, 235);
            Color frame = skin != null ? skin.FrameBg : simple ? C(41, 74, 122, 138) : C(20, 21, 28);
            // Some skins keep colours see-through over the game: solid enough to read here.
            bg.a = Mathf.Max(bg.a, 0.9f); text.a = 1f; accent.a = 1f; bar.a = Mathf.Max(bar.a, 0.6f);
            int round = simple ? 0 : skin != null ? Mathf.RoundToInt(Mathf.Clamp(skin.Round, 0f, 10f)) : 9;

            Fill(p, 9f, 4f, 82f, 48f, bg, round);
            Fill(p, 9f, 4f, 82f, 6f, bar, round);
            Word(p, 11.5f, 4f, 50f, 6f, simple ? "Nonsense" : SkinTitle(look), text, TextAlignmentOptions.MidlineLeft, 3.4f);

            if (simple || (skin != null && look % 2 == 1))
            {
                // Tabs along the top.
                for (int i = 0; i < 5; i++) Fill(p, 11f + i * 15.6f, 12f, 14.6f, 4.6f, frame, simple ? 0 : 4);
                RectTransform tab = Fill(p, 11f, simple ? 12f : 15.8f, 14.6f, simple ? 4.6f : 0.8f, accent, 0).rectTransform;
                float ty = simple ? 12f : 15.8f, at = 0f;
                _moving.Add(t => { at = Mathf.Lerp(at, Cycle(t, 5), 0.2f); MoveTo(p, tab, 11f + at * 15.6f, ty); });
                for (int i = 0; i < 5; i++) Fill(p, 13f + i * 15.6f, 13.6f, 9f, 1.3f, text, 1);
                ImGuiRows(p, 11f, 19f, 38f, panel, frame, accent, text, simple, 0);
                ImGuiRows(p, 51f, 19f, 38f, panel, frame, accent, text, simple, 4);
            }
            else
            {
                Fill(p, 9f, 10f, 20f, 42f, skin != null ? skin.Side : C(28, 30, 40), round);
                Glide(p, Fill(p, 9f, 13f, 1f, 5f, accent, 0), 9f, 13f, 6.4f, 6);
                for (int i = 0; i < 6; i++) Fill(p, 13f, 14.8f + i * 6.4f, 11f, 1.4f, text, 1);
                ImGuiRows(p, 31f, 13f, 28f, panel, frame, accent, text, false, 1);
                ImGuiRows(p, 61f, 13f, 28f, panel, frame, accent, text, false, 5);
            }
        }

        private void ImGuiRows(Pic p, float x, float y, float w, Color panel, Color frame, Color accent, Color text, bool simple, int seed)
        {
            float h = 50f - y;
            if (!simple) Fill(p, x, y, w, h, panel, 4);
            int rows = Mathf.FloorToInt((h - 9f) / 5.6f);
            for (int i = 0; i < rows; i++)
            {
                float ry = y + 2.4f + i * 5.6f;
                Fill(p, x + 2f, ry, 3.4f, 3.4f, frame, simple ? 0 : 2);
                Image tick = Fill(p, x + 2.7f, ry + 0.7f, 2f, 2f, accent, 0);
                Blink(tick, new Color(accent.r, accent.g, accent.b, 0f), accent, i + seed);
                Fill(p, x + 7.5f, ry + 1.1f, Mathf.Min(w - 10f, 10f + (i * 5 + seed) % 8), 1.3f, text, 1);
            }
            float sy = y + h - 5.2f, sw = w - 4f;
            Fill(p, x + 2f, sy, sw, 3f, frame, simple ? 0 : 3);
            RectTransform bar = Fill(p, x + 2f, sy, sw * 0.5f, 3f, accent, simple ? 0 : 3).rectTransform;
            _moving.Add(t => bar.sizeDelta = new Vector2(sw * (0.5f + 0.35f * Mathf.Sin(t * 1.1f + seed)) * p.U, 3f * p.U));
        }

        // ---------------------------------------------------------------
        // Hand / world / notifications
        // ---------------------------------------------------------------
        /// <summary>A gorilla-like fist seen from the back.</summary>
        private void Hand(Pic p, float x, float y, float s)
        {
            Color fur = C(92, 74, 62), skin = C(58, 47, 41);
            Fill(p, x + 2.5f * s, y + 5f * s, 7f * s, 9f * s, fur, 6);
            Fill(p, x, y + 1.5f * s, 12f * s, 8f * s, fur, 10);
            for (int i = 0; i < 4; i++) Fill(p, x + (0.4f + i * 2.9f) * s, y, 2.5f * s, 4.4f * s, skin, 5);
        }

        private void MiniMenu(Pic p, float x, float y)
        {
            Fill(p, x, y, 30f, 24f, C(36, 38, 54), 9);
            Edge(p, x, y, 30f, 24f, White(0.2f), 9, 2);
            for (int i = 0; i < 3; i++)
            {
                Fill(p, x + 3f, y + 4.6f + i * 6.4f, 12f, 1.6f, White(0.7f), 2);
                Switch(p, x + 20f, y + 3.6f + i * 6.4f, Accent, i);
            }
        }

        private void PlacePicture(Pic p, bool hand)
        {
            Ground(p);
            if (hand)
            {
                RectTransform all = NonsenseUI.TopLeft("Held", p.Root, 0f, 0f, 100f * p.U, p.Hu * p.U);
                var q = new Pic { Root = all, U = p.U, Hu = p.Hu };
                MiniMenu(q, 35f, 12f);
                Hand(q, 44f, 38f, 1.1f);
                _moving.Add(t => all.anchoredPosition = new Vector2(13f * p.U * Mathf.Sin(t * 1.4f), -(2f + 2f * Mathf.Sin(t * 2.1f)) * p.U));
                return;
            }
            Fill(p, 37f, 52.5f, 26f, 1.6f, new Color(0f, 0f, 0f, 0.35f), 4);
            MiniMenu(p, 35f, 14f);
            RectTransform free = NonsenseUI.TopLeft("Hand", p.Root, 0f, 0f, 20f * p.U, 20f * p.U);
            Hand(new Pic { Root = free, U = p.U, Hu = p.Hu }, 0f, 0f, 1.1f);
            _moving.Add(t => MoveTo(p, free, 43f + 30f * Mathf.Sin(t * 1.4f), 44f + 2f * Mathf.Sin(t * 2.1f)));
        }

        private void NotifyPicture(Pic p, bool hand)
        {
            Ground(p);
            RectTransform arm = NonsenseUI.TopLeft("Hand", p.Root, 0f, 0f, 60f * p.U, 40f * p.U);
            var q = new Pic { Root = arm, U = p.U, Hu = p.Hu };
            Hand(q, 14f, 14f, 1.1f);
            _moving.Add(t => MoveTo(p, arm, 26f + 13f * Mathf.Sin(t * 1.4f), 26f + 2f * Mathf.Sin(t * 2.1f)));

            // The card pops in, waits and goes again.
            Pic host = hand ? q : p;
            RectTransform holder = NonsenseUI.TopLeft("Toast", host.Root, (hand ? 2f : 60f) * p.U, (hand ? 0f : p.Hu - 17f) * p.U, 37f * p.U, 12f * p.U);
            CanvasGroup group = holder.gameObject.AddComponent<CanvasGroup>();
            var card = new Pic { Root = holder, U = p.U, Hu = 12f };
            Fill(card, 0f, 0f, 37f, 12f, C(38, 40, 56), 9);
            Fill(card, 0f, 0f, 1.2f, 12f, Accent, 3);
            Icon(3.4f * p.U, 3.4f * p.U, 5f * p.U, NonsenseIcon.Bell, Lighter(Accent, 0.3f), holder);
            Fill(card, 11f, 3.4f, 17f, 1.8f, White(0.9f), 2);
            Fill(card, 11f, 7f, 22f, 1.4f, White(0.4f), 2);
            _moving.Add(t =>
            {
                float loop = Mathf.Repeat(t, 3.2f);
                float k = Mathf.Clamp01(Mathf.Min(loop / 0.3f, (3f - loop) / 0.3f));
                group.alpha = k;
                float s = 0.85f + 0.15f * k;
                holder.localScale = new Vector3(s, s, 1f);
            });
        }

        private void Ground(Pic p)
        {
            Sprite(0f, 0f, 100f * p.U, p.Hu * p.U * 0.72f, NonsenseSprites.Gradient("setup_sky", C(52, 84, 130), C(110, 146, 170)), White(0.55f), Image.Type.Simple, p.Root);
            Fill(p, 0f, p.Hu * 0.72f, 100f, p.Hu * 0.28f, C(46, 78, 52), 0);
            for (int i = 0; i < 4; i++) Fill(p, 6f + i * 27f, p.Hu * 0.2f, 4f, p.Hu * 0.54f, C(64, 50, 42, 170), 3);
        }
    }
}
