using System;
using System.Collections;
using System.Collections.Generic;
using GorillaNetworking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using CascadeMenu.Menu;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Util;
using CascadeMenu.Mods.Overlays;
using CascadeMenu.Mods.Player;
using CascadeMenu.Mods.Tools;
using CascadeMenu.Mods.Cosmetics;

namespace CascadeMenu.UI
{
    /// <summary>
    /// The Cascade window chrome: macOS titlebar, sidebar, page viewport, dropdown overlay
    /// and notification toasts. Pages are declarative <see cref="CascadePage"/> objects.
    /// </summary>
    internal sealed partial class CascadeWindow : MonoBehaviour
    {
        private sealed class SidebarTab
        {
            public RectTransform Root;
            public Image Background;
            public Image Icon;
            public TMP_Text Label;
            public int PageIndex;
        }

        private sealed class SidebarSection
        {
            public bool Open = true;
            public readonly List<GameObject> Tabs = new List<GameObject>();
            public RectTransform Chevron;
            public TMP_Text Label;
        }

        public CascadeTheme Theme;
        public List<CascadePage> Pages;
        public int PageIndex;
        public CascadeSearchField SearchField;
        public readonly List<CascadeInteractable> Interactables = new List<CascadeInteractable>();

        public Action CloseRequested;
        public Action RecenterRequested;

        private CascadeMenuBehaviour _menu;
        private MenuConfig _config;
        private MenuState _state;
        private Canvas _canvas;
        private RectTransform _canvasRect;

        private RectTransform _root;
        private RectTransform _body;
        private RectTransform _sidebar;
        private CanvasGroup _sidebarGroup;
        private RectTransform _sidebarList;
        private RectTransform _sidebarViewport;
        private ScrollRect _sidebarScroll;
        private RectTransform _separator;
        private RectTransform _contentBody;
        private RectTransform _titlebar;
        private RectTransform _scrollRoot;
        private RectTransform _viewport;
        private RectTransform _content;
        private RectTransform _contentFlatLeft;
        private RectTransform _titlebarFlatLeft;
        private RectTransform _windowBorder;
        private Image _windowGlowCore;
        private Image _windowGlowOrbA;
        private Image _windowGlowOrbB;
        private RectTransform _windowGlowCoreRect;
        private RectTransform _windowGlowOrbARect;
        private RectTransform _windowGlowOrbBRect;
        private int _lastGlowThemeVersion = int.MinValue;
        private bool _lastGlowEnabled;
        private float _lastGlowIntensity = -1f;
        private float _lastGlowSize = -1f;
        private bool _lastGlowUseAccent = true;
        private string _lastGlowColorHex;
        private Color _glowColorPrimary = new Color(0.25f, 0.65f, 1f, 1f);
        private Color _glowColorSecondary = new Color(0.60f, 0.35f, 1f, 1f);
        private Image _activeSubTabLine;
        private Image _activeSubTabGlow;
        private int _lastSubTabLineThemeVer = int.MinValue;
        private bool _lastSubTabLineUseAccent = true;
        private string _lastSubTabLineHex;

        // Custom uploaded background + Clear / Frosted / Solid window surface controls
        private RawImage _customBgImage;
        private Image _bodyBgImage;
        private Image _glassSheenImage;
        private Image _topHighlightImage;
        private Image _bottomHighlightImage;
        private Image _sidebarBgImage;
        private Image _contentBgImage;
        private Image _contentFlatLeftImage;
        private Image _titlebarBgImage;
        private Image _titlebarFlatLeftImage;
        private readonly List<Image> _cardBgImages = new List<Image>();
        private static readonly HashSet<string> CollapsedSections = new HashSet<string>();
        private int _lastSurfaceHash = int.MinValue;
        private CanvasGroup _fadeGroup;
        private RectTransform _scrollThumb;
        private ScrollRect _scroll;
        private RectTransform _toastContainer;
        private RectTransform _disconnectOverlay;
        private RectTransform _disconnectPanel;

        private RectTransform _confirmOverlay;
        private RectTransform _confirmPanel;

        private TMP_Text _titleText;
        private TMP_Text _subtitleText;
        private TMP_Text _topTelemetryText;
        private float _nextTopTelemetryAt;
        private Image _backIcon;
        private Image _forwardIcon;
        private CascadeInteractable _backInteractable;
        private CascadeInteractable _forwardInteractable;

        private readonly List<SidebarTab> _tabs = new List<SidebarTab>();
        private readonly List<SidebarSection> _sections = new List<SidebarSection>();
        private readonly List<int> _history = new List<int>();
        private int _historyIndex;

        private bool _sidebarExpanded = true;
        private float _sidebarCurrent = CascadeTheme.SidebarWidth;
        private float _sidebarTarget = CascadeTheme.SidebarWidth;

        private string _searchQuery = string.Empty;
        private bool _searchFocused;
        private CascadeTextField _focusedTextField;
        private CascadeKeyboard _keyboard;

        private GameObject _dropdown;
        private GameObject _dropdownBlocker;
        private CascadeDropdownView _dropdownView;
        private RectTransform _dropdownPanel;

        private bool _built;

        public void Initialize(
            Canvas canvas,
            RectTransform canvasRect,
            CascadeMenuBehaviour menu,
            MenuConfig config,
            MenuState state,
            CascadeTheme theme,
            List<CascadePage> pages,
            int pageIndex)
        {
            _canvas = canvas;
            _canvasRect = canvasRect;
            _menu = menu;
            _config = config;
            _state = state;
            LoadCollapsedSections();
            Theme = theme;
            Pages = pages ?? new List<CascadePage>();

            _root = (RectTransform)transform;
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.anchoredPosition = Vector2.zero;
            _root.sizeDelta = new Vector2(CascadeTheme.WindowWidth, CascadeTheme.WindowHeight);
            ApplySavedSize();
            _root.localScale = Vector3.one;

            BuildFrame();
            BuildSidebar();
            BuildTitlebar();
            BuildViewport();
            _keyboard = new CascadeKeyboard();
            _keyboard.Build(this, _contentBody);
            BuildToasts();
            BuildResizeGrip();
            if (_windowBorder != null) _windowBorder.SetAsLastSibling();
            if (_toastContainer != null) _toastContainer.SetAsLastSibling();

            _history.Clear();
            _history.Add(Mathf.Clamp(pageIndex, 0, Mathf.Max(0, Pages.Count - 1)));
            _historyIndex = 0;

            _built = true;
            SetPage(_history[0], false);
        }

