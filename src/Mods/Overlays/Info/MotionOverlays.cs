using System.Globalization;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// Air Time: how long and how far each jump goes. Shows the jump in
    /// progress live, your last landing, and your session records.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class AirTimeOverlay : OverlayMod
    {
        private bool _airborne;
        private float _takeoffTime;
        private Vector3 _takeoffPos;
        private float _peakY;
        private float _lastTime, _lastDistance, _lastHeight;
        private float _bestTime, _bestDistance;
        private int _jumps;

        public AirTimeOverlay()
        {
            Name = "Air Time";
            DefaultAnchor = HudAnchor.BottomLeft;
            DefaultSlot = 0;
            Design = HudDesign.KeyCap;
            AccentColor = new Color(0.45f, 0.75f, 1f, 1f);
            BadgeIcon = NonsenseIcon.ArrowUp;
            CardWidth = 320f;
            CardHeight = 118f;
            FontSize = 17.5f;
            RefreshInterval = 0.05f;
        }

        protected override void OnOverlayStarted()
        {
            _airborne = false;
        }

        public override void Update()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player == null) return;
            bool grounded = player.BodyOnGround || player.IsGroundedHand;
            Vector3 pos = player.transform.position;

            if (!grounded && !_airborne)
            {
                _airborne = true;
                _takeoffTime = Time.time;
                _takeoffPos = pos;
                _peakY = pos.y;
            }
            else if (_airborne)
            {
                _peakY = Mathf.Max(_peakY, pos.y);
                if (grounded)
                {
                    _airborne = false;
                    float time = Time.time - _takeoffTime;
                    // Ignore tiny hops and stumbles.
                    if (time < 0.15f) return;
                    _lastTime = time;
                    _lastDistance = Flat(pos - _takeoffPos);
                    _lastHeight = _peakY - _takeoffPos.y;
                    _jumps++;
                    if (time > _bestTime) _bestTime = time;
                    if (_lastDistance > _bestDistance) _bestDistance = _lastDistance;
                }
            }
        }

        protected override string Build()
        {
            string head;
            if (_airborne)
            {
                GTPlayer player = GTPlayer.Instance;
                float t = Time.time - _takeoffTime;
                float d = player != null ? Flat(player.transform.position - _takeoffPos) : 0f;
                head = "<color=#73BFFF><b>AIRBORNE</b></color>  <b>" + F(t, "0.00") + "s</b>  " + F(d, "0.0") + " m";
            }
            else
            {
                head = "<color=#73BFFF><b>AIR TIME</b></color>  last " + F(_lastTime, "0.00") + "s · " +
                       F(_lastDistance, "0.0") + " m · ↑" + F(_lastHeight, "0.0") + " m";
            }
            return head + "\n" +
                   "<size=85%><color=#8E9BAE>Best</color> " + F(_bestTime, "0.00") + "s  " +
                   "<color=#8E9BAE>Longest</color> " + F(_bestDistance, "0.0") + " m  " +
                   "<color=#8E9BAE>Jumps</color> " + _jumps + "</size>";
        }

        private static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }

        private static string F(float value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// G-Force meter: live acceleration in g with a gauge, a peak-hold value
    /// that slowly decays, and a color that goes from calm to red-line.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class GForceOverlay : OverlayMod
    {
        private const float Gravity = 9.81f;

        private Vector3 _lastVelocity;
        private bool _hasLast;
        private float _g;
        private float _peak;
        private float _maxSession;

        public GForceOverlay()
        {
            Name = "G-Force";
            DefaultAnchor = HudAnchor.BottomRight;
            DefaultSlot = 4;
            Design = HudDesign.GaugeWindow;
            AccentColor = new Color(1f, 0.45f, 0.35f, 1f);
            BadgeIcon = NonsenseIcon.Bolt;
            CardWidth = 300f;
            CardHeight = 104f;
            FontSize = 18f;
            RefreshInterval = 0.05f;
        }

        protected override void OnOverlayStarted()
        {
            _hasLast = false;
            _g = 0f;
            _peak = 0f;
        }

        public override void Update()
        {
            GTPlayer player = GTPlayer.Instance;
            if (player == null || player.playerRigidBody == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 v = player.playerRigidBody.linearVelocity;
            if (!_hasLast)
            {
                _lastVelocity = v;
                _hasLast = true;
                return;
            }

            // Felt acceleration = change in velocity minus gravity's pull, in g.
            // Gorilla Tag applies its own gravity, so use a fixed 1 g rather than Physics.gravity.
            Vector3 accel = (v - _lastVelocity) / dt + Vector3.up * Gravity;
            _lastVelocity = v;
            float g = accel.magnitude / Gravity;
            if (float.IsNaN(g) || g > 50f) return; // teleports

            _g = Mathf.Lerp(_g, g, 1f - Mathf.Exp(-10f * dt));
            _peak = Mathf.Max(_peak - dt * 0.8f, _g);
            _maxSession = Mathf.Max(_maxSession, _g);
        }

        protected override string Build()
        {
            GaugeValue = Mathf.Clamp01(_g / 5f);
            string color = _g < 1.5f ? "#6CFF9E" : (_g < 3f ? "#FFC740" : "#FF5A4E");
            return "<color=" + color + "><b>" + _g.ToString("0.00", CultureInfo.InvariantCulture) + " g</b></color>  " +
                   "<size=85%><color=#8E9BAE>peak</color> " + _peak.ToString("0.0", CultureInfo.InvariantCulture) + "</size>\n" +
                   "<size=80%><color=#8E9BAE>session max " + _maxSession.ToString("0.0", CultureInfo.InvariantCulture) + " g</color></size>";
        }
    }
}
