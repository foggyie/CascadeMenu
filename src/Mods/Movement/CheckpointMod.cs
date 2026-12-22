using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// Checkpoint: one button, two actions.
    ///  - Hold it for a second: save a checkpoint where you stand.
    ///  - Tap it: warp back to your checkpoint (velocity cleared).
    /// Desktop: F8 taps, Shift+F8 saves. The checkpoint is a pulsing ring with
    /// a beam of light so you can find it from across the map.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Movement")]
    public sealed class CheckpointMod : Mod
    {
        private const float HoldToSave = 0.8f;

        private readonly VrBindSetting _bind;
        private bool _hasPoint;
        private Vector3 _point;
        private Quaternion _rotation;
        private float _heldSince = -1f;
        private bool _savedThisHold;
        private bool _showMarker = true;
        private Color _color = new Color(0.3f, 1f, 0.75f, 1f);

        private GameObject _marker;
        private LineRenderer _ring;
        private LineRenderer _beam;
        private const int RingPoints = 40;

        public CheckpointMod()
        {
            Name = "Checkpoint";
            isToggle = true;
            _bind = new VrBindSetting(this, VrButton.LeftPrimary);
            _bind.AddTo(s => AddSetting(s), "Checkpoint button");
            AddSetting(ModSetting.Toggle("marker", "Show marker", "Pulsing ring and light beam at your checkpoint",
                () => _showMarker, v => _showMarker = v));
            AddSetting(ModSetting.Info("how", "How to use", "Tap to warp back, hold to save",
                () => "Hold " + VrInput.Name(_bind.Button) + " to save, tap to return (F8 / Shift+F8)"));
            AddSetting(ModSetting.Info("where", "Checkpoint", "Where it is saved",
                () => _hasPoint ? (ModKit.Vec(_point) + "  ·  " + Mathf.RoundToInt(Vector3.Distance(ModKit.HeadPosition, _point)) + " m away") : "None saved yet"));
        }

        public override void OnDisable()
        {
            if (_marker != null) Object.Destroy(_marker);
            _marker = null;
            _heldSince = -1f;
        }

        public override void Update()
        {
            // Controller: hold = save, tap = return.
            bool held = _bind.Held();
            if (held)
            {
                if (_heldSince < 0f) { _heldSince = Time.time; _savedThisHold = false; }
                if (!_savedThisHold && Time.time - _heldSince >= HoldToSave)
                {
                    Save();
                    _savedThisHold = true;
                }
            }
            else if (_heldSince >= 0f)
            {
                if (!_savedThisHold) Return();
                _heldSince = -1f;
            }

            // Keyboard.
            Keyboard kb = NonsenseMenu.Mods.Core.ModKit.Keys;
            if (kb != null && kb.f8Key.wasPressedThisFrame && !DesktopControls.InputBlocked)
            {
                if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) Save();
                else Return();
            }

            UpdateMarker();
        }

        private void Save()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player == null) return;
            _point = player.transform.position;
            _rotation = player.transform.rotation;
            _hasPoint = true;
            ModKit.Notify("Checkpoint", "Saved");
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(true, 0.5f, 0.2f);
        }

        private void Return()
        {
            if (!_hasPoint)
            {
                ModKit.Notify("Checkpoint", "Hold " + VrInput.Name(_bind.Button) + " to save one first");
                return;
            }
            GTPlayer player = GTPlayer.Instance;
            if (player == null) return;
            try
            {
                player.TeleportTo(_point, _rotation, false, false);
                if (player.playerRigidBody != null) player.playerRigidBody.linearVelocity = Vector3.zero;
            }
            catch (System.Exception exception)
            {
                Plugin.Log?.LogWarning("Checkpoint teleport failed: " + exception.Message);
            }
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(false, 0.35f, 0.1f);
        }

        private void UpdateMarker()
        {
            if (!_hasPoint || !_showMarker)
            {
                if (_marker != null) _marker.SetActive(false);
                return;
            }

            if (_marker == null)
            {
                _marker = new GameObject("NonsenseCheckpoint");
                if (Plugin.Root != null) _marker.transform.SetParent(Plugin.Root.transform, false);
                _ring = ModKit.Line("Ring", _marker.transform, 30, 0.03f, true);
                _ring.positionCount = RingPoints;
                _beam = ModKit.Line("Beam", _marker.transform, 30, 0.06f);
                _beam.positionCount = 2;
            }
            _marker.SetActive(true);

            // Ring sits on the ground under the checkpoint.
            Vector3 ground = _point;
            RaycastHit hit;
            if (Physics.Raycast(_point + Vector3.up * 0.5f, Vector3.down, out hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                ground = hit.point + Vector3.up * 0.03f;
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
            float radius = 0.35f + 0.08f * pulse;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / RingPoints + Time.time * 0.8f;
                _ring.SetPosition(i, ground + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
            Color c = _color;
            c.a = 0.6f + 0.4f * pulse;
            _ring.startColor = c;
            _ring.endColor = c;

            _beam.SetPosition(0, ground);
            _beam.SetPosition(1, ground + Vector3.up * 6f);
            _beam.startColor = new Color(_color.r, _color.g, _color.b, 0.55f);
            _beam.endColor = new Color(_color.r, _color.g, _color.b, 0f);
            _beam.startWidth = 0.05f + 0.03f * pulse;
            _beam.endWidth = 0.01f;
        }
    }
}
