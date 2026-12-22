using System;
using UnityEngine;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;

namespace NonsenseMenu.Mods.Tools
{
    /// <summary>
    /// Compatibility adapter for mods expecting Resurgence's GunLib API.
    /// Bridges all gun raycasting, visual beams, and trigger actions to Nonsense's GunLibController.
    /// </summary>
    public static class GunLib
    {
        public static void Update(Action<RaycastHit, VRRig, NetPlayer> onFire, float cooldown = 0.25f)
        {
            GunLibController.SetActiveGun(onFire, cooldown);
        }

        public static void Cleanup()
        {
            GunLibController.ClearActiveGun();
        }

        public static void CycleGunColor()
        {
            GunLibController.CycleColor();
        }

        public static void ToggleSmoothness()
        {
            // Nonsense's direct LineRenderer is already smooth and performant
        }
    }
}