        // -----------------------------------------------------------------
        // Pages
        // -----------------------------------------------------------------

        public CascadePage CurrentPage
        {
            get
            {
                if (Pages == null || PageIndex < 0 || PageIndex >= Pages.Count) return null;
                return Pages[PageIndex];
            }
        }

        public void SetPage(int index, bool animate)
        {            if (Pages == null || Pages.Count == 0) return;
            index = Mathf.Clamp(index, 0, Pages.Count - 1);
            PageIndex = index;

            CascadePage page = Pages[index];
            if (_titleText != null) _titleText.text = page.Title;
            if (_subtitleText != null) _subtitleText.text = page.Subtitle;

            _searchQuery = string.Empty;
            if (SearchField != null)
            {
                SearchField.SetQuery(string.Empty, false);
                SearchField.SetFocused(false);
            }
            _searchFocused = false;
            if (_keyboard != null) _keyboard.SetVisible(false);

            RebuildContent();
            if (_menu != null) _menu.NotifyPageChanged(page);
            UpdateSidebarSelection();
            UpdateNavButtons();

            if (animate && _config != null && _config.Animations.Value) StartCoroutine(FadeViewport());
            else if (_fadeGroup != null) _fadeGroup.alpha = 1f;
        }

        public void NavigateTo(int index, bool recordHistory)
        {
            if (Pages == null || index < 0 || index >= Pages.Count || index == PageIndex) return;
            _searchQuery = string.Empty;
            BlurInput();

            if (recordHistory)
            {
                if (_historyIndex < _history.Count - 1)
                    _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
                _history.Add(index);
                _historyIndex = _history.Count - 1;
            }

            SetPage(index, true);
        }

        public void GoBack()
        {
            if (_historyIndex <= 0) return;
            _historyIndex--;
            SetPage(_history[_historyIndex], true);
        }

        private void GoForward()
        {
            if (_historyIndex >= _history.Count - 1) return;
            _historyIndex++;
            SetPage(_history[_historyIndex], true);
        }

