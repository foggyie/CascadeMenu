using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using Photon.Pun;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Smooth Rig: sends your rig 50 times a second (Photon send rate and
    /// serialization rate both 50), so other players see you move smoother.
    /// Turning it off puts the game's own rates back.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class SmoothRigMod : Mod
    {
        private const int Rate = 50;
        private int _oldSend = -1, _oldSerialize = -1;
        private float _next;

        public SmoothRigMod()
        {
            Name = "Smooth Rig";
            isToggle = true;
            AddSetting(ModSetting.Info("rates", "Rates now", "How often your rig is sent (updates per second)",
                () => "Send " + PhotonNetwork.SendRate + " · Serialize " + PhotonNetwork.SerializationRate));
            AddSetting(ModSetting.Info("note", "Note", "What this changes",
                () => "Others see you smoother; uses more network"));
        }

        public override void OnEnable()
        {
            _oldSend = PhotonNetwork.SendRate;
            _oldSerialize = PhotonNetwork.SerializationRate;
            _next = 0f;
        }

        public override void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;   // the game can set them again, so keep them at 50
            // Send rate first: serialization can't be higher than it.
            if (PhotonNetwork.SendRate != Rate) PhotonNetwork.SendRate = Rate;
            if (PhotonNetwork.SerializationRate != Rate) PhotonNetwork.SerializationRate = Rate;
        }

        public override void OnDisable()
        {
            if (_oldSend <= 0 || _oldSerialize <= 0) return;
            // Lower serialization first, then send rate, so it is never above it.
            PhotonNetwork.SerializationRate = _oldSerialize;
            PhotonNetwork.SendRate = _oldSend;
        }
    }

    /// <summary>
    /// Snappy Rig: other players' rigs jump straight to where they really are
    /// instead of gliding there, so you see them with no easing lag (it can
    /// look a bit jittery). Only changes what you see.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class SnappyRigMod : Mod
    {
        private readonly Dictionary<VRRig, Vector2> _old = new Dictionary<VRRig, Vector2>();
        private float _body = 1f;
        private float _fingers = 1f;
        private float _next;

        public SnappyRigMod()
        {
            Name = "Snappy Rig";
            isToggle = true;
            AddSetting(ModSetting.Slider("body", "Body snap", "How fast others' bodies catch up: 100% = straight away",
                0.2f, 1f, () => _body, v => { _body = v; _next = 0f; }, v => Mathf.RoundToInt(v * 100f) + "%"));
            AddSetting(ModSetting.Slider("fingers", "Finger snap", "How fast others' fingers catch up: 100% = straight away",
                0.2f, 1f, () => _fingers, v => { _fingers = v; _next = 0f; }, v => Mathf.RoundToInt(v * 100f) + "%"));
        }

        public override void OnEnable()
        {
            _next = 0f;
        }

        public override void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            for (int i = 0; i < rigs.Count; i++)
            {
                VRRig rig = rigs[i];
                if (rig == null || rig.isOfflineVRRig) continue;
                if (!_old.ContainsKey(rig)) _old[rig] = new Vector2(rig.lerpValueBody, rig.lerpValueFingers);
                rig.lerpValueBody = _body;
                rig.lerpValueFingers = _fingers;
            }
        }

        public override void OnDisable()
        {
            foreach (KeyValuePair<VRRig, Vector2> pair in _old)
            {
                if (pair.Key == null) continue;
                pair.Key.lerpValueBody = pair.Value.x;
                pair.Key.lerpValueFingers = pair.Value.y;
            }
            _old.Clear();
        }
    }
}
