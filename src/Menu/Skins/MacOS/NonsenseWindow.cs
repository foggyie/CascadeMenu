using System;
using System.Collections;
using System.Collections.Generic;
using GorillaNetworking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// The Nonsense window chrome: macOS titlebar, sidebar, page viewport, dropdown overlay
    /// and notification toasts. Pages are declarative <see cref="NonsensePage"/> objects.
    /// </summary>
    internal sealed partial class NonsenseWindow : MonoBehaviour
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

        public NonsenseTheme Theme;
        public List<NonsensePage> Pages;
        public int PageIndex;
        public NonsenseSearchField SearchField;
        public readonly List<NonsenseInteractable> Interactables = new List<NonsenseInteractable>();

        public Action CloseRequested;
        public Action RecenterRequested;

        private NonsenseMenuBehaviour _menu;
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
        private NonsenseInteractable _backInteractable;
        private NonsenseInteractable _forwardInteractable;

        private readonly List<SidebarTab> _tabs = new List<SidebarTab>();
        private readonly List<SidebarSection> _sections = new List<SidebarSection>();
        private readonly List<int> _history = new List<int>();
        private int _historyIndex;

        private bool _sidebarExpanded = true;
        private float _sidebarCurrent = NonsenseTheme.SidebarWidth;
        private float _sidebarTarget = NonsenseTheme.SidebarWidth;

        private string _searchQuery = string.Empty;
        private bool _searchFocused;
        private NonsenseTextField _focusedTextField;
        private NonsenseKeyboard _keyboard;

        private GameObject _dropdown;
        private GameObject _dropdownBlocker;
        private NonsenseDropdownView _dropdownView;
        private RectTransform _dropdownPanel;

        private bool _built;

        public void Initialize(
            Canvas canvas,
            RectTransform canvasRect,
            NonsenseMenuBehaviour menu,
            MenuConfig config,
            MenuState state,
            NonsenseTheme theme,
            List<NonsensePage> pages,
            int pageIndex)
        {
            _canvas = canvas;
            _canvasRect = canvasRect;
            _menu = menu;
            _config = config;
            _state = state;
            LoadCollapsedSections();
            Theme = theme;
            Pages = pages ?? new List<NonsensePage>();

            _root = (RectTransform)transform;
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.anchoredPosition = Vector2.zero;
            _root.sizeDelta = new Vector2(NonsenseTheme.WindowWidth, NonsenseTheme.WindowHeight);
            ApplySavedSize();
            _root.localScale = Vector3.one;

            BuildFrame();
            BuildSidebar();
            BuildTitlebar();
            BuildViewport();
            _keyboard = new NonsenseKeyboard();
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

        public NonsensePage CurrentPage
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

            NonsensePage page = Pages[index];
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
            RemoveInteractables(NonsenseLayerGroup.Content, NonsenseLayerGroup.Overlay);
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
                NonsensePage page = Pages[Mathf.Clamp(PageIndex, 0, Pages.Count - 1)];

                // Quick bar: profile list + Save and your pinned mods (hidden while searching).
                if (string.IsNullOrEmpty(_searchQuery))
                {
                    float quickWidth = _root.sizeDelta.x - (_sidebarExpanded ? NonsenseTheme.SidebarWidth : 0f) - 44f - 24f;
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
                var visibleSections = new List<System.Tuple<NonsenseSection, List<NonsenseRow>>>();
                for (int sectionIndex = 0; sectionIndex < page.Sections.Count; sectionIndex++)
                {
                    if (!InSubTab(page, sectionIndex, subTab)) continue;
                    NonsenseSection section = page.Sections[sectionIndex];
                    List<NonsenseRow> rows = new List<NonsenseRow>();
                    foreach (NonsenseRow row in section.Rows)
                    {
                        if (Matches(row)) rows.Add(row);
                    }
                    if (rows.Count == 0) continue;
                    visibleSections.Add(System.Tuple.Create(section, rows));
                }

                float contentWidth = _root.sizeDelta.x - (_sidebarExpanded ? NonsenseTheme.SidebarWidth : 0f) - 44f;
                bool useTwoColumns = visibleSections.Count >= 2 && contentWidth >= 740f;

                if (useTwoColumns)
                {
                    any = true;
                    RectTransform columns = NonsenseUI.Rect("Columns", _content);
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
                        NonsenseSection sec = visibleSections[s].Item1;
                        List<NonsenseRow> rows = visibleSections[s].Item2;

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
                        NonsenseSection sec = visibleSections[s].Item1;
                        List<NonsenseRow> rows = visibleSections[s].Item2;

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
                RectTransform empty = NonsenseUI.Rect("Empty", _content);
                var emptyLayout = empty.gameObject.AddComponent<LayoutElement>();
                emptyLayout.preferredHeight = 110f;
                TMP_Text label = NonsenseUI.Text(empty, "No results for \"" + _searchQuery + "\"", 12f, Theme.TextSecondary, TextAlignmentOptions.Center);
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
        public void FocusTextField(NonsenseTextField field)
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

            NonsenseTheme.Active = Theme;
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

        public void FocusSearch(NonsenseSearchField field)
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

        public bool IsSearchInteraction(NonsenseInteractable interactable)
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

        public void OpenDropdown(NonsenseDropdownView view)
        {
            CloseDropdown();
            if (view == null || view.Options == null || view.Options.Length == 0) return;
            _dropdownView = view;

            _dropdownBlocker = new GameObject("DropdownBlocker", typeof(RectTransform));
            RectTransform blocker = (RectTransform)_dropdownBlocker.transform;
            blocker.SetParent(_canvasRect, false);
            NonsenseUI.Stretch(blocker);
            Register(blocker, NonsenseLayerGroup.Overlay, CloseDropdown);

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
            // If opening downward would hang past the bottom of the Nonsense window, flip upward!
            float y = (downTopY - height < minY)
                ? Mathf.Clamp(localTopLeft.y + 4f + height, minY + height, maxY)
                : Mathf.Clamp(downTopY, minY + height, maxY);
            _dropdownPanel.anchoredPosition = new Vector2(x, y);

            RectTransform shadow = NonsenseUI.Rect("Shadow", _dropdownPanel);
            NonsenseUI.Stretch(shadow, -12f, -12f, -6f, -14f);
            NonsenseUI.Image(shadow, NonsenseSprites.Shadow(10, 14), Theme.ShadowColor, Image.Type.Sliced);

            RectTransform background = NonsenseUI.Rect("Background", _dropdownPanel);
            NonsenseUI.Stretch(background);
            NonsenseUI.Panel(background, Theme.ViewBg, 8);
            RectTransform border = NonsenseUI.Rect("Border", _dropdownPanel);
            NonsenseUI.Stretch(border);
            NonsenseUI.Outline(border, Theme.ViewBorder, 8);

            // A negative Get() means a plain menu: no option is checked.
            int selected = view.Get != null ? view.Get() : -1;
            if (selected >= view.Options.Length) selected = view.Options.Length - 1;
            for (int i = 0; i < view.Options.Length; i++)
            {
                int index = i;
                RectTransform option = NonsenseUI.TopLeft("Option" + i, _dropdownPanel, 4f, 4f + i * 24f, width - 8f, 24f);
                // Unbound raw color: the option stays transparent until it is
                // hovered, so a live recolor cannot make every row look hovered.
                Image hover = NonsenseUI.Panel(option, (Color)Theme.RowHover, 5);
                hover.color = Theme.RowHover.WithAlpha(0f);

                RectTransform labelRect = LineRect("Label", option, 10f, 26f, 0f, 24f);
                TMP_Text label = NonsenseUI.Text(labelRect, view.Options[i], 11.5f,
                    i == selected ? Theme.TextPrimary : Theme.TextSecondary, TextAlignmentOptions.Left);

                if (i == selected)
                {
                    RectTransform check = NonsenseUI.Rect("Check", option);
                    check.anchorMin = check.anchorMax = new Vector2(1f, 0.5f);
                    check.pivot = new Vector2(1f, 0.5f);
                    check.anchoredPosition = new Vector2(-9f, 0f);
                    check.sizeDelta = new Vector2(9f, 9f);
                    NonsenseUI.Image(check, NonsenseIcons.Get(NonsenseIcon.Check), Theme.Accent, Image.Type.Simple);
                }

                Register(option, NonsenseLayerGroup.Overlay, () =>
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

            _disconnectOverlay = NonsenseUI.Rect("DisconnectOverlay", _root);
            NonsenseUI.Stretch(_disconnectOverlay);
            Image dim = NonsenseUI.Image(_disconnectOverlay, NonsenseSprites.White(), Theme.ModalDim, Image.Type.Simple);
            dim.raycastTarget = false;
            Register(_disconnectOverlay, NonsenseLayerGroup.Overlay, () => { });

            _disconnectPanel = NonsenseUI.Center("Confirmation", _disconnectOverlay, 0f, 0f, 390f, 190f);
            NonsenseUI.Panel(_disconnectPanel, Theme.ViewBg, 10);
            RectTransform border = NonsenseUI.Rect("Border", _disconnectPanel);
            NonsenseUI.Stretch(border);
            NonsenseUI.Outline(border, Theme.ViewBorder, 10);

            RectTransform title = NonsenseUI.Center("Title", _disconnectPanel, 0f, 44f, 350f, 30f);
            NonsenseUI.Text(title, "Disconnect from lobby?", 17f, Theme.TextPrimary, TextAlignmentOptions.Center, true);
            RectTransform message = NonsenseUI.Center("Message", _disconnectPanel, 0f, 12f, 350f, 26f);
            NonsenseUI.Text(message, "Are you sure you want to disconnect?", 12f, Theme.TextSecondary, TextAlignmentOptions.Center);

            NonsenseButtonView yes = NonsenseWidgets.Button(
                this, _disconnectPanel, "Yes, disconnect", true, DisconnectFromRoom, NonsenseLayerGroup.Overlay);
            yes.Root.anchorMin = yes.Root.anchorMax = new Vector2(0.5f, 0.5f);
            yes.Root.pivot = new Vector2(0.5f, 0.5f);
            yes.Root.sizeDelta = new Vector2(150f, 30f);
            yes.Root.anchoredPosition = new Vector2(-82f, -54f);

            NonsenseButtonView no = NonsenseWidgets.Button(
                this, _disconnectPanel, "No", false, CloseDisconnectConfirmation, NonsenseLayerGroup.Overlay);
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
            RemoveInteractables(NonsenseLayerGroup.Overlay);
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

            _confirmOverlay = NonsenseUI.Rect("ConfirmOverlay", _root);
            NonsenseUI.Stretch(_confirmOverlay);
            Image dim = NonsenseUI.Image(_confirmOverlay, NonsenseSprites.White(), Theme.ModalDim, Image.Type.Simple);
            dim.raycastTarget = false;
            Register(_confirmOverlay, NonsenseLayerGroup.Overlay, () => { });

            _confirmPanel = NonsenseUI.Center("Confirm", _confirmOverlay, 0f, 0f, 430f, 215f);
            NonsenseUI.Panel(_confirmPanel, Theme.ViewBg, 10);
            RectTransform border = NonsenseUI.Rect("Border", _confirmPanel);
            NonsenseUI.Stretch(border);
            NonsenseUI.Outline(border, Theme.ViewBorder, 10);

            RectTransform titleRect = NonsenseUI.Center("Title", _confirmPanel, 0f, 58f, 390f, 30f);
            NonsenseUI.Text(titleRect, title, 17f, Theme.TextPrimary, TextAlignmentOptions.Center, true);

            RectTransform messageRect = NonsenseUI.Center("Message", _confirmPanel, 0f, 10f, 380f, 54f);
            TextMeshProUGUI label = NonsenseUI.Text(
                messageRect, message, 12f, Theme.TextSecondary, TextAlignmentOptions.Center, false, true);
            label.overflowMode = TextOverflowModes.Overflow;

            NonsenseButtonView yes = NonsenseWidgets.Button(this, _confirmPanel, confirmText, true,
                () =>
                {
                    CloseConfirm();
                    onConfirm?.Invoke();
                }, NonsenseLayerGroup.Overlay);
            yes.Root.anchorMin = yes.Root.anchorMax = new Vector2(0.5f, 0.5f);
            yes.Root.pivot = new Vector2(0.5f, 0.5f);
            yes.Root.sizeDelta = new Vector2(180f, 30f);
            yes.Root.anchoredPosition = new Vector2(-98f, -68f);

            NonsenseButtonView no = NonsenseWidgets.Button(this, _confirmPanel, "Later", false,
                CloseConfirm, NonsenseLayerGroup.Overlay);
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
            RemoveInteractables(NonsenseLayerGroup.Overlay);
        }

        public void CloseDropdown()
        {
            if (_dropdownBlocker != null) Destroy(_dropdownBlocker);
            if (_dropdown != null) Destroy(_dropdown);
            _dropdownBlocker = null;
            _dropdown = null;
            _dropdownPanel = null;
            RemoveInteractables(NonsenseLayerGroup.Overlay);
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

            _sidebarTarget = _sidebarExpanded ? NonsenseTheme.SidebarWidth : 0f;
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
                _sidebarGroup.alpha = Mathf.Clamp01(_sidebarCurrent / NonsenseTheme.SidebarWidth);
                _sidebarGroup.interactable = _sidebarCurrent > 1f;
            }

            if (_topTelemetryText != null && Time.unscaledTime >= _nextTopTelemetryAt)
            {
                _nextTopTelemetryAt = Time.unscaledTime + 0.25f;
                RefreshTopTelemetry();
            }

            UpdateWindowSurface(false);
            UpdateSubTabLineColor(false);
            UpdateScrollbar();
            UpdateAccentLine();
            UpdateQuickUi();
        }

        private void UpdateWindowSurface(bool force)
        {
            if (_config == null || Theme == null) return;

            NonsenseBackgroundManager.SyncFromConfig(_config, false);

            int style = Mathf.Clamp(_config.WindowSurfaceStyle.Value, 0, 3); // 0=Frosted, 1=Clear, 2=Solid, 3=Custom Blend
            float solidness = Mathf.Clamp01(_config.WindowSolidness.Value);
            float bgOpacity = Mathf.Clamp01(_config.BackgroundImageOpacity.Value);
            float panelOpacity = Mathf.Clamp(_config.WindowPanelOpacity.Value, 0.05f, 1f);
            bool dimTop = _config.DimTopBar.Value;
            bool dimSide = _config.DimSidebar.Value;
            int bgVer = NonsenseBackgroundManager.Version;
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
                ? NonsenseBackgroundManager.FrostedTexture
                : NonsenseBackgroundManager.CurrentTexture;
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
        private static bool EndsGroup(List<NonsenseRow> rows, int index)
        {
            return index == rows.Count - 1 || rows[index + 1] is NonsenseSubheaderRow;
        }

        /// <summary>Real items in a card, for the collapsed count badge (sub-headers do not count).</summary>
        private static int CountItems(List<NonsenseRow> rows)
        {
            int count = 0;
            for (int i = 0; i < rows.Count; i++) if (!(rows[i] is NonsenseSubheaderRow)) count++;
            return count;
        }

        private float CardHeight(List<NonsenseRow> rows)
        {
            bool big = _config == null || _config.BigSliders.Value;
            float height = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                height += rows[i].Height + (big && rows[i] is NonsenseSliderRow ? 10f : 0f);
            }
            return height;
        }

        private static float SectionHeaderHeight(NonsenseSection section)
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

    internal sealed class NonsenseToastView : MonoBehaviour
    {
        public CanvasGroup Group;
        public NonsenseWindow Window;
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