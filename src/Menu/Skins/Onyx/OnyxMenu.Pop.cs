using System;
using System.Globalization;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NonsenseMenu.Menu.Skins
{
    internal sealed partial class OnyxMenu
    {
        private enum Pop { None, List, Color, Keys }

        private Pop _pop = Pop.None;
        private bool _buildingPop;
        private TextEdit _edit;

        // List (dropdowns, config menus).
        private string _listTitle;
        private string[] _listOptions;
        private int _listSel;
        private Action<int> _listPick;
        private Rect _listAnchor;

        // Colour picker.
        private string _colTitle;
        private float _colH, _colS, _colV;
        private Action<Color> _colSet;

        private static readonly Color[] Presets =
        {
            new Color(1f, 1f, 1f), new Color(0.1f, 0.1f, 0.12f), new Color(0.94f, 0.27f, 0.27f), new Color(0.96f, 0.62f, 0.04f),
            new Color(0.98f, 0.85f, 0.2f), new Color(0.13f, 0.77f, 0.37f), new Color(0.13f, 0.72f, 0.81f), new Color(0.31f, 0.49f, 1f),
            new Color(0.55f, 0.36f, 0.96f), new Color(0.93f, 0.28f, 0.6f)
        };

        private void ClosePop()
        {
            if (_pop == Pop.Keys) _edit = null;
            _pop = Pop.None;
            _dirty = true;
        }

        private string PopSignature()
        {
            switch (_pop)
            {
                case Pop.List: return "L" + _listTitle + _listSel;
                case Pop.Color: return "C" + _colH.ToString("0.000", CultureInfo.InvariantCulture) + _colS.ToString("0.000", CultureInfo.InvariantCulture) + _colV.ToString("0.000", CultureInfo.InvariantCulture);
                case Pop.Keys: return _edit != null ? "K" + _edit.Title + "=" + _edit.Text + (_edit.Shift ? "^" : "") : "K";
                default: return "";
            }
        }

        private void OpenChoice(PageLine line, Rect box)
        {
            if (line == null || line.Options == null || line.Choose == null) return;
            int sel = 0;
            try { sel = line.Selected != null ? line.Selected() : 0; } catch { }
            Action<int> choose = line.Choose;
            OpenList(line.Label, line.Options, sel, i => { try { choose(i); } catch { } _cardCache.Remove("menu"); }, box);
        }

        private void OpenList(string title, string[] options, int selected, Action<int> pick, Rect anchor)
        {
            if (options == null || options.Length == 0) return;
            _listTitle = title;
            _listOptions = options;
            _listSel = selected;
            _listPick = pick;
            _listAnchor = anchor;
            _pop = Pop.List;
            _dirty = true;
        }

        private void OpenColor(string title, Func<Color> get, Action<Color> set)
        {
            if (get == null || set == null) return;
            Color c = Color.white;
            try { c = get(); } catch { }
            Color.RGBToHSV(c, out _colH, out _colS, out _colV);
            _colTitle = title;
            _colSet = set;
            _pop = Pop.Color;
            _dirty = true;
        }

        private void ApplyColor()
        {
            Color c = Color.HSVToRGB(_colH, _colS, _colV);
            try { _colSet?.Invoke(c); } catch { }
        }

        private void BuildPop(Pal p)
        {
            if (_pop == Pop.None) return;
            _buildingPop = true;
            try
            {
                // A soft backdrop: pressing it closes the pop-up.
                Image back = NonsenseUI.Image(NonsenseUI.TopLeft("Backdrop", _popRoot, 0f, 0f, W, H), NonsenseSprites.Rounded(18), new Color(0f, 0f, 0f, 0.28f));
                AddHit(0f, 0f, W, H, () => { if (_pop == Pop.Keys) FinishKeys(false); else ClosePop(); }, back, back.color, back.color);
                switch (_pop)
                {
                    case Pop.List: BuildList(p); break;
                    case Pop.Color: BuildColor(p); break;
                    case Pop.Keys: BuildKeys(p); break;
                }
            }
            finally { _buildingPop = false; }
        }

        private void Box(Pal p, string name, float x, float y, float w, float h)
        {
            NonsenseUI.Image(NonsenseUI.TopLeft(name + "Sh", _popRoot, x, y + 4f, w, h), NonsenseSprites.Rounded(14), new Color(0f, 0f, 0f, 0.3f));
            NonsenseUI.Image(NonsenseUI.TopLeft(name + "E", _popRoot, x - 1f, y - 1f, w + 2f, h + 2f), NonsenseSprites.Rounded(14), p.Edge);
            Image fill = NonsenseUI.Image(NonsenseUI.TopLeft(name, _popRoot, x, y, w, h), NonsenseSprites.Rounded(13), p.Side);
            // Pressing the box itself does nothing (so it doesn't fall through to the backdrop).
            AddHit(x, y, w, h, null, fill, p.Side, p.Side);
        }

        private void BuildList(Pal p)
        {
            string[] options = _listOptions;
            int n = options.Length;
            const float rowH = 38f, head = 34f;
            int perCol = Mathf.Min(n, 12);
            int cols = Mathf.CeilToInt(n / (float)perCol);
            float colW = Mathf.Max(_listAnchor.width, 230f);
            float w = cols * colW + 12f, h = head + perCol * rowH + 10f;
            float x = Mathf.Clamp(_listAnchor.x, 10f, W - w - 10f);
            float y = _listAnchor.yMax + 6f;
            if (y + h > H - 10f) y = Mathf.Max(10f, _listAnchor.y - h - 6f);
            if (y + h > H - 10f) y = Mathf.Max(10f, H - h - 10f);
            Box(p, "List", x, y, w, h);
            Lbl(_popRoot, "ListT", Esc(_listTitle), 11f, p.Faint, x + 14f, y + 8f, w - 28f, 20f, TextAlignmentOptions.MidlineLeft, true);
            Color acc = Accent;
            for (int i = 0; i < n; i++)
            {
                int col = i / perCol, row = i % perCol;
                float ox = x + 6f + col * colW, oy = y + head + row * rowH;
                bool sel = i == _listSel;
                Color bg = sel ? new Color(acc.r, acc.g, acc.b, 0.16f) : new Color(p.Hover.r, p.Hover.g, p.Hover.b, 0f);
                Image img = NonsenseUI.Image(NonsenseUI.TopLeft("LI" + i, _popRoot, ox, oy, colW, rowH - 4f), NonsenseSprites.Rounded(8), bg);
                Lbl(_popRoot, "LIT" + i, Esc(options[i]), 13f, sel ? acc : p.Text, ox + 12f, oy, colW - 44f, rowH - 4f, TextAlignmentOptions.MidlineLeft, sel);
                if (sel) Icon(_popRoot, "LIC" + i, OnyxArt.Check(), ox + colW - 30f, oy + 9f, 16f, acc);
                int index = i;
                Action<int> pick = _listPick;
                AddHit(ox, oy, colW, rowH - 4f, () => { ClosePop(); pick?.Invoke(index); }, img, bg, sel ? bg : p.Hover);
            }
        }

        private void BuildColor(Pal p)
        {
            const float w = 420f, h = 372f;
            float x = (W - w) * 0.5f + SideW * 0.5f, y = (H - h) * 0.5f;
            Box(p, "Col", x, y, w, h);
            Lbl(_popRoot, "ColT", Esc(_colTitle), 14f, p.Text, x + 16f, y + 12f, w - 32f, 22f, TextAlignmentOptions.MidlineLeft, true);

            // Saturation / brightness square and the hue bar.
            float sx = x + 16f, sy = y + 46f, ss = 230f;
            NonsenseUI.Image(NonsenseUI.TopLeft("ColSV", _popRoot, sx, sy, ss, ss), OnyxArt.SvSquare(_colH), Color.white, Image.Type.Simple);
            float kx = sx + _colS * ss, ky = sy + (1f - _colV) * ss;
            NonsenseUI.Image(NonsenseUI.TopLeft("ColK", _popRoot, kx - 9f, ky - 9f, 18f, 18f), OnyxArt.Ring(), Color.white, Image.Type.Simple);
            _hits.Add(new Hit { X = sx, Y = sy, Bw = ss, Bh = ss, InPop = true, Drag = (fx, fy) => { _colS = fx; _colV = 1f - fy; ApplyColor(); } });

            float hx = sx + ss + 14f, hw = 26f;
            NonsenseUI.Image(NonsenseUI.TopLeft("ColH", _popRoot, hx, sy, hw, ss), OnyxArt.HueBar(), Color.white, Image.Type.Simple);
            NonsenseUI.Image(NonsenseUI.TopLeft("ColHK", _popRoot, hx - 3f, sy + _colH * ss - 3f, hw + 6f, 6f), NonsenseSprites.Rounded(3), Color.white);
            _hits.Add(new Hit { X = hx - 6f, Y = sy, Bw = hw + 12f, Bh = ss, InPop = true, Drag = (fx, fy) => { _colH = Mathf.Clamp(fy, 0f, 0.999f); ApplyColor(); } });

            // Preview, hex and quick colours.
            Color now = Color.HSVToRGB(_colH, _colS, _colV);
            float px = hx + hw + 16f, pw = x + w - 16f - px;
            NonsenseUI.Image(NonsenseUI.TopLeft("ColP", _popRoot, px, sy, pw, 70f), NonsenseSprites.Rounded(10), now);
            Lbl(_popRoot, "ColHex", "#" + ColorUtility.ToHtmlStringRGB(now), 13f, p.Text, px, sy + 76f, pw, 22f, TextAlignmentOptions.Center, true);
            for (int i = 0; i < Presets.Length; i++)
            {
                float bx = px + (i % 2) * (pw * 0.5f + 2f), by = sy + 106f + (i / 2) * 25f;
                Color c = Presets[i];
                Image sw = NonsenseUI.Image(NonsenseUI.TopLeft("ColPr" + i, _popRoot, bx, by, pw * 0.5f - 2f, 21f), NonsenseSprites.Rounded(5), c);
                AddHit(bx, by, pw * 0.5f - 2f, 21f, () => { Color.RGBToHSV(c, out _colH, out _colS, out _colV); ApplyColor(); }, sw, c, Color.Lerp(c, Color.white, 0.25f));
            }

            float dy = y + h - 52f;
            Image done = NonsenseUI.Image(NonsenseUI.TopLeft("ColD", _popRoot, x + w - 136f, dy, 120f, 36f), NonsenseSprites.Rounded(9), Accent);
            Lbl(_popRoot, "ColDT", "Done", 13f, Color.white, x + w - 136f, dy, 120f, 36f, TextAlignmentOptions.Center, true);
            AddHit(x + w - 136f, dy, 120f, 36f, ClosePop, done, done.color, Color.Lerp(done.color, Color.white, 0.15f));
            Lbl(_popRoot, "ColNote", "Drag in the square and the rainbow bar", 11f, p.Sub, x + 16f, dy, w - 170f, 36f, TextAlignmentOptions.MidlineLeft);
        }

        private void BuildKeys(Pal p)
        {
            TextEdit edit = _edit;
            if (edit == null) { _pop = Pop.None; return; }
            const float w = 780f, h = 470f;
            float x = (W - w) * 0.5f + SideW * 0.25f, y = (H - h) * 0.5f;
            Box(p, "Keys", x, y, w, h);
            Lbl(_popRoot, "KeysT", Esc(edit.Title), 13f, p.Sub, x + 18f, y + 12f, w - 36f, 20f, TextAlignmentOptions.MidlineLeft, true);
            Field(_popRoot, "KeysF", x + 16f, y + 38f, w - 32f, 50f, p);
            Lbl(_popRoot, "KeysFT", edit.Shown(AccentHexNow), 18f, edit.Empty ? p.Faint : p.Text, x + 30f, y + 38f, w - 60f, 50f, TextAlignmentOptions.MidlineLeft);

            const float gap = 7f, kh = 52f;
            float kx0 = x + 16f, kw0 = w - 32f, ky = y + 100f;
            string[] rows = TextEdit.Rows;
            int most = 1;
            foreach (string r in rows) most = Mathf.Max(most, r.Length);
            float kw = (kw0 - gap * (most - 1)) / most;
            for (int r = 0; r < rows.Length; r++)
            {
                string row = rows[r];
                float rowW = row.Length * kw + (row.Length - 1) * gap;
                float kx = kx0 + (kw0 - rowW) * 0.5f;
                for (int k = 0; k < row.Length; k++)
                {
                    Key(p, "K" + r + "_" + k, kx, ky, kw, kh, edit.Label(row[k]), row[k].ToString(), false);
                    kx += kw + gap;
                }
                ky += kh + gap;
            }
            float q = (kw0 - gap * 5f) / 6f;
            Key(p, "KSh", kx0, ky, q, kh, "Shift", "SHIFT", edit.Shift);
            Key(p, "KSp", kx0 + q + gap, ky, q * 2f + gap, kh, "Space", "SPACE", false);
            Key(p, "KDel", kx0 + 3f * (q + gap), ky, q, kh, "Delete", "DEL", false);
            Key(p, "KClr", kx0 + 4f * (q + gap), ky, q, kh, "Clear", "CLEAR", false);
            Color acc = Accent;
            float dx = kx0 + 5f * (q + gap);
            Image done = NonsenseUI.Image(NonsenseUI.TopLeft("KDone", _popRoot, dx, ky, q, kh), NonsenseSprites.Rounded(9), acc);
            Lbl(_popRoot, "KDoneT", "Done", 14f, Color.white, dx, ky, q, kh, TextAlignmentOptions.Center, true);
            AddHit(dx, ky, q, kh, () => FinishKeys(true), done, acc, Color.Lerp(acc, Color.white, 0.15f));
        }

        private void Key(Pal p, string name, float x, float y, float w, float h, string label, string key, bool on)
        {
            Color acc = Accent;
            Image img = on ? NonsenseUI.Image(NonsenseUI.TopLeft(name, _popRoot, x, y, w, h), NonsenseSprites.Rounded(9), acc) : Field(_popRoot, name, x, y, w, h, p);
            Lbl(_popRoot, name + "T", label, label.Length > 1 ? 13f : 17f, on ? Color.white : p.Text, x, y, w, h, TextAlignmentOptions.Center);
            AddHit(x, y, w, h, () => { if (_edit != null) { _edit.Press(key); _dirty = true; } }, img, img.color, on ? img.color : p.Hover);
        }
    }
}
