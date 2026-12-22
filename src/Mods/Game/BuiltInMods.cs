using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Player;
using GorillaLocomotion;
using UnityEngine;

namespace NonsenseMenu.Mods.Game
{
    // ---------------------------------------------------------------------
    // Switches the game already has: Nonsense just flips them for you.
    // ---------------------------------------------------------------------

    /// <summary>The game's own "disable movement" switch: your body stays put.</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class FreezeMovementMod : Mod
    {
        public FreezeMovementMod()
        {
            Name = "Freeze Movement";
            isToggle = true;
        }

        public override void Update()
        {
            GTPlayer p = GTPlayer.Instance;
            if (p != null && !p.disableMovement) p.disableMovement = true;
        }

        public override void OnDisable()
        {
            GTPlayer p = GTPlayer.Instance;
            if (p != null) p.disableMovement = false;
        }
    }

    /// <summary>The game's forced-underwater switch: swim through the air anywhere.</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class SwimAnywhereMod : Mod
    {
        public SwimAnywhereMod()
        {
            Name = "Swim Anywhere";
            isToggle = true;
        }

        public override void Update()
        {
            GTPlayer p = GTPlayer.Instance;
            if (p != null && !p.forcedUnderwater) p.forcedUnderwater = true;
        }

        public override void OnDisable()
        {
            GTPlayer p = GTPlayer.Instance;
            if (p != null) p.forcedUnderwater = false;
        }
    }

    /// <summary>
    /// The game's tag-radius override: how far from your hand a tag counts.
    /// The room host still only accepts tags within 6 m, so it is capped.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class TagReachMod : Mod
    {
        private float _radius = 0.6f;

        public TagReachMod()
        {
            Name = "Tag Reach";
            isToggle = true;
            AddSetting(ModSetting.Slider("radius", "Reach", "How far from your hands a tag reaches",
                0.2f, 2.5f, () => _radius, v => _radius = v, v => v.ToString("0.0") + " m"));
        }

        public override void Update()
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            if (tagger != null) tagger.SetTagRadiusOverrideThisFrame(_radius);
        }

        public override void LateUpdate()
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            if (tagger != null) tagger.SetTagRadiusOverrideThisFrame(_radius);
        }
    }

    /// <summary>The game's opt-out: sit out of the current game mode (you are not playing the round).</summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class SitOutMod : Mod
    {
        public SitOutMod()
        {
            Name = "Sit Out Of Game";
            isToggle = true;
        }

        public override void OnEnable()
        {
            try
            {
                if (VRRig.LocalRig != null) GorillaGameModes.GameMode.OptOut(VRRig.LocalRig);
                ModKit.Notify("Game", "You sit out of the game mode");
            }
            catch (System.Exception e) { Debug.LogWarning("[Nonsense] Sit out failed: " + e.Message); }
        }

        public override void OnDisable()
        {
            try
            {
                if (VRRig.LocalRig != null) GorillaGameModes.GameMode.OptIn(VRRig.LocalRig);
            }
            catch (System.Exception e) { Debug.LogWarning("[Nonsense] Opt in failed: " + e.Message); }
        }
    }
}
