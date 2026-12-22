using System;
using System.Collections.Generic;
using System.Text;
using NonsenseMenu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using NonsenseMenu.Menu;
using NonsenseMenu.Patches;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;
using NonsenseMenu.Mods.Flight;
using NonsenseMenu.Mods.Game;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// Small camera-parented HUD in the top-left of the view.
    ///
    /// It is a separate world-space canvas scaled to ~35 cm across, parented to
    /// the active view camera so it follows the head with zero per-frame maths.
    /// Everything it shows is driven by config toggles in the "HUD" section.
    ///
    /// Adding a new line is one <c>lines.Add(...)</c> below.
    /// </summary>
    internal sealed class HudOverlay : MonoBehaviour
    {
        // Canvas is authored at 500x160 UI units, then scaled down to real size.
        private const float CanvasWidth = 500f;
        private const float CanvasHeight = 160f;
        private const float CanvasScale = 0.0005f;

        // Offset from the camera: left, up, forward (metres).
        private static readonly Vector3 CameraOffset = new Vector3(-0.16f, 0.11f, 0.6f);

        private MenuConfig _config;
        private Canvas _canvas;
        private RectTransform _canvasRect;
        private TextMeshProUGUI _label;
        private Camera _camera;

        private float _fpsAccum;
        private int _fpsFrames;
        private float _fps;
        private float _nextText;

        // Reused buffer so the HUD does not allocate every frame.
        private readonly List<string> _lines = new List<string>();
        private readonly List<string> _activeMods = new List<string>();
        private readonly StringBuilder _builder = new StringBuilder(256);

        internal void Initialize(MenuConfig config)
        {
            _config = config;
            CreateHud();
        }

        // -----------------------------------------------------------------
        // Construction
        // -----------------------------------------------------------------

        private void CreateHud()
        {
            _camera = NonsenseMenuBehaviour.ResolveViewCamera();

            _canvas = OverlayCanvas.Create("NonsenseHUD", _camera, transform, 200,
                new Vector2(CanvasWidth, CanvasHeight), CanvasScale,
                CameraOffset, out _canvasRect, out _);

            // Rounded dark glass background.
            RectTransform backgroundRect = NonsenseUI.Rect("Background", _canvasRect);
            NonsenseUI.Stretch(backgroundRect);
            Image background = backgroundRect.gameObject.AddComponent<Image>();
            background.sprite = NonsenseSprites.Rounded(8);
            background.type = Image.Type.Sliced;
            background.color = new Color(0.04f, 0.045f, 0.06f, 0.78f);
            background.raycastTarget = false;
            NonsenseMenu.Mods.Visual.Shaders.GlassTarget.Mark(background, true);

            // Single text block; no layout components, so it stays cheap.
            RectTransform labelRect = NonsenseUI.Rect("Label", _canvasRect);
            NonsenseUI.Stretch(labelRect, 12f, 12f, 8f, 8f);
            _label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
            if (NonsenseUI.Font != null) _label.font = NonsenseUI.Font;
            _label.fontSize = 24f;
            _label.color = Color.white;
            _label.alignment = TextAlignmentOptions.TopLeft;
            _label.raycastTarget = false;
            _label.richText = true;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.overflowMode = TextOverflowModes.Overflow;

            // Hidden until the first LateUpdate decides the config state.
            _canvas.gameObject.SetActive(false);
        }

        // -----------------------------------------------------------------
        // Per-frame update
        // -----------------------------------------------------------------

        private void LateUpdate()
        {
            if (_config == null) return;

            // The ArrayList + watermark replaces this text HUD while it is on.
            bool enabled = _config.HudEnabled.Value && !_config.ArrayListOn.Value;

            if (_canvas == null)
            {
                if (enabled) CreateHud();
                return;
            }

            if (_canvas.gameObject.activeSelf != enabled)
            {
                _canvas.gameObject.SetActive(enabled);
            }
            if (!enabled) return;

            // If the game swaps cameras (third-person mods, VR re-init), re-parent.
            Camera camera = NonsenseMenuBehaviour.ResolveViewCamera();
            if (camera != null && camera != _camera)
            {
                _camera = camera;
                _canvas.worldCamera = camera;
                _canvas.transform.SetParent(camera.transform, false);
                _canvasRect.localPosition = CameraOffset;
                _canvasRect.localRotation = Quaternion.identity;
            }

            UpdateFps();
            if (OverlayText.Due(ref _nextText)) RebuildText();
        }

        private void UpdateFps()
        {
            _fpsAccum += Time.unscaledDeltaTime;
            _fpsFrames++;
            if (_fpsAccum < 0.25f) return;

            _fps = _fpsFrames / _fpsAccum;
            _fpsAccum = 0f;
            _fpsFrames = 0;
        }

        private void RebuildText()
        {
            _lines.Clear();
            _activeMods.Clear();

            string playerName = "Local";
            if (VRRig.LocalRig != null && !string.IsNullOrEmpty(VRRig.LocalRig.playerNameVisible))
            {
                playerName = VRRig.LocalRig.playerNameVisible;
            }

            if (_config.HudModName.Value) _lines.Add("<b>Nonsense " + PluginInfo.DisplayVersion + "</b>");
            if (_config.HudPlayerName.Value) _lines.Add("Player: " + playerName);
            if (_config.HudFps.Value) _lines.Add("FPS: " + (_fps > 0f ? Mathf.RoundToInt(_fps).ToString() : "-"));

            if (_config.HudArrayList.Value)
            {
                CollectActiveMods();
                _lines.Add("Active: " + (_activeMods.Count > 0 ? string.Join(", ", _activeMods) : "None"));

                if (JoystickFlyController.IsFlying)
                {
                    _lines.Add("Fly aim: " + (_config.FlyDirection.Value == 1 ? "controller" : "head") +
                               " | D" + _config.FlyDeadzone.Value.ToString("0.00") +
                               " | Accel " + _config.FlyAcceleration.Value.ToString("0.0"));
                }
            }

            _builder.Length = 0;
            for (int i = 0; i < _lines.Count; i++)
            {
                if (i > 0) _builder.Append('\n');
                _builder.Append(_lines[i]);
            }
            OverlayText.Set(_label, _builder.ToString());
        }

        /// <summary>Everything the HUD lists under "Active:". Add new mods here.</summary>
        private void CollectActiveMods()
        {
            if (HandLinkBlockPatch.Enabled) _activeMods.Add("HandLink");
            if (JoystickFlyController.IsFlying) _activeMods.Add("Fly");
            if (_config.GunEnabled.Value) _activeMods.Add("Gun");
            if (_config.EspEnabled.Value) _activeMods.Add("ESP Box");
            if (_config.EspSkeleton.Value) _activeMods.Add("Skeleton");
            if (_config.EspNames.Value) _activeMods.Add("ESP Names");
            if (_config.EspTracers.Value) _activeMods.Add("ESP Tracers");
            if (_config.EspChams.Value) _activeMods.Add("ESP Chams");
            if (_config.EspMarker.Value) _activeMods.Add("ESP Marker");
            if (_config.EspCosmeticTags.Value) _activeMods.Add("Cosmetic ESP");
            if (_config.CosmeticNotifications.Value) _activeMods.Add("Cosmetic Notify");

            IReadOnlyList<Mod> mods = ModRegistry.DiscoveredMods;
            for (int i = 0; i < mods.Count && _activeMods.Count < 8; i++)
            {
                Mod m = mods[i];
                if (m != null && m.Enabled && m.IsActive && m.Name != "GunLib")
                {
                    if (!_activeMods.Contains(m.Name)) _activeMods.Add(m.Name);
                }
            }
        }
    }
}
