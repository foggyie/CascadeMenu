using System;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using Photon.Pun;
using UnityEngine;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// Free Hoverboard (from the Dec 2026 update): drops one of your own free
    /// hoverboards in front of you so you can hop on. It uses the game's
    /// FreeHoverboardManager, which gives each player at most two boards and
    /// has its own spam limit, so this can't flood a room. It only ever drops
    /// your board, with your equipped board skin.
    /// </summary>
    [ModCategory("Movement")]
    public sealed class HoverboardMod : Mod
    {
        private float _ahead = 1.2f;

        public HoverboardMod()
        {
            Name = "Drop Hoverboard";
            isToggle = false;
            AddSetting(ModSetting.Slider("ahead", "Drop distance", "How far in front of you the board lands",
                0f, 3f, () => _ahead, v => _ahead = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Info("status", "Status", "Whether hoverboards work in this room",
                () => FreeHoverboardManager.instance != null ? "Ready" : "No hoverboards in this room / map"));
        }

        public override void Execute()
        {
            FreeHoverboardManager manager = FreeHoverboardManager.instance;
            GTPlayer player = ModKit.Player;
            if (manager == null)
            {
                ModKit.Notify("Hoverboard", "No free hoverboards in this room or map");
                return;
            }
            if (player == null) return;

            Transform head = player.headCollider != null ? player.headCollider.transform : player.transform;
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < 0.001f) flat = Vector3.forward;
            flat.Normalize();

            float scale = Mathf.Max(0.05f, player.scale);
            Vector3 feet = head.position;
            if (player.bodyCollider != null) feet.y = player.bodyCollider.bounds.min.y;
            else feet.y -= 1.1f * scale;

            Vector3 position = feet + flat * (_ahead * scale) + Vector3.up * (0.1f * scale);
            Quaternion rotation = Quaternion.LookRotation(flat, Vector3.up);

            int skin = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : FreeHoverboardManager.NoSkinActorNumber;
            try
            {
                manager.SendDropBoardRPC(position, rotation, Vector3.zero, Vector3.zero, Color.white, Vector3.one * scale, skin);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Hoverboard: " + e.Message);
                ModKit.Notify("Hoverboard", "Couldn't drop a board right now");
            }
        }
    }
}
