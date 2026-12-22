using System;
using System.Collections.Generic;
using GorillaLocomotion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Sandbox;
using NonsenseMenu.Menu.Skins;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// Alternate translucent vertical frosted-glass wrist & fingertip-dot menu ("Nonsense Glass Handheld").
    /// Features a soft glowing aura backdrop, rounded white-rimmed glass card, pill buttons,
    /// bottom pagination capsule, wrist mounting, and a physical fingertip pointer dot.
    /// </summary>
    internal sealed class NonsenseHandheldMenu : MonoBehaviour
    {
        private const int ButtonsPerPage = 8;
        private const float CardWidth = 310f;
        private const float CardHeight = 520f;
        private const float WorldScale = 0.00088f;

        private sealed class PillEntry
        {
            public string Label;
            public bool IsCategory;
            public Func<bool> IsOn;
            public Action OnClick;
            public Func<string> GetLabel;   // live label (values that change)
        }

        private sealed class ButtonSlot
        {
            public RectTransform Rect;
            public Image Bg;
            public Image Rim;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Chevron;
            public PillEntry Entry;
        }

        private NonsenseMenuBehaviour _menu;
        private MenuConfig _config;

        private bool _open;
        private string _category = "HOME";
        private int _pageIndex;

        private GameObject _rootObj;
        private Canvas _canvas;
        private RectTransform _cardRect;
        private Image _auraImg;
        private Image _cardBg;
        private TextMeshProUGUI _titleTxt;
        private TextMeshProUGUI _subTxt;
        private TextMeshProUGUI _badgeTxt;
        private TextMeshProUGUI _pageTxt;
        private RectTransform _prevZone;
        private RectTransform _nextZone;
        private RectTransform _backZone;
        private Image _backBg;
        private TextMeshProUGUI _backTxt;

        private readonly List<ButtonSlot> _slots = new List<ButtonSlot>(ButtonsPerPage);
        private readonly List<PillEntry> _currentEntries = new List<PillEntry>(32);

        // Search: query, on-card keyboard below the card.
        private string _query = string.Empty;
        private RectTransform _keyboard;
        private readonly List<KeyValuePair<RectTransform, string>> _keys = new List<KeyValuePair<RectTransform, string>>();
        private TextMeshProUGUI _queryTxt;
        private TextEdit _edit;   // a text box being typed into with the keys below the card

        // Live picture (ESP preview) beside the card.
        private Func<Texture> _image;
        private RawImage _imageRaw;

        private GameObject _dotObj;
        private Renderer _dotRenderer;
        private Sprite _auraSprite;

        private float _pokeCooldown;
        private bool _pokeHeld;   // a press happened: lift the finger off before the next one (shaky hands)
        private bool _prevWristTouch;
        private bool _prevMouseDown;
        private float _nextStateRefresh;

        private Vector3 _smoothPos;
        private Quaternion _smoothRot = Quaternion.identity;
        private bool _hasPose;

        internal bool IsOpen => _open;

        /// <summary>True while typing (search or a text box): mod keybinds stay quiet.</summary>
        internal bool IsTyping => _open && (_edit != null || _category == SearchCategory);

        internal void Initialize(NonsenseMenuBehaviour menu, MenuConfig config)
        {
            _menu = menu;
            _config = config;
        }

        internal void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open;

            if (_open)
            {
                EnsureBuilt();
                _rootObj.SetActive(true);
                EnsureDot();
                if (_dotObj != null) _dotObj.SetActive(XRSettings.isDeviceActive);
                _hasPose = false;
                RebuildEntries();
                ApplyThemeColors();
            }
            else
            {
                if (_rootObj != null) _rootObj.SetActive(false);
                if (_dotObj != null) _dotObj.SetActive(false);
            }
        }

        internal void Toggle()
        {
            SetOpen(!_open);
        }

        private void Update()
        {
            if (_config == null || _config.MenuStyle.Value != 1)
            {
                if (_open) SetOpen(false);
                return;
            }

            // Optional Wrist-Tap gesture toggle (touch opposite hand to menu wrist)
            if (_config.HandheldAttach.Value == 2 && XRSettings.isDeviceActive && GorillaTagger.Instance != null)
            {
                bool useRight = _config.MenuHand.Value == 1;
                Transform wrist = useRight ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
                Transform finger = useRight ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
                if (wrist != null && finger != null)
                {
                    float size = MenuAnchor.PlayerScale;
                    bool touching = Vector3.Distance(wrist.position + wrist.forward * (0.08f * size), finger.position) < 0.095f * size;
                    if (touching && !_prevWristTouch)
                    {
                        Toggle();
                    }
                    _prevWristTouch = touching;
                }
            }

            if (!_open || _rootObj == null) return;

            UpdatePlacement();
            UpdateDotAndInput();

            if (Time.unscaledTime >= _nextStateRefresh)
            {
                _nextStateRefresh = Time.unscaledTime + 0.2f;
                RefreshButtonStates();
            }

            if (_edit != null)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame) FinishText(false);
                else if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) FinishText(true);
                else _edit.ReadPc();
            }
            else if (_category == SearchCategory)
            {
                if (MenuSearch.ReadKeyboard(ref _query)) RebuildEntries();
            }
            else MenuSearch.Discard();
            UpdateImage();

            // Room / Enabled: things come and go, so rebuild the list now and then (same page kept).
            if ((_category == "Room" || _category == "Enabled") && Time.unscaledTime >= _nextRoomRefresh)
            {
                _nextRoomRefresh = Time.unscaledTime + 3f;
                int keep = _pageIndex;
                RebuildEntries();
                _pageIndex = keep;
                BindCurrentPage();
            }
        }

        private void UpdatePlacement()
        {
            bool useRight = _config != null && _config.MenuHand.Value == 1;
            int attach = _config != null ? _config.HandheldAttach.Value : 0;
            Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();

            Vector3 targetPos;
            Quaternion targetRot;

            if (XRSettings.isDeviceActive && attach != 1 && GorillaTagger.Instance != null)
            {
                Transform hand = useRight ? GorillaTagger.Instance.rightHandTransform : GorillaTagger.Instance.leftHandTransform;
                if (hand != null)
                {
                    if (attach == 2)
                    {
                        // Floating gently above the wrist, facing the player's eyes
                        targetPos = hand.position + Vector3.up * (0.24f * MenuAnchor.PlayerScale);
                        if (cam != null)
                        {
                            Vector3 look = targetPos - cam.transform.position;
                            targetRot = look.sqrMagnitude > 0.0001f
                                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                                : hand.rotation;
                        }
                        else targetRot = hand.rotation;
                    }
                    else
                    {
                        // Mounted neatly on the side/top of the wrist angled toward your gaze
                        Vector3 sideOffset = ((useRight ? -hand.right : hand.right) * 0.07f + hand.up * 0.14f + hand.forward * 0.04f) * MenuAnchor.PlayerScale;
                        targetPos = hand.position + sideOffset;
                        if (cam != null)
                        {
                            Vector3 look = targetPos - cam.transform.position;
                            targetRot = look.sqrMagnitude > 0.0001f
                                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                                : hand.rotation;
                        }
                        else targetRot = hand.rotation;
                    }
                }
                else
                {
                    GetFrontPose(cam, out targetPos, out targetRot);
                }
            }
            else
            {
                GetFrontPose(cam, out targetPos, out targetRot);
            }

            float scale = (_config != null ? _config.Scale.Value : 1f) * WorldScale;
            if (XRSettings.isDeviceActive) scale *= MenuAnchor.PlayerScale;

            if (!_hasPose)
            {
                _smoothPos = targetPos;
                _smoothRot = targetRot;
                _hasPose = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
                _smoothPos = Vector3.Lerp(_smoothPos, targetPos, t);
                _smoothRot = Quaternion.Slerp(_smoothRot, targetRot, t);
            }

            _rootObj.transform.position = _smoothPos;
            _rootObj.transform.rotation = _smoothRot;
            _rootObj.transform.localScale = Vector3.one * scale;
        }

        private static void GetFrontPose(Camera cam, out Vector3 pos, out Quaternion rot)
        {
            if (cam != null)
            {
                float size = MenuAnchor.PlayerScale;
                pos = cam.transform.position + (cam.transform.forward * 0.58f - cam.transform.up * 0.02f) * size;
                Vector3 look = pos - cam.transform.position;
                rot = Quaternion.LookRotation(look.normalized, Vector3.up);
            }
            else
            {
                pos = Vector3.forward * 0.6f;
                rot = Quaternion.identity;
            }
        }

        private void UpdateDotAndInput()
        {
            bool useRight = _config != null && _config.MenuHand.Value == 1;

            // VR fingertip dot poking
            if (XRSettings.isDeviceActive && GorillaTagger.Instance != null)
            {
                EnsureDot();
                Transform pointerHand = useRight ? GorillaTagger.Instance.leftHandTransform : GorillaTagger.Instance.rightHandTransform;
                if (pointerHand != null && _dotObj != null)
                {
                    _dotObj.SetActive(true);
                    float rigScale = MenuAnchor.PlayerScale;
                    Vector3 tipPos = pointerHand.position + pointerHand.forward * (0.055f * rigScale);
                    _dotObj.transform.position = tipPos;
                    _dotObj.transform.localScale = Vector3.one * (0.014f * rigScale);

                    // Convert fingertip world position into the glass card's local 2D plane
                    Vector3 local = _cardRect.InverseTransformPoint(tipPos);
                    // Within ~3.2cm of the glass surface (converted to canvas units)
                    float zThreshold = 0.032f * rigScale / Mathf.Max(0.0001f, _rootObj.transform.lossyScale.z);
                    // Steady Aim: one press per touch. The finger has to come back off
                    // the glass (a bit past the touch distance) before it can press again.
                    if (_pokeHeld && Mathf.Abs(local.z) > zThreshold * 1.6f) _pokeHeld = false;
                    if (!_pokeHeld && Mathf.Abs(local.z) <= zThreshold && Time.unscaledTime >= _pokeCooldown)
                    {
                        Vector2 local2D = new Vector2(local.x, local.y);
                        if (TryHitLocalPoint(local2D))
                        {
                            _pokeHeld = true;
                            _pokeCooldown = Time.unscaledTime + Mathf.Max(0.26f, SteadyAim.GuardSeconds);
                            try
                            {
                                GorillaTagger.Instance.StartVibration(!useRight, 0.25f, 0.04f);
                            }
                            catch { }
                        }
                    }
                }
            }
            else if (_dotObj != null)
            {
                _dotObj.SetActive(false);
            }

            // PC desktop click support so it works seamlessly on PC too
            if (Mouse.current != null)
            {
                bool down = Mouse.current.leftButton.isPressed;
                if (down && !_prevMouseDown && Time.unscaledTime >= _pokeCooldown)
                {
                    Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
                    if (cam != null)
                    {
                        Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
                        Plane plane = new Plane(_cardRect.forward, _cardRect.position);
                        if (plane.Raycast(ray, out float enter) && enter > 0f && enter < 10f)
                        {
                            Vector3 worldHit = ray.GetPoint(enter);
                            Vector3 local = _cardRect.InverseTransformPoint(worldHit);
                            if (TryHitLocalPoint(new Vector2(local.x, local.y)))
                            {
                                _pokeCooldown = Time.unscaledTime + 0.16f;
                            }
                        }
                    }
                }
                _prevMouseDown = down;
            }
        }

        private bool TryHitLocalPoint(Vector2 cardLocalPoint)
        {
            if (_keyboard != null && _keyboard.gameObject.activeSelf)
            {
                for (int k = 0; k < _keys.Count; k++)
                {
                    if (!ContainsLocal(_keys[k].Key, cardLocalPoint)) continue;
                    if (_edit != null) { _edit.Press(_keys[k].Value); return true; }
                    _query = MenuSearch.Press(_query, _keys[k].Value);
                    RebuildEntries();
                    return true;
                }
            }

            if (_backZone != null && _backZone.gameObject.activeSelf && ContainsLocal(_backZone, cardLocalPoint))
            {
                if (_edit != null) { FinishText(false); return true; }
                if (_group != null) _group = null;
                else _category = "HOME";
                _pageIndex = 0;
                RebuildEntries();
                return true;
            }

            if (_prevZone != null && ContainsLocal(_prevZone, cardLocalPoint))
            {
                int totalPages = Mathf.Max(1, Mathf.CeilToInt(_currentEntries.Count / (float)ButtonsPerPage));
                _pageIndex = (_pageIndex - 1 + totalPages) % totalPages;
                BindCurrentPage();
                return true;
            }

            if (_nextZone != null && ContainsLocal(_nextZone, cardLocalPoint))
            {
                int totalPages = Mathf.Max(1, Mathf.CeilToInt(_currentEntries.Count / (float)ButtonsPerPage));
                _pageIndex = (_pageIndex + 1) % totalPages;
                BindCurrentPage();
                return true;
            }

            for (int i = 0; i < _slots.Count; i++)
            {
                ButtonSlot slot = _slots[i];
                if (slot.Entry == null || !slot.Rect.gameObject.activeSelf) continue;
                if (ContainsLocal(slot.Rect, cardLocalPoint))
                {
                    try { slot.Entry.OnClick?.Invoke(); } catch { }
                    RefreshButtonStates();
                    return true;
                }
            }

            return false;
        }

        private bool ContainsLocal(RectTransform child, Vector2 cardLocalPoint)
        {
            // Transform point from _cardRect local space to child's local space
            Vector3 world = _cardRect.TransformPoint(new Vector3(cardLocalPoint.x, cardLocalPoint.y, 0f));
            Vector3 childLocal = child.InverseTransformPoint(world);
            return child.rect.Contains(new Vector2(childLocal.x, childLocal.y));
        }

        private void RebuildEntries()
        {
            _currentEntries.Clear();

            _image = null;
            if (_edit != null)
            {
                BuildEditEntries();
                _pageIndex = 0;
                BindCurrentPage();
                return;
            }
            if (_category == "HOME")
            {
                // The same main tabs as every other menu style (SimpleTabs).
                AddCategoryEntry(SearchCategory);
                foreach (string name in SimpleTabs.TabNames()) AddCategoryEntry(name);
                AddCategoryEntry("PropForge");
                AddDisconnect();
            }
            else if (_category == SearchCategory)
            {
                BuildSearchEntries();
            }
            else if (_category == "PropForge")
            {
                _currentEntries.Add(new PillEntry { Label = "Build Wall Block", OnClick = () => SandboxManager.SpawnProp(SandboxPropType.WallBlock) });
                _currentEntries.Add(new PillEntry { Label = "Build Floor Slab", OnClick = () => SandboxManager.SpawnProp(SandboxPropType.FloorSlab) });
                _currentEntries.Add(new PillEntry { Label = "Spawn Crate", OnClick = () => SandboxManager.SpawnProp(SandboxPropType.Crate) });
                _currentEntries.Add(new PillEntry { Label = "Spawn Trampoline", OnClick = () => SandboxManager.SpawnProp(SandboxPropType.Trampoline) });
                _currentEntries.Add(new PillEntry { Label = "Spawn Explosive Barrel", OnClick = () => SandboxManager.SpawnProp(SandboxPropType.ExplosiveBarrel) });
                _currentEntries.Add(new PillEntry { Label = "Spawn Ragdoll", OnClick = () => SandboxManager.SpawnProp(SandboxPropType.Ragdoll) });
                _currentEntries.Add(new PillEntry
                {
                    Label = "Tool: Physics Gun",
                    IsOn = () => SandboxManager.ActiveTool == SandboxToolMode.PhysicsGun,
                    OnClick = () => SandboxManager.ActiveTool = SandboxManager.ActiveTool == SandboxToolMode.PhysicsGun ? SandboxToolMode.None : SandboxToolMode.PhysicsGun
                });
                _currentEntries.Add(new PillEntry
                {
                    Label = "Tool: Build Placer",
                    IsOn = () => SandboxManager.ActiveTool == SandboxToolMode.ConstructionPlacer,
                    OnClick = () => SandboxManager.ActiveTool = SandboxManager.ActiveTool == SandboxToolMode.ConstructionPlacer ? SandboxToolMode.None : SandboxToolMode.ConstructionPlacer
                });
                _currentEntries.Add(new PillEntry { Label = "Clear All Props", OnClick = SandboxManager.ClearAll });
            }
            else
            {
                BuildTabEntries();
            }

            // A tab with nothing to show here (e.g. Mothership): point to the full menu.
            if (_currentEntries.Count == 0 && _category != "HOME")
            {
                _currentEntries.Add(new PillEntry
                {
                    Label = "Open in macOS menu",
                    OnClick = () => _menu?.SetMenuStyle(0)
                });
            }

            _pageIndex = 0;
            BindCurrentPage();
        }

        // -----------------------------------------------------------------
        // Main tabs: the same pages, sub-tabs and settings as Dear ImGui and
        // the macOS window (PageLines), as pills.
        // -----------------------------------------------------------------
        private const string HandheldGroup = "Handheld";
        private string _group;
        private float _nextRoomRefresh;
        private List<NonsensePage> _pages;
        private float _pagesAt = -100f;

        private List<NonsensePage> Pages()
        {
            float every = _category == "Room" || _category == "Enabled" ? 3f : 30f;
            if (_pages == null || Time.unscaledTime - _pagesAt > every)
            {
                try
                {
                    _pages = _menu != null ? _menu.BuildPagesForImGui() : null;
                    if (_pages != null && _config != null && !_config.SimpleTabs.Value) SimpleTabs.Apply(_pages);
                }
                catch (Exception exception) { Plugin.Log?.LogWarning("Handheld pages: " + exception.Message); }
                _pagesAt = Time.unscaledTime;
            }
            return _pages;
        }

        private int TabIndex()
        {
            for (int t = 0; t < SimpleTabs.Tabs.Length; t++)
                if (string.Equals(SimpleTabs.Tabs[t].Name, _category, StringComparison.OrdinalIgnoreCase)) return t;
            return -1;
        }

        private void BuildTabEntries()
        {
            NonsensePage page = PageLines.TabPage(Pages(), TabIndex());
            List<string> groups = PageLines.Groups(page);
            if (_category == "Settings") groups.Insert(0, HandheldGroup);

            // Several sub-tabs and none picked yet: list them.
            if (groups.Count >= 2 && _group == null)
            {
                foreach (string g in groups)
                {
                    string captured = g;
                    _currentEntries.Add(new PillEntry
                    {
                        Label = PageLines.Clean(g),
                        IsCategory = true,
                        OnClick = () =>
                        {
                            _group = captured;
                            _pageIndex = 0;
                            RebuildEntries();
                        }
                    });
                }
                return;
            }

            string group = groups.Count >= 2 ? _group : null;
            if (group == HandheldGroup)
            {
                BuildHandheldSettings();
                return;
            }
            if (_category == "Room") AddDisconnect();
            if (page == null) return;

            var lines = new List<PageLine>();
            PageLines.BuildEditable(page, group, lines);
            AddLinePills(lines);
        }

        private const string SearchCategory = "Search";

        private void OpenText(PageLine line)
        {
            TextEdit edit = TextEdit.From(line);
            if (edit == null) return;
            _edit = edit;
            RebuildEntries();
        }

        /// <summary>Done (saves the text) or Cancel / Back.</summary>
        private void FinishText(bool save)
        {
            if (save && _edit != null) _edit.Apply();
            _edit = null;
            RebuildEntries();
        }

        /// <summary>While typing, the buttons are Done, Cancel and Shift (the keys sit under the card).</summary>
        private void BuildEditEntries()
        {
            _currentEntries.Add(new PillEntry { Label = "Done (save)", OnClick = () => FinishText(true) });
            _currentEntries.Add(new PillEntry { Label = "Cancel", OnClick = () => FinishText(false) });
            _currentEntries.Add(new PillEntry
            {
                Label = "Shift (next letter capital)",
                IsOn = () => _edit != null && _edit.Shift,
                OnClick = () => { if (_edit != null) _edit.Press("SHIFT"); }
            });
            _currentEntries.Add(new PillEntry { Label = "Space", OnClick = () => { if (_edit != null) _edit.Press("SPACE"); } });
            foreach (string symbol in new[] { "-", "_", ".", "!", "?" })
            {
                string key = symbol;
                _currentEntries.Add(new PillEntry { Label = "Type  " + key, OnClick = () => { if (_edit != null) _edit.Press(key); } });
            }
        }

        /// <summary>Leave the lobby (only while in one).</summary>
        private void AddDisconnect()
        {
            NetworkSystem sys = NetworkSystem.Instance;
            if (sys == null || !sys.InRoom) return;
            _currentEntries.Add(new PillEntry
            {
                Label = "Disconnect",
                OnClick = () =>
                {
                    NetworkSystem net = NetworkSystem.Instance;
                    if (net != null && net.InRoom) net.ReturnToSinglePlayer();
                    RebuildEntries();
                }
            });
        }

        /// <summary>Search: the query on top (tap to clear), then every match from every page.</summary>
        private void BuildSearchEntries()
        {
            string q = _query.Trim();
            _currentEntries.Add(new PillEntry
            {
                Label = q.Length == 0 ? "Type below to search" : "Search: " + q + "   (tap to clear)",
                OnClick = () =>
                {
                    _query = string.Empty;
                    RebuildEntries();
                }
            });
            if (q.Length == 0) return;
            var lines = new List<PageLine>();
            MenuSearch.Find(Pages(), q, lines);
            if (lines.Count == 0)
            {
                _currentEntries.Add(new PillEntry { Label = "No matches" });
                return;
            }
            AddLinePills(lines);
        }

        private void AddLinePills(List<PageLine> lines)
        {
            foreach (PageLine line in lines)
            {
                if (line.Kind == LineKind.Image)
                {
                    if (_image == null) _image = line.Image;
                    continue;
                }
                if (line.Kind == LineKind.Header) continue; // slots are few: skip titles
                PageLine l = line;
                var entry = new PillEntry { Label = l.Label, OnClick = l.Click };
                if (l.TextSet != null)
                {
                    // A text box: opens the keys under the card to type into it.
                    entry.OnClick = () => OpenText(l);
                    entry.GetLabel = () =>
                    {
                        string v = l.TextGet != null ? l.TextGet() : string.Empty;
                        return string.IsNullOrEmpty(v) ? l.Label + ": (type)" : l.Label + ": " + PageLines.Clean(v);
                    };
                    entry.Label = entry.GetLabel();
                    _currentEntries.Add(entry);
                    continue;
                }
                switch (l.Kind)
                {
                    case LineKind.On:
                    case LineKind.Off:
                        entry.IsOn = () => l.On;
                        break;
                    case LineKind.Action:
                        entry.GetLabel = () =>
                        {
                            string v = l.ValueText;
                            return string.IsNullOrEmpty(v) || string.Equals(v, l.Label, StringComparison.OrdinalIgnoreCase) ? l.Label : l.Label + " · " + v;
                        };
                        break;
                    default:
                        entry.GetLabel = () =>
                        {
                            string v = l.ValueText;
                            return string.IsNullOrEmpty(v) ? l.Label : l.Label + ": " + v;
                        };
                        break;
                }
                if (entry.GetLabel != null) entry.Label = entry.GetLabel();
                _currentEntries.Add(entry);
            }
        }

        /// <summary>Settings → Handheld: options of this menu style itself.</summary>
        private void BuildHandheldSettings()
        {
                for (int si = 0; si < MenuStyles.Names.Length; si++)
                {
                    int style = si;
                    if (style == 1) continue;   // this one
                    _currentEntries.Add(new PillEntry
                    {
                        Label = "Style: " + MenuStyles.Names[si],
                        OnClick = () => _menu?.SetMenuStyle(style)
                    });
                }
                _currentEntries.Add(new PillEntry
                {
                    Label = "Swap Menu Hand (L/R)",
                    IsOn = () => _config != null && _config.MenuHand.Value == 1,
                    OnClick = () =>
                    {
                        if (_config != null) _config.MenuHand.Value = _config.MenuHand.Value == 0 ? 1 : 0;
                    }
                });
                _currentEntries.Add(new PillEntry
                {
                    Label = "Mount: " + MountLabel(),
                    OnClick = () =>
                    {
                        if (_config != null)
                        {
                            _config.HandheldAttach.Value = (_config.HandheldAttach.Value + 1) % 3;
                            RebuildEntries();
                        }
                    }
                });
                _currentEntries.Add(new PillEntry
                {
                    Label = "Aura Glow Halo",
                    IsOn = () => _config == null || _config.HandheldAura.Value,
                    OnClick = () =>
                    {
                        if (_config != null)
                        {
                            _config.HandheldAura.Value = !_config.HandheldAura.Value;
                            ApplyThemeColors();
                        }
                    }
                });
                _currentEntries.Add(new PillEntry
                {
                    Label = "Joystick Press to Open",
                    IsOn = () => _config != null && (_config.MenuOpenMode.Value == 1 || _config.MenuOpenMode.Value == 3),
                    OnClick = () =>
                    {
                        if (_config != null)
                            _config.MenuOpenMode.Value = _config.MenuOpenMode.Value == 1 ? 0 : 1;
                    }
                });
                _currentEntries.Add(new PillEntry
                {
                    Label = "Save Settings Now",
                    OnClick = () => _menu?.SaveAllSettings()
                });
                _currentEntries.Add(new PillEntry
                {
                    Label = "Panic Stop All Mods",
                    OnClick = () => ModRegistry.DisableAll()
                });
        }

        private string MountLabel()
        {
            int m = _config != null ? _config.HandheldAttach.Value : 0;
            return m == 1 ? "Floating" : (m == 2 ? "Wrist Tap" : "Wrist");
        }

        private void AddCategoryEntry(string cat)
        {
            _currentEntries.Add(new PillEntry
            {
                Label = cat,
                IsCategory = true,
                OnClick = () =>
                {
                    _category = cat;
                    _group = null;
                    _pageIndex = 0;
                    RebuildEntries();
                }
            });
        }

        private void BindCurrentPage()
        {
            int totalPages = Mathf.Max(1, Mathf.CeilToInt(_currentEntries.Count / (float)ButtonsPerPage));
            _pageIndex = Mathf.Clamp(_pageIndex, 0, totalPages - 1);

            if (_subTxt != null) _subTxt.text = _edit != null ? ("TYPE: " + _edit.Title).ToUpperInvariant()
                : (_group != null ? _category + " / " + PageLines.Clean(_group) : _category).ToUpperInvariant();
            if (_backZone != null) _backZone.gameObject.SetActive(_category != "HOME" || _edit != null);
            if (_keyboard != null) _keyboard.gameObject.SetActive(_category == SearchCategory || _edit != null);
            if (_pageTxt != null) _pageTxt.text = (_pageIndex + 1) + "/" + totalPages;

            int start = _pageIndex * ButtonsPerPage;
            for (int i = 0; i < _slots.Count; i++)
            {
                int idx = start + i;
                ButtonSlot slot = _slots[i];
                if (idx < _currentEntries.Count)
                {
                    slot.Entry = _currentEntries[idx];
                    slot.Rect.gameObject.SetActive(true);
                    slot.Label.text = slot.Entry.Label;
                    slot.Chevron.gameObject.SetActive(slot.Entry.IsCategory);
                }
                else
                {
                    slot.Entry = null;
                    slot.Rect.gameObject.SetActive(false);
                }
            }

            RefreshButtonStates();
        }

        private void RefreshButtonStates()
        {
            Color accent = ResolveGlassAccent();
            if (_badgeTxt != null)
            {
                _badgeTxt.text = "<color=#C4B5FD>●</color>  " + ModRegistry.ActiveCount;
            }

            for (int i = 0; i < _slots.Count; i++)
            {
                ButtonSlot slot = _slots[i];
                if (slot.Entry == null) continue;
                if (slot.Entry.GetLabel != null)
                {
                    string text;
                    try { text = slot.Entry.GetLabel(); } catch { text = slot.Entry.Label; }
                    if (slot.Label.text != text) slot.Label.text = text;
                }
                bool on = slot.Entry.IsOn != null && slot.Entry.IsOn();
                slot.Bg.color = on
                    ? new Color(accent.r, accent.g, accent.b, 0.56f)
                    : new Color(1f, 1f, 1f, 0.14f);
                slot.Rim.color = on
                    ? new Color(1f, 1f, 1f, 0.88f)
                    : new Color(1f, 1f, 1f, 0.42f);
            }
        }

        private Color ResolveGlassAccent()
        {
            NonsenseTheme t = NonsenseTheme.Active;
            if (t != null && !string.Equals(t.Name, "Default", StringComparison.OrdinalIgnoreCase))
                return t.Accent;
            // Dreamy lavender-periwinkle default glass palette
            return new Color(0.56f, 0.46f, 0.96f, 1f);
        }

        internal void ApplyThemeColors()
        {
            if (_cardBg == null) return;
            Color accent = ResolveGlassAccent();
            _cardBg.color = new Color(
                Mathf.Lerp(accent.r, 0.72f, 0.25f),
                Mathf.Lerp(accent.g, 0.68f, 0.25f),
                Mathf.Lerp(accent.b, 0.98f, 0.25f),
                0.56f);

            if (_auraImg != null)
            {
                bool showAura = _config == null || _config.HandheldAura.Value;
                _auraImg.gameObject.SetActive(showAura);
                _auraImg.color = new Color(accent.r, accent.g * 0.75f, accent.b, 0.46f);
            }

            if (_dotRenderer != null && _dotRenderer.material != null)
            {
                _dotRenderer.material.color = Color.Lerp(accent, Color.white, 0.55f);
            }

            RefreshButtonStates();
        }

        private void EnsureBuilt()
        {
            if (_rootObj != null) return;

            _rootObj = new GameObject("NonsenseHandheldGlassMenu");
            if (Plugin.Root != null) _rootObj.transform.SetParent(Plugin.Root.transform, false);

            _canvas = _rootObj.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;

            RectTransform rootRt = _rootObj.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(CardWidth, CardHeight);
            _cardRect = rootRt;

            // Soft radial glowing aura behind the glass card
            RectTransform auraRt = NonsenseUI.Rect("AuraHalo", _cardRect);
            auraRt.anchorMin = auraRt.anchorMax = new Vector2(0.5f, 0.5f);
            auraRt.sizeDelta = new Vector2(CardWidth * 1.62f, CardHeight * 1.28f);
            _auraSprite = CreateRadialGlowSprite(96);
            _auraImg = auraRt.gameObject.AddComponent<Image>();
            _auraImg.sprite = _auraSprite;
            _auraImg.raycastTarget = false;

            // Main frosted-glass rounded card
            RectTransform cardBgRt = NonsenseUI.Rect("GlassCard", _cardRect);
            NonsenseUI.Stretch(cardBgRt);
            _cardBg = NonsenseUI.Image(cardBgRt, NonsenseSprites.Rounded(28), new Color(0.56f, 0.48f, 0.94f, 0.58f), Image.Type.Sliced);
            _cardBg.raycastTarget = false;

            // Soft top specular gradient sheen
            RectTransform sheenRt = NonsenseUI.Rect("GlassSheen", _cardRect);
            NonsenseUI.Stretch(sheenRt);
            Image sheenImg = NonsenseUI.Image(sheenRt, NonsenseSprites.Rounded(28), Color.white, Image.Type.Sliced);
            sheenImg.raycastTarget = false;
            NonsenseGradient grad = sheenImg.gameObject.AddComponent<NonsenseGradient>();
            grad.Top = new Color(0.92f, 0.96f, 1f, 0.24f);
            grad.Bottom = new Color(0.42f, 0.24f, 0.86f, 0.14f);
            grad.Refresh();

            // Crisp bright white rounded outer border
            RectTransform rimRt = NonsenseUI.Rect("GlassRim", _cardRect);
            NonsenseUI.Stretch(rimRt);
            Image rimImg = NonsenseUI.Outline(rimRt, new Color(1f, 1f, 1f, 0.85f), 28);
            if (rimImg != null) rimImg.raycastTarget = false;

            // Header Title ("Nonsense") + Subtitle ("HOME")
            RectTransform titleRt = NonsenseUI.Rect("Title", _cardRect);
            titleRt.anchorMin = titleRt.anchorMax = new Vector2(0.5f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -18f);
            titleRt.sizeDelta = new Vector2(180f, 34f);
            _titleTxt = NonsenseUI.Text(titleRt, "Nonsense", 24f, Color.white, TextAlignmentOptions.Center, true);

            RectTransform subRt = NonsenseUI.Rect("Subtitle", _cardRect);
            subRt.anchorMin = subRt.anchorMax = new Vector2(0.5f, 1f);
            subRt.pivot = new Vector2(0.5f, 1f);
            subRt.anchoredPosition = new Vector2(0f, -50f);
            subRt.sizeDelta = new Vector2(200f, 18f);
            _subTxt = NonsenseUI.Text(subRt, "HOME", 10.5f, new Color(1f, 1f, 1f, 0.85f), TextAlignmentOptions.Center, true);

            // Top-right badge pill (● active count)
            RectTransform badgeRt = NonsenseUI.Rect("ActiveBadge", _cardRect);
            badgeRt.anchorMin = badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-18f, -24f);
            badgeRt.sizeDelta = new Vector2(54f, 24f);
            NonsenseUI.Image(badgeRt, NonsenseSprites.Rounded(12), new Color(1f, 1f, 1f, 0.22f), Image.Type.Sliced);
            RectTransform badgeRim = NonsenseUI.Rect("Rim", badgeRt);
            NonsenseUI.Stretch(badgeRim);
            NonsenseUI.Outline(badgeRim, new Color(1f, 1f, 1f, 0.55f), 12);
            RectTransform badgeTxtRt = NonsenseUI.Rect("Label", badgeRt);
            NonsenseUI.Stretch(badgeTxtRt, 4f, 4f, 0f, 0f);
            _badgeTxt = NonsenseUI.Text(badgeTxtRt, "● 0", 11f, Color.white, TextAlignmentOptions.Center, true);

            // Top-left Back pill (visible inside subcategories)
            _backZone = NonsenseUI.Rect("BackPill", _cardRect);
            _backZone.anchorMin = _backZone.anchorMax = new Vector2(0f, 1f);
            _backZone.pivot = new Vector2(0f, 1f);
            _backZone.anchoredPosition = new Vector2(18f, -24f);
            _backZone.sizeDelta = new Vector2(54f, 24f);
            _backBg = NonsenseUI.Image(_backZone, NonsenseSprites.Rounded(12), new Color(1f, 1f, 1f, 0.22f), Image.Type.Sliced);
            RectTransform backRim = NonsenseUI.Rect("Rim", _backZone);
            NonsenseUI.Stretch(backRim);
            NonsenseUI.Outline(backRim, new Color(1f, 1f, 1f, 0.55f), 12);
            RectTransform backTxtRt = NonsenseUI.Rect("Label", _backZone);
            NonsenseUI.Stretch(backTxtRt, 4f, 4f, 0f, 0f);
            _backTxt = NonsenseUI.Text(backTxtRt, "‹ Back", 11f, Color.white, TextAlignmentOptions.Center, true);
            _backZone.gameObject.SetActive(false);

            // 8 translucent pill button slots
            const float startY = -82f;
            const float btnH = 40f;
            const float gap = 8f;
            for (int i = 0; i < ButtonsPerPage; i++)
            {
                RectTransform btnRt = NonsenseUI.Rect("Pill_" + i, _cardRect);
                btnRt.anchorMin = btnRt.anchorMax = new Vector2(0.5f, 1f);
                btnRt.pivot = new Vector2(0.5f, 1f);
                btnRt.anchoredPosition = new Vector2(0f, startY - i * (btnH + gap));
                btnRt.sizeDelta = new Vector2(CardWidth - 36f, btnH);

                Image bg = NonsenseUI.Image(btnRt, NonsenseSprites.Rounded(20), new Color(1f, 1f, 1f, 0.14f), Image.Type.Sliced);
                bg.raycastTarget = false;

                RectTransform bRimRt = NonsenseUI.Rect("Rim", btnRt);
                NonsenseUI.Stretch(bRimRt);
                Image bRim = NonsenseUI.Outline(bRimRt, new Color(1f, 1f, 1f, 0.48f), 20);
                if (bRim != null) bRim.raycastTarget = false;

                RectTransform lblRt = NonsenseUI.Rect("Label", btnRt);
                NonsenseUI.Stretch(lblRt, 18f, 28f, 0f, 0f);
                TextMeshProUGUI lbl = NonsenseUI.Text(lblRt, string.Empty, 13.5f, Color.white, TextAlignmentOptions.Center, true);
                lbl.overflowMode = TextOverflowModes.Ellipsis;

                RectTransform chevRt = NonsenseUI.Rect("Chevron", btnRt);
                chevRt.anchorMin = chevRt.anchorMax = new Vector2(1f, 0.5f);
                chevRt.pivot = new Vector2(1f, 0.5f);
                chevRt.anchoredPosition = new Vector2(-14f, 0f);
                chevRt.sizeDelta = new Vector2(18f, 24f);
                TextMeshProUGUI chev = NonsenseUI.Text(chevRt, "›", 17f, new Color(1f, 1f, 1f, 0.85f), TextAlignmentOptions.Center, true);

                _slots.Add(new ButtonSlot
                {
                    Rect = btnRt,
                    Bg = bg,
                    Rim = bRim,
                    Label = lbl,
                    Chevron = chev
                });
            }

            // Bottom Pagination Capsule ( ‹   1/2   › )
            RectTransform navBar = NonsenseUI.Rect("PageCapsule", _cardRect);
            navBar.anchorMin = navBar.anchorMax = new Vector2(0.5f, 0f);
            navBar.pivot = new Vector2(0.5f, 0f);
            navBar.anchoredPosition = new Vector2(0f, 18f);
            navBar.sizeDelta = new Vector2(142f, 28f);
            NonsenseUI.Image(navBar, NonsenseSprites.Rounded(14), new Color(1f, 1f, 1f, 0.20f), Image.Type.Sliced);
            RectTransform navRim = NonsenseUI.Rect("Rim", navBar);
            NonsenseUI.Stretch(navRim);
            NonsenseUI.Outline(navRim, new Color(1f, 1f, 1f, 0.58f), 14);

            _prevZone = NonsenseUI.Rect("Prev", navBar);
            _prevZone.anchorMin = new Vector2(0f, 0f);
            _prevZone.anchorMax = new Vector2(0.35f, 1f);
            _prevZone.offsetMin = _prevZone.offsetMax = Vector2.zero;
            NonsenseUI.Text(_prevZone, "‹", 16f, Color.white, TextAlignmentOptions.Center, true);

            RectTransform pgRt = NonsenseUI.Rect("PageLabel", navBar);
            pgRt.anchorMin = new Vector2(0.30f, 0f);
            pgRt.anchorMax = new Vector2(0.70f, 1f);
            pgRt.offsetMin = pgRt.offsetMax = Vector2.zero;
            _pageTxt = NonsenseUI.Text(pgRt, "1/1", 11.5f, Color.white, TextAlignmentOptions.Center, true);

            _nextZone = NonsenseUI.Rect("Next", navBar);
            _nextZone.anchorMin = new Vector2(0.65f, 0f);
            _nextZone.anchorMax = new Vector2(1f, 1f);
            _nextZone.offsetMin = _nextZone.offsetMax = Vector2.zero;
            NonsenseUI.Text(_nextZone, "›", 16f, Color.white, TextAlignmentOptions.Center, true);

            BuildKeyboard();

            // Live picture (ESP preview) on the right of the card.
            RectTransform imageRt = NonsenseUI.Rect("LivePicture", _cardRect);
            imageRt.anchorMin = imageRt.anchorMax = new Vector2(1f, 0.5f);
            imageRt.pivot = new Vector2(0f, 0.5f);
            imageRt.anchoredPosition = new Vector2(14f, 40f);
            imageRt.sizeDelta = new Vector2(300f * EspPreview.Aspect, 300f);
            _imageRaw = imageRt.gameObject.AddComponent<RawImage>();
            _imageRaw.raycastTarget = false;
            imageRt.gameObject.SetActive(false);

            _rootObj.SetActive(false);
        }

        /// <summary>On-card keyboard under the card, shown on the Search tab.</summary>
        private void BuildKeyboard()
        {
            _keyboard = NonsenseUI.Rect("Keyboard", _cardRect);
            _keyboard.anchorMin = _keyboard.anchorMax = new Vector2(0.5f, 0f);
            _keyboard.pivot = new Vector2(0.5f, 1f);
            _keyboard.anchoredPosition = new Vector2(0f, -10f);
            _keyboard.sizeDelta = new Vector2(CardWidth, 190f);
            Image back = NonsenseUI.Image(_keyboard, NonsenseSprites.Rounded(18), new Color(0.36f, 0.30f, 0.70f, 0.62f), Image.Type.Sliced);
            back.raycastTarget = false;

            RectTransform queryRt = NonsenseUI.Rect("Query", _keyboard);
            queryRt.anchorMin = queryRt.anchorMax = new Vector2(0.5f, 1f);
            queryRt.pivot = new Vector2(0.5f, 1f);
            queryRt.anchoredPosition = new Vector2(0f, -6f);
            queryRt.sizeDelta = new Vector2(CardWidth - 24f, 22f);
            _queryTxt = NonsenseUI.Text(queryRt, string.Empty, 12f, Color.white, TextAlignmentOptions.Center, true);

            const float keyW = 27f, keyH = 30f, gap = 2.5f;
            for (int r = 0; r < MenuSearch.KeyRows.Length; r++)
            {
                string row = MenuSearch.KeyRows[r];
                float rowWidth = row.Length * (keyW + gap) - gap;
                if (r == MenuSearch.KeyRows.Length - 1) rowWidth += 2f * (44f + gap);
                float x = -rowWidth * 0.5f;
                float y = -32f - r * (keyH + gap);
                for (int k = 0; k < row.Length; k++)
                {
                    AddKey(row[k].ToString(), row[k].ToString(), x, y, keyW, keyH);
                    x += keyW + gap;
                }
                if (r == MenuSearch.KeyRows.Length - 1)
                {
                    AddKey("DEL", "DEL", x, y, 44f, keyH);
                    x += 44f + gap;
                    AddKey("CLEAR", "CLR", x, y, 44f, keyH);
                }
            }
            AddKey("SPACE", "space", -80f, -32f - 4 * (keyH + gap), 160f, keyH);
            _keyboard.gameObject.SetActive(false);
        }

        private void AddKey(string key, string text, float x, float y, float w, float h)
        {
            RectTransform rt = NonsenseUI.Rect("Key_" + key, _keyboard);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            Image bg = NonsenseUI.Image(rt, NonsenseSprites.Rounded(8), new Color(1f, 1f, 1f, 0.18f), Image.Type.Sliced);
            bg.raycastTarget = false;
            RectTransform label = NonsenseUI.Rect("Label", rt);
            NonsenseUI.Stretch(label);
            NonsenseUI.Text(label, text, 12f, Color.white, TextAlignmentOptions.Center, true);
            _keys.Add(new KeyValuePair<RectTransform, string>(rt, key));
        }

        private void UpdateImage()
        {
            if (_queryTxt != null)
            {
                string caret = (int)(Time.unscaledTime * 2f) % 2 == 0 ? "_" : " ";
                string shown = _edit != null
                    ? (_edit.Empty ? _edit.Placeholder : (_edit.Text ?? string.Empty).Replace("<", "") + caret)
                    : _query.Length == 0 ? "type to search" : _query + caret;
                if (_queryTxt.text != shown) _queryTxt.text = shown;
            }
            if (_imageRaw == null) return;
            Texture texture = null;
            if (_image != null)
            {
                try { texture = _image(); } catch { texture = null; }
            }
            bool show = texture != null;
            if (_imageRaw.gameObject.activeSelf != show) _imageRaw.gameObject.SetActive(show);
            if (show && _imageRaw.texture != texture) _imageRaw.texture = texture;
        }

        private void EnsureDot()
        {
            if (_dotObj != null) return;

            _dotObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _dotObj.name = "NonsenseHandheldFingerDot";
            if (Plugin.Root != null) _dotObj.transform.SetParent(Plugin.Root.transform, false);
            Collider col = _dotObj.GetComponent<Collider>();
            if (col != null) Destroy(col);

            _dotRenderer = _dotObj.GetComponent<Renderer>();
            if (_dotRenderer != null)
            {
                Shader sh = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    Material mat = new Material(sh);
                    mat.color = new Color(0.88f, 0.82f, 1f, 0.96f);
                    mat.renderQueue = 4500;
                    _dotRenderer.material = mat;
                }
            }
            _dotObj.SetActive(false);
        }

        private static Sprite CreateRadialGlowSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * a;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private void OnDestroy()
        {
            if (_rootObj != null) Destroy(_rootObj);
            if (_dotObj != null) Destroy(_dotObj);
            if (_auraSprite != null && _auraSprite.texture != null) Destroy(_auraSprite.texture);
        }
    }
}
