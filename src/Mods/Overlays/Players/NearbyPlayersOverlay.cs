using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.UI;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// Nearby Players: the closest players with their distance and an arrow
    /// pointing toward them from where you are looking. Looks great as an
    /// ImGui HUD (Settings → Dear ImGui → Overlays → ImGui HUDs).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class NearbyPlayersOverlay : OverlayMod
    {
        private static readonly string[] Arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };

        private readonly List<KeyValuePair<float, VRRig>> _sorted = new List<KeyValuePair<float, VRRig>>();
        private readonly StringBuilder _text = new StringBuilder(256);
        private int _rows = 5;

        public NearbyPlayersOverlay()
        {
            Name = "Nearby Players";
            DefaultAnchor = HudAnchor.MidRight;
            DefaultSlot = 0;
            Design = HudDesign.WindowCard;
            AccentColor = new Color(0.55f, 0.9f, 0.6f, 1f);
            BadgeIcon = NonsenseIcon.Person;
            CardWidth = 300f;
            CardHeight = 150f;
            FontSize = 16f;
            RefreshInterval = 0.2f;
            AddSetting(ModSetting.Stepper("rows", "Players shown", "How many of the closest players to list",
                1, 10, () => _rows, v => _rows = v));
        }

        public override void Update() { }

        protected override string Build()
        {
            Transform head = ModKit.Head;
            List<VRRig> rigs = PlayerActions.GetRemoteRigs();
            if (head == null || rigs == null || rigs.Count == 0) return "<color=#8E9BAE>Nobody nearby</color>";

            _sorted.Clear();
            for (int i = 0; i < rigs.Count; i++)
            {
                VRRig rig = rigs[i];
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                _sorted.Add(new KeyValuePair<float, VRRig>(Vector3.Distance(head.position, rig.transform.position), rig));
            }
            if (_sorted.Count == 0) return "<color=#8E9BAE>Nobody nearby</color>";
            _sorted.Sort((a, b) => a.Key.CompareTo(b.Key));

            _text.Length = 0;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            int shown = Mathf.Min(_rows, _sorted.Count);
            for (int i = 0; i < shown; i++)
            {
                VRRig rig = _sorted[i].Value;
                Vector3 to = Vector3.ProjectOnPlane(rig.transform.position - head.position, Vector3.up);
                float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
                int slot = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / 45f) % 8;
                string name = rig.Creator != null ? PlayerActions.SafeName(rig.Creator) : "Player";
                if (name.Length > 14) name = name.Substring(0, 14);
                float d = _sorted[i].Key;
                string col = d < 3f ? "#FF7A6B" : d < 10f ? "#FFD36B" : "#8BE39A";
                if (i > 0) _text.Append('\n');
                _text.Append("<color=").Append(col).Append("><b>").Append(Arrows[slot]).Append(' ')
                     .Append(d.ToString("0.0", CultureInfo.InvariantCulture)).Append(" m</b></color>  ").Append(name);
            }
            if (_sorted.Count > shown) _text.Append("\n<color=#8E9BAE>+").Append(_sorted.Count - shown).Append(" more</color>");
            return _text.ToString();
        }
    }
}