        private void RebuildContent()
        {
            _focusedTextField = null;
            CloseDropdown();
            RemoveInteractables(CascadeLayerGroup.Content, CascadeLayerGroup.Overlay);
            _cardBgImages.Clear();

            if (_content != null)
            {
                _content.gameObject.SetActive(false);
                Destroy(_content.gameObject);
            }

            _content = CreateContent();
            if (_scroll != null) _scroll.content = _content;

            bool any = false;
            if (Pages != null && Pages.Count > 0)
            {
                CascadePage page = Pages[Mathf.Clamp(PageIndex, 0, Pages.Count - 1)];

                // Quick bar: profile list + Save and your pinned mods (hidden while searching).
                if (string.IsNullOrEmpty(_searchQuery))
                {
                    float quickWidth = _root.sizeDelta.x - (_sidebarExpanded ? CascadeTheme.SidebarWidth : 0f) - 44f - 24f;
                    BuildQuickBar(Mathf.Max(240f, quickWidth));
                    any = true;
                }

                // Tabs inside tabs: a chip bar picks one section (hidden while searching).
                int subTab = SubTabAll;
                if (string.IsNullOrEmpty(_searchQuery) && UsesSubTabs(page))
                {
                    subTab = GetSubTab(page);
                    BuildSubTabBar(page, subTab);
                    any = true;
                }

                // Collect visible sections so wide / resized windows can display them in 2 side-by-side columns
                var visibleSections = new List<System.Tuple<CascadeSection, List<CascadeRow>>>();
                for (int sectionIndex = 0; sectionIndex < page.Sections.Count; sectionIndex++)
                {
                    if (!InSubTab(page, sectionIndex, subTab)) continue;
                    CascadeSection section = page.Sections[sectionIndex];
                    List<CascadeRow> rows = new List<CascadeRow>();
                    foreach (CascadeRow row in section.Rows)
                    {
                        if (Matches(row)) rows.Add(row);
                    }
                    if (rows.Count == 0) continue;
                    visibleSections.Add(System.Tuple.Create(section, rows));
                }

                float contentWidth = _root.sizeDelta.x - (_sidebarExpanded ? CascadeTheme.SidebarWidth : 0f) - 44f;
                bool useTwoColumns = visibleSections.Count >= 2 && contentWidth >= 740f;

                if (useTwoColumns)
                {
                    any = true;
                    RectTransform columns = CascadeUI.Rect("Columns", _content);
                    var colGroup = columns.gameObject.AddComponent<HorizontalLayoutGroup>();
                    colGroup.spacing = 12f;
                    colGroup.childAlignment = TextAnchor.UpperLeft;
                    colGroup.childControlWidth = true;
                    colGroup.childControlHeight = true;
                    colGroup.childForceExpandWidth = true;
                    colGroup.childForceExpandHeight = false;

                    RectTransform leftCol = CreateSectionColumn("LeftColumn", columns);
                    RectTransform rightCol = CreateSectionColumn("RightColumn", columns);

                    // Balance the columns by real pixel height, not row count:
                    // a color wheel is ~3.5 normal rows tall.
                    float leftWeight = 0f;
                    float rightWeight = 0f;
                    for (int s = 0; s < visibleSections.Count; s++)
                    {
                        RectTransform targetCol = leftWeight <= rightWeight ? leftCol : rightCol;
                        CascadeSection sec = visibleSections[s].Item1;
                        List<CascadeRow> rows = visibleSections[s].Item2;

                        string sectionKey = page.Title + "::" + sec.Title;
                        bool collapsed = string.IsNullOrEmpty(_searchQuery) && CollapsedSections.Contains(sectionKey);

                        RectTransform card = AddCardTo(targetCol);
                        AddSectionHeaderTo(targetCol, sec, sectionKey, card, CountItems(rows), collapsed);
                        card.SetAsLastSibling();
                        for (int i = 0; i < rows.Count; i++)
                        {
                            BuildRow(card, rows[i], EndsGroup(rows, i));
                        }
                        card.gameObject.SetActive(!collapsed);

                        float weight = SectionHeaderHeight(sec) + 12f + (collapsed ? 0f : CardHeight(rows));
                        if (targetCol == leftCol) leftWeight += weight;
                        else rightWeight += weight;
                    }
                }
                else
                {
                    for (int s = 0; s < visibleSections.Count; s++)
                    {
                        any = true;
                        CascadeSection sec = visibleSections[s].Item1;
                        List<CascadeRow> rows = visibleSections[s].Item2;

                        string sectionKey = page.Title + "::" + sec.Title;
                        bool collapsed = string.IsNullOrEmpty(_searchQuery) && CollapsedSections.Contains(sectionKey);

                        RectTransform card = AddCard();
                        AddSectionHeaderTo(_content, sec, sectionKey, card, CountItems(rows), collapsed);
                        card.SetAsLastSibling();
                        for (int i = 0; i < rows.Count; i++)
                        {
                            BuildRow(card, rows[i], EndsGroup(rows, i));
                        }
                        card.gameObject.SetActive(!collapsed);
                    }
                }
            }

            if (!any)
            {
                RectTransform empty = CascadeUI.Rect("Empty", _content);
                var emptyLayout = empty.gameObject.AddComponent<LayoutElement>();
                emptyLayout.preferredHeight = 110f;
                TMP_Text label = CascadeUI.Text(empty, "No results for \"" + _searchQuery + "\"", 12f, Theme.TextSecondary, TextAlignmentOptions.Center);
                label.richText = false;
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                label.rectTransform.offsetMin = new Vector2(12f, 20f);
                label.rectTransform.offsetMax = new Vector2(-12f, -20f);
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            if (_scroll != null)
            {
                _scroll.StopMovement();
                _scroll.verticalNormalizedPosition = 1f;
            }
            if (_topTelemetryText != null && Time.unscaledTime >= _nextTopTelemetryAt)
            {
                _nextTopTelemetryAt = Time.unscaledTime + 0.25f;
                RefreshTopTelemetry();
            }

            UpdateWindowSurface(true);
            UpdateScrollbar();
        }

        /// <summary>Current scroll position (1 = top, 0 = bottom).</summary>
        internal float ScrollNormalized
        {
            get { return _scroll != null ? _scroll.verticalNormalizedPosition : 1f; }
            set
            {
                if (_scroll == null) return;
                _scroll.StopMovement();
                _scroll.verticalNormalizedPosition = Mathf.Clamp01(value);
            }
        }

        internal void ScrollTo(float normalized)
        {
            ScrollNormalized = normalized;
        }


        // -----------------------------------------------------------------
        // Search
        // -----------------------------------------------------------------

        /// <summary>Current query, used by the menu when it rebuilds the window.</summary>
        internal string SearchQuery
        {
            get { return _searchQuery; }
        }

        internal bool SearchFocused
        {
            get { return _searchFocused; }
        }

        /// <summary>True while the search box or any inline text field has focus.</summary>
        public bool IsTyping
        {
            get { return _searchFocused || _focusedTextField != null; }
        }

        public bool TextFieldFocused
        {
            get { return _focusedTextField != null; }
        }

        /// <summary>Routes typing to one inline field, blurring the search box.</summary>
        public void FocusTextField(CascadeTextField field)
        {
            if (field == null) return;
            BlurSearch();
            if (_focusedTextField != null && _focusedTextField != field)
            {
                _focusedTextField.SetFocused(false);
            }
            _focusedTextField = field;
            field.SetFocused(true);
            if (_keyboard != null) _keyboard.SetVisible(true);
        }

        public void BlurTextField()
        {
            if (_focusedTextField != null)
            {
                _focusedTextField.SetFocused(false);
                _focusedTextField = null;
            }
        }

        /// <summary>Applies the focused field and leaves edit mode.</summary>
        public void CommitTextField()
        {
            if (_focusedTextField == null) return;
            _focusedTextField.Commit();
            _focusedTextField = null;
        }

        /// <summary>Leaves any text entry mode (used by Escape).</summary>
        public void BlurInput()
        {
            BlurSearch();
            BlurTextField();
        }

        /// <summary>Keyboard "Done": applies an inline field, then leaves text entry.</summary>
        internal void FinishInput()
        {
            if (_focusedTextField != null) CommitTextField();
            BlurInput();
        }

        /// <summary>Keyboard "Clear": empties whichever box currently has focus.</summary>
        internal void ClearInput()
        {
            if (_focusedTextField != null)
            {
                for (int i = 0; i < 128; i++) _focusedTextField.Backspace();
                return;
            }
            ClearSearch();
        }

        /// <summary>
        /// Repaints the window after the live theme was mutated. Registered
        /// graphics are recolored by the binding cache; this refreshes the few
        /// widgets that cache a computed color of their own.
        /// </summary>
        public void ApplyTheme()
        {
            if (!_built) return;
            if (_menu != null) Theme = _menu.Theme;
            if (Theme == null) return;

            CascadeTheme.Active = Theme;
            Theme.RecolorAll();

            UpdateSidebarSelection();
            UpdateNavButtons();
            if (SearchField != null) SearchField.RefreshTheme();
            if (_focusedTextField != null) _focusedTextField.RefreshTheme();
        }

        private void OnSearchChanged(string query)
        {
            _searchQuery = query ?? string.Empty;

            // The shop catalog is generated from the query, so rows cannot be
            // filtered in place. Ask the menu for a debounced page rebuild.
            if (CurrentPage != null && (CurrentPage.Tag as string) == CosmeticShop.ShopTag)
            {
                if (_menu != null) _menu.SetShopQuery(_searchQuery);
                return;
            }

            RebuildContent();
        }

        public void FocusSearch(CascadeSearchField field)
        {
            if (field == null) return;
            SearchField = field;
            field.SetFocused(true);
            _searchFocused = true;
            if (_keyboard != null) _keyboard.SetVisible(true);
        }

        public void BlurSearch()
        {
            _searchFocused = false;
            if (SearchField != null) SearchField.SetFocused(false);
            if (_keyboard != null) _keyboard.SetVisible(false);
        }

        /// <summary>Restores a query after the window itself is rebuilt.</summary>
        internal void SetSearch(string query, bool focused)
        {
            _searchQuery = query ?? string.Empty;
            _searchFocused = focused;

            if (SearchField != null)
            {
                SearchField.SetQuery(_searchQuery, false);
                SearchField.SetFocused(false);
            }

            RebuildContent();
            if (focused) FocusSearch(SearchField);
        }

        internal void ClearSearch()
        {
            if (SearchField != null) SearchField.SetQuery(string.Empty);
        }

        public bool IsSearchInteraction(CascadeInteractable interactable)
        {
            if (interactable == null) return false;
            if (SearchField != null &&
                (interactable == SearchField.Interactable || interactable == SearchField.ClearInteractable))
                return true;
            return _keyboard != null && _keyboard.Contains(interactable);
        }

        public void HandleTextInput(char character)
        {
            if (_focusedTextField != null)
            {
                _focusedTextField.Append(character);
                return;
            }
            if (_searchFocused && SearchField != null) SearchField.Append(character);
        }

        public void HandleBackspace()
        {
            if (_focusedTextField != null)
            {
                _focusedTextField.Backspace();
                return;
            }
            if (_searchFocused && SearchField != null) SearchField.Backspace();
        }

        // -----------------------------------------------------------------
        // Dropdown
        // -----------------------------------------------------------------

        public void OpenDropdown(CascadeDropdownView view)
        {
            CloseDropdown();
            if (view == null || view.Options == null || view.Options.Length == 0) return;
            _dropdownView = view;

            _dropdownBlocker = new GameObject("DropdownBlocker", typeof(RectTransform));
            RectTransform blocker = (RectTransform)_dropdownBlocker.transform;
            blocker.SetParent(_canvasRect, false);
            CascadeUI.Stretch(blocker);
            Register(blocker, CascadeLayerGroup.Overlay, CloseDropdown);

            float width = Mathf.Max(100f, view.Root.rect.width);
            float height = view.Options.Length * 24f + 8f;

            _dropdown = new GameObject("DropdownPanel", typeof(RectTransform));
            _dropdownPanel = (RectTransform)_dropdown.transform;
            _dropdownPanel.SetParent(_canvasRect, false);
            _dropdownPanel.anchorMin = _dropdownPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _dropdownPanel.pivot = new Vector2(0f, 1f);
            _dropdownPanel.sizeDelta = new Vector2(width, height);

            Vector3[] corners = new Vector3[4];
            view.Root.GetWorldCorners(corners);
            Vector3 localBottomLeft = _canvasRect.InverseTransformPoint(corners[0]);
            Vector3 localTopLeft = _canvasRect.InverseTransformPoint(corners[1]);

            float minX = -_canvasRect.rect.width * 0.5f + 8f;
            float maxX = _canvasRect.rect.width * 0.5f - width - 8f;
            float minY = -_canvasRect.rect.height * 0.5f + 8f;
            float maxY = _canvasRect.rect.height * 0.5f - 8f;

            if (_root != null)
            {
                Vector3[] winCorners = new Vector3[4];
                _root.GetWorldCorners(winCorners);
                Vector3 winBL = _canvasRect.InverseTransformPoint(winCorners[0]);
                Vector3 winTR = _canvasRect.InverseTransformPoint(winCorners[2]);
                minX = winBL.x + 8f;
                maxX = winTR.x - width - 8f;
                minY = winBL.y + 8f;
                maxY = winTR.y - 8f;
            }

            float x = Mathf.Clamp(localBottomLeft.x, minX, Mathf.Max(minX, maxX));
            float downTopY = localBottomLeft.y - 4f;
            // If opening downward would hang past the bottom of the Cascade window, flip upward!
            float y = (downTopY - height < minY)
                ? Mathf.Clamp(localTopLeft.y + 4f + height, minY + height, maxY)
                : Mathf.Clamp(downTopY, minY + height, maxY);
            _dropdownPanel.anchoredPosition = new Vector2(x, y);

            RectTransform shadow = CascadeUI.Rect("Shadow", _dropdownPanel);
            CascadeUI.Stretch(shadow, -12f, -12f, -6f, -14f);
            CascadeUI.Image(shadow, CascadeSprites.Shadow(10, 14), Theme.ShadowColor, Image.Type.Sliced);

            RectTransform background = CascadeUI.Rect("Background", _dropdownPanel);
            CascadeUI.Stretch(background);
            CascadeUI.Panel(background, Theme.ViewBg, 8);
            RectTransform border = CascadeUI.Rect("Border", _dropdownPanel);
            CascadeUI.Stretch(border);
            CascadeUI.Outline(border, Theme.ViewBorder, 8);

            // A negative Get() means a plain menu: no option is checked.
            int selected = view.Get != null ? view.Get() : -1;
            if (selected >= view.Options.Length) selected = view.Options.Length - 1;
            for (int i = 0; i < view.Options.Length; i++)
            {
                int index = i;
                RectTransform option = CascadeUI.TopLeft("Option" + i, _dropdownPanel, 4f, 4f + i * 24f, width - 8f, 24f);
                // Unbound raw color: the option stays transparent until it is
                // hovered, so a live recolor cannot make every row look hovered.
                Image hover = CascadeUI.Panel(option, (Color)Theme.RowHover, 5);
                hover.color = Theme.RowHover.WithAlpha(0f);

                RectTransform labelRect = LineRect("Label", option, 10f, 26f, 0f, 24f);
                TMP_Text label = CascadeUI.Text(labelRect, view.Options[i], 11.5f,
                    i == selected ? Theme.TextPrimary : Theme.TextSecondary, TextAlignmentOptions.Left);

                if (i == selected)
                {
                    RectTransform check = CascadeUI.Rect("Check", option);
                    check.anchorMin = check.anchorMax = new Vector2(1f, 0.5f);
                    check.pivot = new Vector2(1f, 0.5f);
                    check.anchoredPosition = new Vector2(-9f, 0f);
                    check.sizeDelta = new Vector2(9f, 9f);
                    CascadeUI.Image(check, CascadeIcons.Get(CascadeIcon.Check), Theme.Accent, Image.Type.Simple);
                }

                Register(option, CascadeLayerGroup.Overlay, () =>
                {
                    view.Set?.Invoke(index);
                    view.Refresh();
                    CloseDropdown();
                }, hover: hovered =>
                {
                    hover.color = Theme.RowHover.WithAlpha(hovered ? Theme.RowHover.a : 0f);
                    label.color = hovered || index == selected ? Theme.TextPrimary : Theme.TextSecondary;
                });
            }
        }

        private void OpenDisconnectConfirmation()
        {
            CloseDisconnectConfirmation();
            CloseDropdown();

            ControllerInputPoller poller = ControllerInputPoller.instance;
            bool gripHeld = poller != null &&
                (poller.leftControllerGripFloat > 0.65f || poller.rightControllerGripFloat > 0.65f);
            if (gripHeld)
            {
                DisconnectFromRoom();
                return;
            }

            _disconnectOverlay = CascadeUI.Rect("DisconnectOverlay", _root);
            CascadeUI.Stretch(_disconnectOverlay);
            Image dim = CascadeUI.Image(_disconnectOverlay, CascadeSprites.White(), Theme.ModalDim, Image.Type.Simple);
            dim.raycastTarget = false;
            Register(_disconnectOverlay, CascadeLayerGroup.Overlay, () => { });

            _disconnectPanel = CascadeUI.Center("Confirmation", _disconnectOverlay, 0f, 0f, 390f, 190f);
            CascadeUI.Panel(_disconnectPanel, Theme.ViewBg, 10);
            RectTransform border = CascadeUI.Rect("Border", _disconnectPanel);
            CascadeUI.Stretch(border);
            CascadeUI.Outline(border, Theme.ViewBorder, 10);

            RectTransform title = CascadeUI.Center("Title", _disconnectPanel, 0f, 44f, 350f, 30f);
            CascadeUI.Text(title, "Disconnect from lobby?", 17f, Theme.TextPrimary, TextAlignmentOptions.Center, true);
            RectTransform message = CascadeUI.Center("Message", _disconnectPanel, 0f, 12f, 350f, 26f);
            CascadeUI.Text(message, "Are you sure you want to disconnect?", 12f, Theme.TextSecondary, TextAlignmentOptions.Center);

            CascadeButtonView yes = CascadeWidgets.Button(
                this, _disconnectPanel, "Yes, disconnect", true, DisconnectFromRoom, CascadeLayerGroup.Overlay);
            yes.Root.anchorMin = yes.Root.anchorMax = new Vector2(0.5f, 0.5f);
            yes.Root.pivot = new Vector2(0.5f, 0.5f);
            yes.Root.sizeDelta = new Vector2(150f, 30f);
            yes.Root.anchoredPosition = new Vector2(-82f, -54f);

            CascadeButtonView no = CascadeWidgets.Button(
                this, _disconnectPanel, "No", false, CloseDisconnectConfirmation, CascadeLayerGroup.Overlay);
            no.Root.anchorMin = no.Root.anchorMax = new Vector2(0.5f, 0.5f);
            no.Root.pivot = new Vector2(0.5f, 0.5f);
            no.Root.sizeDelta = new Vector2(90f, 30f);
            no.Root.anchoredPosition = new Vector2(98f, -54f);
            _disconnectOverlay.SetAsLastSibling();
        }

        private void DisconnectFromRoom()
        {
            CloseDisconnectConfirmation();
            NetworkSystem system = NetworkSystem.Instance;
            if (system != null) system.ReturnToSinglePlayer();
        }

        public void CloseDisconnectConfirmation()
        {
            if (_disconnectOverlay != null) Destroy(_disconnectOverlay.gameObject);
            _disconnectOverlay = null;
            _disconnectPanel = null;
            RemoveInteractables(CascadeLayerGroup.Overlay);
        }

        // -----------------------------------------------------------------
        // Generic confirmation dialog (restart prompts, destructive actions)
        // -----------------------------------------------------------------

        /// <summary>
        /// Shows a small modal with a title, wrapped message and two buttons.
        /// The overlay dims the window and swallows clicks behind it.
        /// </summary>
        public void ShowConfirm(string title, string message, string confirmText, Action onConfirm)
        {
            CloseConfirm();
            CloseDropdown();
            CloseDisconnectConfirmation();

            _confirmOverlay = CascadeUI.Rect("ConfirmOverlay", _root);
            CascadeUI.Stretch(_confirmOverlay);
            Image dim = CascadeUI.Image(_confirmOverlay, CascadeSprites.White(), Theme.ModalDim, Image.Type.Simple);
            dim.raycastTarget = false;
            Register(_confirmOverlay, CascadeLayerGroup.Overlay, () => { });

            _confirmPanel = CascadeUI.Center("Confirm", _confirmOverlay, 0f, 0f, 430f, 215f);
            CascadeUI.Panel(_confirmPanel, Theme.ViewBg, 10);
            RectTransform border = CascadeUI.Rect("Border", _confirmPanel);
            CascadeUI.Stretch(border);
            CascadeUI.Outline(border, Theme.ViewBorder, 10);

            RectTransform titleRect = CascadeUI.Center("Title", _confirmPanel, 0f, 58f, 390f, 30f);
            CascadeUI.Text(titleRect, title, 17f, Theme.TextPrimary, TextAlignmentOptions.Center, true);

            RectTransform messageRect = CascadeUI.Center("Message", _confirmPanel, 0f, 10f, 380f, 54f);
            TextMeshProUGUI label = CascadeUI.Text(
                messageRect, message, 12f, Theme.TextSecondary, TextAlignmentOptions.Center, false, true);
            label.overflowMode = TextOverflowModes.Overflow;

            CascadeButtonView yes = CascadeWidgets.Button(this, _confirmPanel, confirmText, true,
                () =>
                {
                    CloseConfirm();
                    onConfirm?.Invoke();
                }, CascadeLayerGroup.Overlay);
            yes.Root.anchorMin = yes.Root.anchorMax = new Vector2(0.5f, 0.5f);
            yes.Root.pivot = new Vector2(0.5f, 0.5f);
            yes.Root.sizeDelta = new Vector2(180f, 30f);
            yes.Root.anchoredPosition = new Vector2(-98f, -68f);

            CascadeButtonView no = CascadeWidgets.Button(this, _confirmPanel, "Later", false,
                CloseConfirm, CascadeLayerGroup.Overlay);
            no.Root.anchorMin = no.Root.anchorMax = new Vector2(0.5f, 0.5f);
            no.Root.pivot = new Vector2(0.5f, 0.5f);
            no.Root.sizeDelta = new Vector2(90f, 30f);
            no.Root.anchoredPosition = new Vector2(104f, -68f);

            _confirmOverlay.SetAsLastSibling();
        }

        public void CloseConfirm()
        {
            if (_confirmOverlay != null) Destroy(_confirmOverlay.gameObject);
            _confirmOverlay = null;
            _confirmPanel = null;
            RemoveInteractables(CascadeLayerGroup.Overlay);
        }

        public void CloseDropdown()
        {
            if (_dropdownBlocker != null) Destroy(_dropdownBlocker);
            if (_dropdown != null) Destroy(_dropdown);
            _dropdownBlocker = null;
            _dropdown = null;
            _dropdownPanel = null;
            RemoveInteractables(CascadeLayerGroup.Overlay);
        }

        /// <summary>True when the sidebar content is taller than its viewport.</summary>
        public bool SidebarScrollable
        {
            get
            {
                if (_sidebarList == null || _sidebarViewport == null) return false;
                return _sidebarList.rect.height > _sidebarViewport.rect.height + 1f;
            }
        }

        // -----------------------------------------------------------------
        // Update
        // -----------------------------------------------------------------

        private void Update()
        {
            if (!_built) return;

            // The on-screen keyboard shows on PC and in VR whenever a text box is focused.
            if (_keyboard != null) _keyboard.SetVisible(IsTyping);

            _sidebarTarget = _sidebarExpanded ? CascadeTheme.SidebarWidth : 0f;
            if (_config != null && !_config.Animations.Value)
            {
                _sidebarCurrent = _sidebarTarget;
            }
            else
            {
                _sidebarCurrent = Mathf.Lerp(_sidebarCurrent, _sidebarTarget, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
                if (Mathf.Abs(_sidebarCurrent - _sidebarTarget) < 0.15f) _sidebarCurrent = _sidebarTarget;
            }

            if (_sidebar != null)
            {
                _sidebar.sizeDelta = new Vector2(_sidebarCurrent, 0f);
                if (!_sidebarExpanded && _sidebarCurrent < 0.5f) _sidebar.gameObject.SetActive(false);
            }
            if (_separator != null)
            {
                _separator.anchoredPosition = new Vector2(_sidebarCurrent, 0f);
                _separator.gameObject.SetActive(_sidebarCurrent > 0.5f);
            }
            if (_contentBody != null)
            {
                _contentBody.offsetMin = new Vector2(_sidebarCurrent + 1f, 0f);
            }
            bool sidebarVisible = _sidebarCurrent > 0.5f;
            if (_contentFlatLeft != null) _contentFlatLeft.gameObject.SetActive(sidebarVisible);
            if (_titlebarFlatLeft != null) _titlebarFlatLeft.gameObject.SetActive(sidebarVisible);
            if (_sidebarGroup != null)
            {
                _sidebarGroup.alpha = Mathf.Clamp01(_sidebarCurrent / CascadeTheme.SidebarWidth);
                _sidebarGroup.interactable = _sidebarCurrent > 1f;
            }

            if (_topTelemetryText != null && Time.unscaledTime >= _nextTopTelemetryAt)
            {
                _nextTopTelemetryAt = Time.unscaledTime + 0.25f;
                RefreshTopTelemetry();
            }

            UpdateWindowGlow(false);
            UpdateWindowSurface(false);
            UpdateSubTabLineColor(false);
            UpdateScrollbar();
            UpdateAccentLine();
            UpdateQuickUi();
        }

        private void UpdateWindowSurface(bool force)
        {
            if (_config == null || Theme == null) return;

            CascadeBackgroundManager.SyncFromConfig(_config, false);

            int style = Mathf.Clamp(_config.WindowSurfaceStyle.Value, 0, 3); // 0=Frosted, 1=Clear, 2=Solid, 3=Custom Blend
            float solidness = Mathf.Clamp01(_config.WindowSolidness.Value);
            float bgOpacity = Mathf.Clamp01(_config.BackgroundImageOpacity.Value);
            float panelOpacity = Mathf.Clamp(_config.WindowPanelOpacity.Value, 0.05f, 1f);
            bool dimTop = _config.DimTopBar.Value;
            bool dimSide = _config.DimSidebar.Value;
            int bgVer = CascadeBackgroundManager.Version;
            int themeVer = Theme.Version;
            int cardCount = _cardBgImages.Count;

            int hash = style * 31
                ^ Mathf.RoundToInt(solidness * 255f) * 193
                ^ Mathf.RoundToInt(bgOpacity * 255f) * 397
                ^ Mathf.RoundToInt(panelOpacity * 255f) * 7919
                ^ (dimTop ? 131071 : 0)
                ^ (dimSide ? 262143 : 0)
                ^ (bgVer * 9973)
                ^ (themeVer * 4099)
                ^ (cardCount * 17);

            if (!force && hash == _lastSurfaceHash) return;
            _lastSurfaceHash = hash;

            // Presets 0/1/2 lock to Frosted/Clear/Solid, while Custom (3) follows the Clear<->Solid slider smoothly.
            float blend = style == 1 ? 0.10f : (style == 2 ? 1.0f : (style == 0 ? 0.55f : solidness));
            bool useFrostedLook = style == 0 || (style == 3 && solidness >= 0.25f && solidness <= 0.80f);

            // Uploaded picture follows the exact same Clear / Frosted / Solid blend:
            Texture2D tex = useFrostedLook
                ? CascadeBackgroundManager.FrostedTexture
                : CascadeBackgroundManager.CurrentTexture;
            bool hasImage = tex != null && bgOpacity > 0.005f;

            if (_customBgImage != null)
            {
                _customBgImage.gameObject.SetActive(hasImage);
                if (hasImage)
                {
                    if (_customBgImage.texture != tex) _customBgImage.texture = tex;
                    float clearToSolidMul = Mathf.Lerp(0.28f, 1.0f, blend);
                    float imgAlpha = style == 2
                        ? Mathf.Clamp01(Mathf.Max(bgOpacity, 0.96f))
                        : Mathf.Clamp01(bgOpacity * clearToSolidMul);
                    _customBgImage.color = new Color(1f, 1f, 1f, imgAlpha);
                }
            }

            // Smooth continuous surface interpolation from Clear (0) -> Frosted (0.55) -> Solid (1)
            float bodyAlpha = hasImage
                ? Mathf.Lerp(0.05f, 0.95f, blend * blend)
                : Mathf.Lerp(0.06f, 1.0f, blend);

            float contentAlpha = hasImage
                ? panelOpacity * Mathf.Lerp(0.10f, 0.42f, blend)
                : Mathf.Lerp(panelOpacity * 0.22f, 1.0f, blend);

            float sidebarAlpha = dimSide
                ? (hasImage ? panelOpacity * Mathf.Lerp(0.26f, 0.84f, blend) : Mathf.Lerp(panelOpacity * 0.34f, 1.0f, blend))
                : (hasImage ? panelOpacity * Mathf.Lerp(0.08f, 0.28f, blend) : Mathf.Lerp(panelOpacity * 0.14f, 0.92f, blend));

            float titleAlpha = dimTop
                ? (hasImage ? panelOpacity * Mathf.Lerp(0.30f, 0.88f, blend) : Mathf.Lerp(panelOpacity * 0.38f, 1.0f, blend))
                : (hasImage ? panelOpacity * Mathf.Lerp(0.08f, 0.28f, blend) : Mathf.Lerp(panelOpacity * 0.14f, 0.92f, blend));

            float cardAlpha = hasImage
                ? panelOpacity * Mathf.Lerp(0.24f, 0.88f, blend)
                : Mathf.Lerp(panelOpacity * 0.28f, 1.0f, blend);

            bool showSheen = useFrostedLook;
            bool showGlassRim = blend < 0.90f;

            if (_bodyBgImage != null)
            {
                Color c = Theme.SidebarBg;
                c.a = Mathf.Clamp01(bodyAlpha);
                _bodyBgImage.color = c;
            }

            if (_glassSheenImage != null) _glassSheenImage.gameObject.SetActive(showSheen);
            if (_topHighlightImage != null) _topHighlightImage.gameObject.SetActive(showGlassRim);
            if (_bottomHighlightImage != null) _bottomHighlightImage.gameObject.SetActive(showGlassRim);

            if (_sidebarBgImage != null)
            {
                Color c = Theme.SidebarBg;
                c.a = Mathf.Clamp01(sidebarAlpha);
                _sidebarBgImage.color = c;
            }

            if (_contentBgImage != null)
            {
                Color c = Theme.ContentBg;
                c.a = Mathf.Clamp01(contentAlpha);
                _contentBgImage.color = c;
            }
            if (_contentFlatLeftImage != null)
            {
                Color c = Theme.ContentBg;
                c.a = Mathf.Clamp01(contentAlpha);
                _contentFlatLeftImage.color = c;
            }

            if (_titlebarBgImage != null)
            {
                Color c = Theme.TitlebarBg;
                c.a = Mathf.Clamp01(titleAlpha);
                _titlebarBgImage.color = c;
            }
            if (_titlebarFlatLeftImage != null)
            {
                Color c = Theme.TitlebarBg;
                c.a = Mathf.Clamp01(titleAlpha);
                _titlebarFlatLeftImage.color = c;
            }

            Color viewCol = Theme.ViewBg;
            viewCol.a = Mathf.Clamp01(cardAlpha);
            for (int i = _cardBgImages.Count - 1; i >= 0; i--)
            {
                Image img = _cardBgImages[i];
                if (img == null)
                {
                    _cardBgImages.RemoveAt(i);
                    continue;
                }
                img.color = viewCol;
            }
        }

        private void UpdateWindowGlow(bool force)
        {
            if (_windowGlowCore == null && _windowGlowOrbA == null && _windowGlowOrbB == null) return;

            bool enabled = _config == null || _config.WindowGlow.Value;
            float intensity = _config != null ? Mathf.Clamp(_config.WindowGlowIntensity.Value, 0f, 2.5f) : 1f;
            float orbSize = _config != null ? Mathf.Clamp(_config.WindowGlowSize.Value, 0.35f, 2.5f) : 1f;
            bool useAccent = _config == null || _config.WindowGlowUseAccent.Value;
            string customHex = _config != null ? (_config.WindowGlowColor.Value ?? string.Empty) : string.Empty;
            int themeVer = Theme != null ? Theme.Version : -1;

            bool paramsChanged = force ||
                enabled != _lastGlowEnabled ||
                !Mathf.Approximately(intensity, _lastGlowIntensity) ||
                !Mathf.Approximately(orbSize, _lastGlowSize) ||
                useAccent != _lastGlowUseAccent ||
                !string.Equals(customHex, _lastGlowColorHex, StringComparison.Ordinal) ||
                themeVer != _lastGlowThemeVersion;

            if (paramsChanged)
            {
                _lastGlowEnabled = enabled;
                _lastGlowIntensity = intensity;
                _lastGlowSize = orbSize;
                _lastGlowUseAccent = useAccent;
                _lastGlowColorHex = customHex;
                _lastGlowThemeVersion = themeVer;

                if (_windowGlowCore != null) _windowGlowCore.gameObject.SetActive(enabled);
                if (_windowGlowOrbA != null) _windowGlowOrbA.gameObject.SetActive(enabled);
                if (_windowGlowOrbB != null) _windowGlowOrbB.gameObject.SetActive(enabled);

                if (_windowGlowCoreRect != null)
                {
                    float baseW = _root != null && _root.sizeDelta.x > 100f ? _root.sizeDelta.x : CascadeTheme.WindowWidth;
                    float baseH = _root != null && _root.sizeDelta.y > 100f ? _root.sizeDelta.y : CascadeTheme.WindowHeight;
                    _windowGlowCoreRect.sizeDelta = new Vector2(
                        baseW * (0.95f + 0.55f * orbSize),
                        baseH * (1.02f + 0.65f * orbSize));
                }
                if (_windowGlowOrbARect != null)
                {
                    float sA = 680f * orbSize;
                    _windowGlowOrbARect.sizeDelta = new Vector2(sA, sA);
                }
                if (_windowGlowOrbBRect != null)
                {
                    float sB = 640f * orbSize;
                    _windowGlowOrbBRect.sizeDelta = new Vector2(sB, sB);
                }

                Color baseColor = Theme != null ? (Color)Theme.Accent : new Color(0.20f, 0.60f, 1f, 1f);
                if (!useAccent && !string.IsNullOrEmpty(customHex))
                {
                    string hex = customHex.StartsWith("#") ? customHex : "#" + customHex;
                    if (ColorUtility.TryParseHtmlString(hex, out Color parsed))
                    {
                        baseColor = parsed;
                    }
                }

                float h, s, v;
                Color.RGBToHSV(baseColor, out h, out s, out v);

                // Primary orb: chosen orb color (or theme accent)
                _glowColorPrimary = Color.HSVToRGB(h, Mathf.Clamp(s, 0.50f, 0.96f), Mathf.Max(v, 0.92f));
                // Companion shader orb: analogous hue shift (+50 deg for silky dual-tone aurora)
                float h2 = (h + 0.14f) % 1f;
                _glowColorSecondary = Color.HSVToRGB(h2, Mathf.Clamp(s, 0.54f, 0.96f), Mathf.Max(v, 0.90f));
            }

            if (!enabled) return;

            bool animate = _config == null || _config.Animations.Value;
            float t = animate ? Time.unscaledTime : 0f;
            float spread = Mathf.Lerp(0.65f, 1.35f, Mathf.InverseLerp(0.35f, 2.5f, orbSize));

            // Gentle shader-like breathing & slow Lissajous orb drift
            float pulseA = animate ? (0.88f + 0.12f * Mathf.Sin(t * 1.15f)) : 1f;
            float pulseB = animate ? (0.88f + 0.12f * Mathf.Cos(t * 0.92f + 1.1f)) : 1f;
            float corePulse = animate ? (0.92f + 0.08f * Mathf.Sin(t * 0.7f)) : 1f;

            if (_windowGlowCore != null)
            {
                Color c = Color.Lerp(_glowColorPrimary, _glowColorSecondary, 0.35f + 0.2f * Mathf.Sin(t * 0.5f));
                _windowGlowCore.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(0.34f * intensity * corePulse));
            }

            if (_windowGlowOrbA != null && _windowGlowOrbARect != null)
            {
                float ox = (animate ? (-210f + Mathf.Sin(t * 0.52f) * 145f) : -210f) * spread;
                float oy = (animate ? (110f + Mathf.Cos(t * 0.41f) * 75f) : 110f) * spread;
                _windowGlowOrbARect.anchoredPosition = new Vector2(ox, oy);
                float scaleA = animate ? (1f + 0.08f * Mathf.Sin(t * 0.78f)) : 1f;
                _windowGlowOrbARect.localScale = new Vector3(scaleA, scaleA, 1f);
                _windowGlowOrbA.color = new Color(_glowColorPrimary.r, _glowColorPrimary.g, _glowColorPrimary.b,
                    Mathf.Clamp01(0.40f * intensity * pulseA));
            }

            if (_windowGlowOrbB != null && _windowGlowOrbBRect != null)
            {
                float ox = (animate ? (215f + Mathf.Cos(t * 0.46f) * 150f) : 215f) * spread;
                float oy = (animate ? (-115f + Mathf.Sin(t * 0.38f) * 80f) : -115f) * spread;
                _windowGlowOrbBRect.anchoredPosition = new Vector2(ox, oy);
                float scaleB = animate ? (1f + 0.09f * Mathf.Cos(t * 0.66f)) : 1f;
                _windowGlowOrbBRect.localScale = new Vector3(scaleB, scaleB, 1f);
                _windowGlowOrbB.color = new Color(_glowColorSecondary.r, _glowColorSecondary.g, _glowColorSecondary.b,
                    Mathf.Clamp01(0.38f * intensity * pulseB));
            }
        }

        private void UpdateScrollbar()
        {
            if (_scrollThumb == null || _scroll == null || _content == null || _viewport == null) return;
            float viewportHeight = _viewport.rect.height;
            float contentHeight = _content.rect.height;
            bool show = contentHeight > viewportHeight + 1f;
            _scrollThumb.gameObject.SetActive(show);
            if (!show) return;

            float trackHeight = Mathf.Max(1f, viewportHeight - 16f);
            float thumbHeight = Mathf.Clamp(viewportHeight * viewportHeight / Mathf.Max(1f, contentHeight), 28f, trackHeight);
            float y = (1f - _scroll.verticalNormalizedPosition) * (trackHeight - thumbHeight);
            _scrollThumb.sizeDelta = new Vector2(4f, thumbHeight);
            _scrollThumb.anchoredPosition = new Vector2(-6f, -8f - y);
        }

        /// <summary>
        /// A row draws no separator when it is the last one, or when a
        /// sub-header follows (the sub-header has its own divider line;
        /// two lines in a row looked doubled).
        /// </summary>
        private static bool EndsGroup(List<CascadeRow> rows, int index)
        {
            return index == rows.Count - 1 || rows[index + 1] is CascadeSubheaderRow;
        }

        /// <summary>Real items in a card, for the collapsed count badge (sub-headers do not count).</summary>
        private static int CountItems(List<CascadeRow> rows)
        {
            int count = 0;
            for (int i = 0; i < rows.Count; i++) if (!(rows[i] is CascadeSubheaderRow)) count++;
            return count;
        }

        private float CardHeight(List<CascadeRow> rows)
        {
            bool big = _config == null || _config.BigSliders.Value;
            float height = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                height += rows[i].Height + (big && rows[i] is CascadeSliderRow ? 10f : 0f);
            }
            return height;
        }

