using System;
using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Player
{
    /// <summary>
    /// Anti Tag Cheats (defensive, fair): while you are the room's master
    /// client, the game asks YOUR client to approve every tag. This mod turns
    /// down tags that no real player could have made, for EVERY player in the
    /// room (you included), so it stops cheaters without making anyone
    /// untaggable:
    ///  - Tag guns / remote tags: the tagger's hands and body were too far from
    ///    the person tagged (the game itself only checks this in Infection, at
    ///    6 m; in classic Tag it doesn't check at all).
    ///  - Teleport tags: the tagger jumped an impossible distance just before
    ///    tagging (tag guns that teleport next to you, tag, and go back).
    ///  - Tag-all floods: one player tagging several people within a second.
    ///  - Optional: tags through walls.
    /// Tags you receive while you are NOT master are decided by the master's
    /// game, so nothing on your side can (or does) change them.
    ///
    /// Inspired by the tag-validation idea in the user's AntiTag project; the
    /// parts of that project that make a player untaggable (godmode, hitbox
    /// shrinking, auto-dodge, rig desync) are deliberately not included.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Player")]
    public sealed class TagGuardMod : Mod
    {
        private static Harmony _harmony;
        private static bool _active;

        private static float _maxReach = 4f;
        private static float _teleportDistance = 14f;
        private static int _maxTagsPerSecond = 3;
        private static bool _lineOfSight;
        private static bool _notify = true;

        private static int _blocked;
        private static string _last = "None yet";

        // tagger actor -> recent tag times (flood check)
        private static readonly Dictionary<int, List<float>> _tagTimes = new Dictionary<int, List<float>>();
        // rig -> recent positions (teleport check)
        private static readonly Dictionary<VRRig, List<Sample>> _trail = new Dictionary<VRRig, List<Sample>>();
        private static float _nextSample;
        // one decision per tag: overrides call base.ReportTag, so the prefix can run twice
        private static int _decidedFrame = -1;
        private static int _decidedTagged, _decidedTagger;
        private static bool _decision = true;

        private struct Sample { public float Time; public Vector3 Position; }

        public TagGuardMod()
        {
            Name = "Anti Tag Cheats";
            isToggle = true;
            AddSetting(ModSetting.Info("status", "Status", "Only the master client approves tags",
                () => !_active ? "Off" : (IsMaster() ? "Guarding this room" : "Waiting: you're not master"),
                () => _active && !IsMaster()));
            AddSetting(ModSetting.Info("blocked", "Blocked", "Cheated tags turned down this session",
                () => _blocked + (_blocked > 0 ? "  ·  last: " + _last : "")));
            AddSetting(ModSetting.Slider("reach", "Max reach", "How far a tagger's hand or body may be from the person they tag",
                2.5f, 8f, () => _maxReach, v => _maxReach = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Slider("teleport", "Teleport limit", "Moving farther than this in the last second before a tag counts as a teleport",
                8f, 30f, () => _teleportDistance, v => _teleportDistance = v, v => v.ToString("0") + " m"));
            AddSetting(ModSetting.Stepper("flood", "Tags per second", "More tags than this from one player within a second is a tag-all flood",
                1, 5, () => _maxTagsPerSecond, v => _maxTagsPerSecond = v));
            AddSetting(ModSetting.Toggle("los", "Block through walls", "Also refuse tags made through solid walls (can rarely catch a tag around a corner)",
                () => _lineOfSight, v => _lineOfSight = v));
            AddSetting(ModSetting.Toggle("notify", "Notify", "Show a notification when a cheated tag is blocked",
                () => _notify, v => _notify = v));
        }

        public override void OnEnable()
        {
            Patch();
            _active = true;
            _tagTimes.Clear();
            _trail.Clear();
        }

        public override void OnDisable()
        {
            _active = false;
            _tagTimes.Clear();
            _trail.Clear();
        }

        /// <summary>Records where every player is, a few times a second, for the teleport check.</summary>
        public override void Update()
        {
            if (!_active || Time.time < _nextSample) return;
            _nextSample = Time.time + 0.1f;
            if (!IsMaster()) { if (_trail.Count > 0) _trail.Clear(); return; }
            try
            {
                if (!VRRigCache.isInitialized) return;
                float now = Time.time;
                var seen = new HashSet<VRRig>();
                foreach (VRRig rig in VRRigCache.ActiveRigs)
                {
                    if (rig == null) continue;
                    seen.Add(rig);
                    if (!_trail.TryGetValue(rig, out List<Sample> list)) { list = new List<Sample>(); _trail[rig] = list; }
                    list.Add(new Sample { Time = now, Position = rig.transform.position });
                    list.RemoveAll(s => now - s.Time > 1.2f);
                }
                if (_trail.Count > seen.Count)
                {
                    var gone = new List<VRRig>();
                    foreach (VRRig rig in _trail.Keys) if (rig == null || !seen.Contains(rig)) gone.Add(rig);
                    foreach (VRRig rig in gone) _trail.Remove(rig);
                }
            }
            catch { }
        }

        private static bool IsMaster()
        {
            try { return NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom && NetworkSystem.Instance.IsMasterClient; }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        private static void Patch()
        {
            if (_harmony != null) return;
            _harmony = new Harmony("nonsense.tagguard");
            // ReportTag(NetPlayer taggedPlayer, NetPlayer taggingPlayer) runs on the master client.
            foreach (Type type in new[] { typeof(GorillaGameManager), typeof(GorillaTagManager), typeof(GorillaHuntManager) })
            {
                try
                {
                    MethodBase target = AccessTools.DeclaredMethod(type, "ReportTag", new[] { typeof(NetPlayer), typeof(NetPlayer) });
                    if (target == null) { Plugin.Log?.LogInfo("Anti Tag Cheats: " + type.Name + ".ReportTag not found, skipped."); continue; }
                    _harmony.Patch(target, prefix: new HarmonyMethod(typeof(TagGuardMod), nameof(ReportTagPrefix)));
                }
                catch (Exception e) { Plugin.Log?.LogWarning("Anti Tag Cheats patch failed for " + type.Name + ": " + e.Message); }
            }
        }

        private static bool ReportTagPrefix(NetPlayer taggedPlayer, NetPlayer taggingPlayer)
        {
            if (!_active || taggedPlayer == null || taggingPlayer == null || !IsMaster()) return true;
            try
            {
                // The same tag reaching an override and then its base: decide once.
                if (_decidedFrame == Time.frameCount && _decidedTagged == taggedPlayer.ActorNumber && _decidedTagger == taggingPlayer.ActorNumber)
                    return _decision;
                _decidedFrame = Time.frameCount;
                _decidedTagged = taggedPlayer.ActorNumber;
                _decidedTagger = taggingPlayer.ActorNumber;
                string reason = Check(taggedPlayer, taggingPlayer);
                _decision = reason == null;
                if (!_decision) Block(taggingPlayer, taggedPlayer, reason);
                return _decision;
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Anti Tag Cheats: " + e.Message);
                return true;   // never break legit tags on an error
            }
        }

        /// <summary>Null when the tag looks legitimate, else why it doesn't.</summary>
        private static string Check(NetPlayer tagged, NetPlayer tagger)
        {
            if (tagged.ActorNumber == tagger.ActorNumber) return null;

            // Flood: too many tags from one player within a second (tag all).
            float now = Time.time;
            if (!_tagTimes.TryGetValue(tagger.ActorNumber, out List<float> times)) { times = new List<float>(); _tagTimes[tagger.ActorNumber] = times; }
            times.RemoveAll(t => now - t > 1f);
            times.Add(now);
            if (times.Count > _maxTagsPerSecond) return "tag-all flood";

            VRRig taggerRig = GorillaGameManager.StaticFindRigForPlayer(tagger);
            VRRig taggedRig = GorillaGameManager.StaticFindRigForPlayer(tagged);
            if (taggerRig == null || taggedRig == null) return null;   // can't judge: let the game decide

            // Reach: closest of the tagger's hands / body to the tagged body / head.
            Vector3 body = taggedRig.transform.position;
            Vector3 head = taggedRig.headMesh != null ? taggedRig.headMesh.transform.position : body;
            float reach = Mathf.Min(Dist(taggerRig.transform.position, body, head),
                          Mathf.Min(Dist(taggerRig.rightHandTransform, body, head), Dist(taggerRig.leftHandTransform, body, head)));
            if (reach > _maxReach) return "tag from " + reach.ToString("0.0") + " m away";

            // Teleport: the tagger covered an impossible distance in the last second.
            if (_trail.TryGetValue(taggerRig, out List<Sample> trail))
            {
                Vector3 p = taggerRig.transform.position;
                float jump = 0f;
                foreach (Sample s in trail) if (now - s.Time <= 1f) jump = Mathf.Max(jump, Vector3.Distance(p, s.Position));
                if (jump > _teleportDistance) return "teleported " + jump.ToString("0") + " m to tag";
            }

            // Through walls (optional).
            if (_lineOfSight)
            {
                int mask = GorillaLocomotion.GTPlayer.LocomotionEnabledLayers;
                Vector3 from = taggerRig.headMesh != null ? taggerRig.headMesh.transform.position : taggerRig.transform.position;
                if (Physics.Linecast(from, head, mask) && Physics.Linecast(from, body, mask)) return "tag through a wall";
            }
            return null;
        }

        private static float Dist(Transform t, Vector3 body, Vector3 head)
        {
            return t == null ? float.MaxValue : Dist(t.position, body, head);
        }

        private static float Dist(Vector3 p, Vector3 body, Vector3 head)
        {
            return Mathf.Min(Vector3.Distance(p, body), Vector3.Distance(p, head));
        }

        private static void Block(NetPlayer tagger, NetPlayer tagged, string reason)
        {
            _blocked++;
            string who = string.IsNullOrEmpty(tagger.NickName) ? "Someone" : tagger.NickName;
            string victim = tagged.IsLocal ? "you" : (string.IsNullOrEmpty(tagged.NickName) ? "a player" : tagged.NickName);
            _last = who + " (" + reason + ")";
            Plugin.Log?.LogInfo("Anti Tag Cheats: blocked " + who + " tagging " + victim + ": " + reason);
            if (_notify)
            {
                try { ModKit.Notify("Blocked cheated tag", who + " → " + victim + ": " + reason); }
                catch { }
            }
        }
    }
}
