using UnityEngine;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// Sphere stand-ins for every player (body + both hands) that the screen
    /// shader traces shadow rays against. The rig list is refreshed once a
    /// second; positions are read every frame.
    /// </summary>
    internal sealed class PlayerCasters
    {
        internal const int Max = 48; // matches NONSENSE_MAX_CASTERS in the shader (16 players x 3)

        /// <summary>xyz centre, w radius. Always Max long (the shader array size is fixed).</summary>
        internal readonly Vector4[] Spheres = new Vector4[Max];

        private VRRig[] _rigs = new VRRig[0];
        private float _nextRefresh;

        /// <summary>Fills <see cref="Spheres"/> with players within 15 m of <paramref name="eye"/>; returns how many are valid.</summary>
        internal int Collect(Vector3 eye)
        {
            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 1f;
                _rigs = Object.FindObjectsByType<VRRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            }

            int count = 0;
            for (int i = 0; i < _rigs.Length && count + 3 <= Max; i++)
            {
                VRRig rig = _rigs[i];
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                // Real size from the transform (rig.scaleFactor is not the player's size and
                // made the spheres huge, which cut lit holes into the shadows).
                float scale = Mathf.Clamp(rig.transform.lossyScale.y, 0.2f, 1.6f);

                // Body: just below the head (the rig root sits near the head).
                Vector3 head = rig.headConstraint != null ? rig.headConstraint.position : rig.transform.position;
                if ((head - eye).sqrMagnitude > 15f * 15f) continue;
                Spheres[count++] = Sphere(head - Vector3.up * (0.28f * scale), 0.32f * scale);
                Vector3 hand;
                if (TryHand(rig.leftHand, out hand)) Spheres[count++] = Sphere(hand, 0.11f * scale);
                if (TryHand(rig.rightHand, out hand)) Spheres[count++] = Sphere(hand, 0.11f * scale);
            }
            for (int i = count; i < Max; i++) Spheres[i] = Vector4.zero;
            return count;
        }

        private static bool TryHand(VRMap map, out Vector3 position)
        {
            position = Vector3.zero;
            if (map == null || map.rigTarget == null) return false;
            position = map.rigTarget.position;
            return true;
        }

        private static Vector4 Sphere(Vector3 centre, float radius)
        {
            return new Vector4(centre.x, centre.y, centre.z, radius);
        }
    }
}
