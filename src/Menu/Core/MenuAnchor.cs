using UnityEngine;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Util;
using CascadeMenu.Mods.Overlays;
using CascadeMenu.Mods.Cosmetics;
using CascadeMenu.Mods.Desktop;
using CascadeMenu.Mods.Flight;
using CascadeMenu.Mods.Fun;
using CascadeMenu.Mods.Game;
using CascadeMenu.Mods.Movement;
using CascadeMenu.Mods.Performance;
using CascadeMenu.Mods.Player;
using CascadeMenu.Mods.Snake;
using CascadeMenu.Mods.Tools;
using CascadeMenu.Mods.Visual;

namespace CascadeMenu.Menu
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
    /// All the maths lives here so <see cref="CascadeMenuBehaviour"/> stays about
    /// input and rebuilding.
    /// </summary>
    internal static class MenuAnchor
    {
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

            float distance = Mathf.Max(0.3f, config.Distance.Value);

            // Heights are measured from the floor under you, not from world zero:
            // every Gorilla Tag map sits at a different height, and a fixed world
            // height put the menu far above or below you after teleporting to
            // another map (so it seemed not to open at all).
            float floor = FloorBelow(head.position);
            float headHeight = head.position.y - floor;
            float threshold = config.MenuRaiseAbove.Value;

            // Fixed height above the floor, except when the head is above the
            // threshold: then the menu is lifted by exactly how much it exceeds it.
            float height = config.MenuHeight.Value;
            if (headHeight > threshold)
            {
                height += headHeight - threshold;
            }
            height += floor;

            // Never out of sight: stay within reach of eye level whatever the map.
            height = Mathf.Clamp(height, head.position.y - 0.9f, head.position.y + 0.08f);

            // Use the horizontal head position so leaning forward does not push
            // the menu further away.
            position = new Vector3(head.position.x, 0f, head.position.z) + flatForward * distance;
            position.y = height;
        }

        /// <summary>The floor under the head (ray down); falls back to standing height when none is found.</summary>
        private static float FloorBelow(Vector3 head)
        {
            int mask = Physics.DefaultRaycastLayers;
            try
            {
                GorillaLocomotion.GTPlayer player = GorillaLocomotion.GTPlayer.Instance;
                if (player != null && player.locomotionEnabledLayers.value != 0) mask = player.locomotionEnabledLayers.value;
            }
            catch { }
            RaycastHit hit;
            if (Physics.Raycast(head + Vector3.up * 0.1f, Vector3.down, out hit, 4f, mask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return head.y - 1.6f;
        }

        /// <summary>True when the menu is too far from the player to be usable.</summary>
        internal static bool NeedsReanchor(MenuConfig config, Vector3 menuPosition, Vector3 headPosition)
        {
            if (config == null) return false;

            float limit = config.MenuReanchorDistance.Value;
            if (limit <= 0.01f) return false;

            Vector3 a = new Vector3(menuPosition.x, 0f, menuPosition.z);
            Vector3 b = new Vector3(headPosition.x, 0f, headPosition.z);
            return Vector3.Distance(a, b) > limit;
        }
    }
}
