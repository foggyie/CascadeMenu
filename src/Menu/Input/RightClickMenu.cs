using System;
using System.Collections.Generic;
using NonsenseMenu.Menu.Skins;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// The right-click menu on PC: a small pop-up at the mouse with actions for
    /// whatever was right-clicked (a mod: on / off, settings, bind a key, copy
    /// the name; a value: next / previous; anywhere: back, recenter, close).
    /// One shared pop-up drawn on top of every menu style; menus check
    /// <see cref="Busy"/> so a click on the pop-up never reaches them too.
    /// </summary>
    internal sealed class RightClickMenu : MonoBehaviour
    {
        internal sealed class Item
        {
            public string Label;
            public Action Run;
            public bool Danger;
            /// <summary>A thin line instead of a row.</summary>
            public bool Separator;
        }

        private const float Width = 236f, RowH = 30f, TitleH = 28f, Pad = 6f;

        private static RightClickMenu _inst;
        private static int _closedFrame = -10;

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _panel;
        private readonly List<KeyValuePair<Rect, Item>> _rows = new List<KeyValuePair<Rect, Item>>();
        private readonly List<Image> _rowImages = new List<Image>();
        private int _hover = -1;
        private bool _open;
        private int _openedFrame;

        internal static bool IsOpen { get { return _inst != null && _inst._open; } }

        /// <summary>Open, or closed this frame or the last: menus ignore the mouse then.</summary>
        internal static bool Busy { get { return IsOpen || Time.frameCount - _closedFrame <= 1; } }

        internal static void Close()
        {
            if (_inst == null || !_inst._open) return;
            _inst._open = false;
            _inst._panel.gameObject.SetActive(false);
            _closedFrame = Time.frameCount;
        }

        /// <summary>Opens the pop-up at the mouse. Rows with no action are skipped.</summary>
        internal static void Show(string title, List<Item> items)
        {
            if (items == null || items.Count == 0 || Mouse.current == null) return;
            if (_inst == null)
            {
                var go = new GameObject("NonsenseRightClickMenu");
                if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                _inst = go.AddComponent<RightClickMenu>();
                _inst.Build();
            }
            _inst.Open(title, items);
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32760;
            _scaler = gameObject.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _panel = NonsenseUI.Rect("Panel", transform);
            _panel.anchorMin = _panel.anchorMax = Vector2.zero;
            _panel.pivot = new Vector2(0f, 1f);
            _panel.gameObject.SetActive(false);
        }

        private float Scale { get { return Mathf.Clamp(Screen.height / 1080f, 0.75f, 2f); } }

        private void Open(string title, List<Item> items)
        {
            for (int i = _panel.childCount - 1; i >= 0; i--) Destroy(_panel.GetChild(i).gameObject);
            _rows.Clear();
            _rowImages.Clear();
            _hover = -1;

            var list = new List<Item>();
            foreach (Item it in items)
            {
                if (it == null) continue;
                if (it.Separator) { if (list.Count > 0 && !list[list.Count - 1].Separator) list.Add(it); continue; }
                if (it.Run != null && !string.IsNullOrEmpty(it.Label)) list.Add(it);
            }
            while (list.Count > 0 && list[list.Count - 1].Separator) list.RemoveAt(list.Count - 1);
            if (list.Count == 0) return;

            bool hasTitle = !string.IsNullOrEmpty(title);
            float h = Pad * 2f + (hasTitle ? TitleH : 0f);
            foreach (Item it in list) h += it.Separator ? 9f : RowH;

            _scaler.scaleFactor = Scale;
            _panel.sizeDelta = new Vector2(Width, h);

            // Shadow, body and edge on separate nodes (one Graphic per node).
            RectTransform shadow = NonsenseUI.TopLeft("Shadow", _panel, -14f, -10f, Width + 28f, h + 30f);
            NonsenseUI.Image(shadow, NonsenseSprites.Shadow(14, 16), new Color(0f, 0f, 0f, 0.55f)).raycastTarget = false;
            RectTransform body = NonsenseUI.TopLeft("Body", _panel, 0f, 0f, Width, h);
            NonsenseUI.Image(body, NonsenseSprites.Rounded(10), new Color(0.11f, 0.115f, 0.135f, 0.98f)).raycastTarget = false;
            RectTransform edge = NonsenseUI.TopLeft("Edge", _panel, 0f, 0f, Width, h);
            NonsenseUI.Image(edge, NonsenseSprites.Outline(10, 1), new Color(1f, 1f, 1f, 0.1f)).raycastTarget = false;

            float y = Pad;
            if (hasTitle)
            {
                Label(title, 13f, new Color(0.6f, 0.63f, 0.7f), 14f, y, Width - 28f, TitleH, true);
                y += TitleH;
            }
            foreach (Item it in list)
            {
                if (it.Separator)
                {
                    RectTransform line = NonsenseUI.TopLeft("Sep", _panel, 10f, y + 4f, Width - 20f, 1f);
                    NonsenseUI.Image(line, NonsenseSprites.White(), new Color(1f, 1f, 1f, 0.08f), Image.Type.Simple).raycastTarget = false;
                    y += 9f;
                    continue;
                }
                RectTransform row = NonsenseUI.TopLeft("Row", _panel, Pad, y, Width - Pad * 2f, RowH);
                Image bg = NonsenseUI.Image(row, NonsenseSprites.Rounded(6), new Color(1f, 1f, 1f, 0f));
                bg.raycastTarget = false;
                Label(it.Label, 15f, it.Danger ? new Color(1f, 0.45f, 0.45f) : new Color(0.93f, 0.94f, 0.97f), 16f, y, Width - 32f, RowH, false);
                _rows.Add(new KeyValuePair<Rect, Item>(new Rect(Pad, y, Width - Pad * 2f, RowH), it));
                _rowImages.Add(bg);
                y += RowH;
            }

            // At the mouse, kept on screen.
            float s = Scale;
            Vector2 m = Mouse.current.position.ReadValue() / s;
            float sw = Screen.width / s, sh = Screen.height / s;
            float x = Mathf.Clamp(m.x + 2f, 4f, Mathf.Max(4f, sw - Width - 4f));
            float top = m.y - 2f;
            if (top - h < 4f) top = Mathf.Min(sh - 4f, m.y + h);
            _panel.anchoredPosition = new Vector2(x, top);
            _panel.gameObject.SetActive(true);
            _panel.SetAsLastSibling();
            _open = true;
            _openedFrame = Time.frameCount;
        }

        private void Label(string text, float size, Color color, float x, float y, float w, float h, bool bold)
        {
            TextMeshProUGUI t = NonsenseUI.Label(_panel, "Text", text, size, color, x, y, w, h, TextAlignmentOptions.MidlineLeft, bold);
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void Update()
        {
            if (!_open) return;
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            if (mouse == null) { Close(); return; }
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { Close(); return; }
            if (NonsenseMenuBehaviour.IsVrActive()) { Close(); return; }

            // Mouse in panel units from the panel's top-left.
            Vector2 m = mouse.position.ReadValue() / Scale;
            Vector2 p = new Vector2(m.x - _panel.anchoredPosition.x, _panel.anchoredPosition.y - m.y);
            bool inside = p.x >= 0f && p.y >= 0f && p.x <= _panel.sizeDelta.x && p.y <= _panel.sizeDelta.y;

            int hover = -1;
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Key.Contains(p)) { hover = i; break; }
            if (hover != _hover)
            {
                if (_hover >= 0 && _hover < _rowImages.Count) _rowImages[_hover].color = new Color(1f, 1f, 1f, 0f);
                _hover = hover;
                if (_hover >= 0) _rowImages[_hover].color = _rows[_hover].Value.Danger ? new Color(0.9f, 0.25f, 0.3f, 0.35f) : new Color(0.3f, 0.52f, 1f, 0.55f);
            }

            if (Time.frameCount == _openedFrame) return;
            bool left = mouse.leftButton.wasPressedThisFrame;
            bool right = mouse.rightButton.wasPressedThisFrame;
            if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f && !inside) { Close(); return; }
            if (!left && !right) return;
            if (!inside) { Close(); return; }
            if (left && hover >= 0)
            {
                Action run = _rows[hover].Value.Run;
                Close();
                MenuEvents.RaiseClicked();
                try { run(); } catch (Exception e) { Plugin.Log?.LogWarning("Right-click menu: " + e.Message); }
            }
        }

        // -----------------------------------------------------------------
        // Common item lists
        // -----------------------------------------------------------------
        internal static Item Row(string label, Action run, bool danger = false) { return new Item { Label = label, Run = run, Danger = danger }; }
        internal static Item Line() { return new Item { Separator = true }; }

        /// <summary>"Menu style..." that opens the list of every style (switches on click).</summary>
        internal static Item StyleRow(NonsenseMenuBehaviour menu)
        {
            return Row("Menu style...", () =>
            {
                var styles = new List<Item>();
                int current = menu != null && menu.Config != null ? menu.Config.MenuStyle.Value : -1;
                for (int i = 0; i < MenuStyles.Names.Length; i++)
                {
                    int style = i;
                    styles.Add(Row(MenuStyles.Names[i] + (i == current ? "  (in use)" : ""), () => { if (menu != null && style != current) menu.SetMenuStyle(style); }));
                }
                Show("Menu style", styles);
            });
        }

        /// <summary>
        /// Actions for a mod. <paramref name="toggle"/> runs the row's own click
        /// (null = switch it through the registry); <paramref name="settings"/>
        /// opens its settings in this menu style (null = the usual place).
        /// </summary>
        internal static List<Item> ForMod(NonsenseMenuBehaviour menu, Mod mod, Action toggle, Action settings)
        {
            var items = new List<Item>();
            if (mod == null) return items;
            if (mod.isToggle)
                items.Add(Row(mod.Enabled ? "Turn off" : "Turn on", toggle ?? (() => ModRegistry.SetEffect(mod, !mod.Enabled))));
            else
                items.Add(Row("Run", toggle ?? (() => mod.Execute())));
            if (mod.HasSettings) items.Add(Row("Settings…", settings ?? (() => ShowSettings(menu, mod))));
            if (menu != null) items.Add(Row("Bind a key…", () => menu.BeginRebind("mod:" + mod.GetType().Name)));
            if (mod.Key != Key.None) items.Add(Row("Clear key (" + Keybinds.Name(mod.Key) + ")", () => ModRegistry.SetKey(mod, Key.None)));
            items.Add(Row("Copy name", () => GUIUtility.systemCopyBuffer = mod.Name));
            return items;
        }

        /// <summary>Actions for a value you step through.</summary>
        internal static List<Item> ForValue(Action dec, Action inc, Action click)
        {
            var items = new List<Item>();
            if (inc != null) items.Add(Row("Next  ›", inc));
            if (dec != null) items.Add(Row("‹  Previous", dec));
            if (inc == null && dec == null && click != null) items.Add(Row("Change", click));
            return items;
        }

        /// <summary>Actions for one row of a simple menu (mod, value or button).</summary>
        internal static List<Item> ForLine(NonsenseMenuBehaviour menu, PageLine line, Action settings, out string title)
        {
            title = null;
            if (line == null) return new List<Item>();
            Mod mod = line.Kind == LineKind.On || line.Kind == LineKind.Off || line.Kind == LineKind.Action ? ModRegistry.Find(line.Label) : null;
            if (mod != null)
            {
                title = mod.Name;
                return ForMod(menu, mod, line.Click, settings);
            }
            title = line.Label;
            if (line.Kind == LineKind.Value) return ForValue(line.Dec, line.Inc, line.Click);
            var items = new List<Item>();
            if (line.Click != null)
                items.Add(Row(line.Kind == LineKind.On || line.Kind == LineKind.Off ? (line.On ? "Turn off" : "Turn on") : "Select", line.Click));
            if (!string.IsNullOrEmpty(line.Label)) items.Add(Row("Copy text", () => GUIUtility.systemCopyBuffer = line.Label));
            return items;
        }

        /// <summary>A mod's settings wherever they can show: the open window / ImGui, else a pop-out.</summary>
        internal static void ShowSettings(NonsenseMenuBehaviour menu, Mod mod)
        {
            if (menu == null || mod == null) return;
            if (menu.WindowOpen || ImGuiMenu.ImGuiBridge.IsOpen) { menu.OpenModSettings(mod); return; }
            if (PageLines.PopOut != null)
            {
                NonsensePage page = SettingsTidy.Apply(menu, mod, ModRegistry.BuildSettingsPage(menu, mod));
                if (page != null) PageLines.PopOut(page);
            }
        }
    }
}