        private static float SectionHeaderHeight(CascadeSection section)
        {
            return string.IsNullOrEmpty(section.Description) ? 28f : 44f;
        }

        private void LoadCollapsedSections()
        {
            CollapsedSections.Clear();
            string saved = _config != null && _config.CollapsedSections != null ? _config.CollapsedSections.Value : null;
            if (string.IsNullOrEmpty(saved)) return;
            foreach (string key in saved.Split('|'))
            {
                if (!string.IsNullOrEmpty(key)) CollapsedSections.Add(key);
            }
        }

        private void SaveCollapsedSections()
        {
            if (_config == null || _config.CollapsedSections == null) return;
            _config.CollapsedSections.Value = string.Join("|", CollapsedSections);
        }

        private IEnumerator FadeViewport()
        {
            if (_fadeGroup == null) yield break;
            _fadeGroup.alpha = 0.35f;
            float time = 0f;
            while (time < 0.14f)
            {
                time += Time.unscaledDeltaTime;
                _fadeGroup.alpha = Mathf.Lerp(0.35f, 1f, time / 0.14f);
                yield return null;
            }
            _fadeGroup.alpha = 1f;
        }

        private void OnEnable()
        {
            if (_fadeGroup != null) _fadeGroup.alpha = 1f;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            CloseDropdown();
        }

        private void OnDestroy()
        {
            CloseDisconnectConfirmation();
            CloseDropdown();
            StopAllCoroutines();
        }
    }

    internal sealed class CascadeToastView : MonoBehaviour
    {
        public CanvasGroup Group;
        public CascadeWindow Window;
        public float Life = 4.2f;

        private float _age;
        private bool _closing;

        public void Dismiss()
        {
            if (!_closing) _closing = true;
        }

        private void Update()
        {
            if (Group == null) return;
            float dt = Time.unscaledDeltaTime;
            _age += dt;

            if (!_closing)
            {
                float enter = Mathf.Clamp01(_age / 0.16f);
                Group.alpha = enter;
                transform.localScale = Vector3.one * Mathf.Lerp(0.96f, 1f, enter);
                if (_age > Life) Dismiss();
                return;
            }

            Group.alpha -= dt * 3.4f;
            transform.localScale = Vector3.one * Mathf.Lerp(0.96f, 1f, Mathf.Clamp01(Group.alpha));
            if (Group.alpha > 0f) return;

            if (Window != null) Window.MarkToastLayout();
            Destroy(gameObject);
        }
    }
}