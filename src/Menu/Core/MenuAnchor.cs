using UnityEngine;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Desktop;
using NonsenseMenu.Mods.Flight;
using NonsenseMenu.Mods.Fun;
using NonsenseMenu.Mods.Game;
using NonsenseMenu.Mods.Movement;
using NonsenseMenu.Mods.Performance;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Snake;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Visual;

namespace NonsenseMenu.Menu
{
    /// <summary>
    /// Works out where the menu should sit in the world.
    ///
    /// Rules (matching the requested behaviour):
    /// - Spawn in world space in front of the head, centred on the view.
    /// - Ignore head roll: the pose is built from a flattened forward vector, so
    ///   tilting the head sideways never tilts the menu.
    /// - Keep a fixed height. The menu does not bob with the head; it only spawns
    ///   higher once the head passes the configured threshold.
    /// - After spawning it is a static world object. It is only re-spawned when
    ///   the player walks further away than the configured distance.
    ///
    /// All the maths lives here so <see cref="NonsenseMenuBehaviour"/> stays about
    /// input and rebuilding.
    /// </summary>
    internal static class MenuAnchor
    {
        /// <summary>
        /// How big the player is (1 = normal). A size changer can make you tiny:
        /// the menu then shrinks and moves in with you so it stays in reach.
        /// </summary>
        internal static float PlayerScale
        {
            get
            {
                GorillaLocomotion.GTPlayer player = GorillaLocomotion.GTPlayer.Instance;
                float scale = player != null ? player.scale : 1f;
                if (float.IsNaN(scale) || scale <= 0f) return 1f;
                return Mathf.Clamp(scale, 0.03f, 3f);
            }
        }

        /// <summary>Compute a level, roll-free pose in front of the view camera.</summary>
        internal static void GetPose(MenuConfig config, Camera camera, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (camera == null || config == null) return;

            Transform head = camera.transform;

            // Flatten the view direction so pitch/roll cannot rotate the menu.
            Vector3 flatForward = new Vector3(head.forward.x, 0f, head.forward.z);
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                // Looking straight up or down: fall back to the camera yaw.
                flatForward = Quaternion.Euler(0f, head.eulerAngles.y, 0f) * Vector3.forward;
            }
            flatForward.Normalize();

            // LookRotation(forward, worldUp) is always upright -> no roll.
            rotation = Quaternion.LookRotation(flatForward, Vector3.up);

            float size = PlayerScale;
            float distance = Mathf.Max(0.3f, config.Distance.Value) * size;

            // Heights are measured from the floor under you, not from world zero:
            // every Gorilla Tag map sits at a different height, and a fixed world
            // height put the menu far above or below you after teleporting to
            // another map (so it seemed not to open at all).
            float floor = FloorBelow(head.position, size);
            float headHeight = head.position.y - floor;
            float threshold = config.MenuRaiseAbove.Value * size;

            // Fixed height above the floor, except when the head is above the
            // threshold: then the menu is lifted by exactly how much it exceeds it.
            float height = config.MenuHeight.Value * size;
            if (headHeight > threshold)
            {
                height += headHeight - threshold;
            }
            height += floor;

            // Never out of sight: stay within reach of eye level whatever the map.
            height = Mathf.Clamp(height, head.position.y - 0.9f * size, head.position.y + 0.08f * size);

            // Use the horizontal head position so leaning forward does not push
            // the menu further away.
            position = new Vector3(head.position.x, 0f, head.position.z) + flatForward * distance;
            position.y = height;
        }

        /// <summary>The floor under the head (ray down); falls back to standing height when none is found.</summary>
        private static float FloorBelow(Vector3 head, float size)
        {
            int mask = Physics.DefaultRaycastLayers;
            try
            {
                GorillaLocomotion.GTPlayer player = GorillaLocomotion.GTPlayer.Instance;
                if (player != null && player.locomotionEnabledLayers.value != 0) mask = player.locomotionEnabledLayers.value;
            }
            catch { }
            RaycastHit hit;
            if (Physics.Raycast(head + Vector3.up * (0.1f * size), Vector3.down, out hit, 4f * Mathf.Max(size, 0.25f), mask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return head.y - 1.6f * size;
        }

        /// <summary>True when the menu is too far from the player to be usable.</summary>
        internal static bool NeedsReanchor(MenuConfig config, Vector3 menuPosition, Vector3 headPosition)
        {
            if (config == null) return false;

            float limit = config.MenuReanchorDistance.Value;
            if (limit <= 0.01f) return false;
            limit *= PlayerScale;

            Vector3 a = new Vector3(menuPosition.x, 0f, menuPosition.z);
            Vector3 b = new Vector3(headPosition.x, 0f, headPosition.z);
            return Vector3.Distance(a, b) > limit;
        }
    }
}
