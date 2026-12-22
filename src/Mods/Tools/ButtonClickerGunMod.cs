using System;
using UnityEngine;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Desktop;

namespace NonsenseMenu.Mods.Tools
{
    /// <summary>
    /// Button clicker (VR): aim the gun at any in-game button, near or far,
    /// and fire to press it, as if your hand touched it.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Tools")]
    public sealed class ButtonClickerGunMod : Mod
    {
        private readonly Action<RaycastHit, VRRig, NetPlayer> _fire;
        private float _reach = 0.35f;
        private readonly Collider[] _near = new Collider[32];

        public ButtonClickerGunMod()
        {
            Name = "Button Clicker";
            isToggle = true;
            _fire = Fire;
            AddSetting(ModSetting.Slider("reach", "Aim help", "How close to a button the shot has to land",
                0.1f, 1f, () => _reach, v => _reach = v, v => v.ToString("0.00") + " m"));
        }

        public override void Update()
        {
            GunLib.Update(_fire, 0.35f);
        }

        public override void OnDisable()
        {
            GunLib.Cleanup();
        }

        private void Fire(RaycastHit hit, VRRig rig, NetPlayer player)
        {
            try
            {
                // Buttons are usually triggers the gun beam passes through: look
                // for the closest one around where the shot landed.
                int count = Physics.OverlapSphereNonAlloc(hit.point, _reach, _near, Physics.AllLayers, QueryTriggerInteraction.Collide);
                Collider best = null;
                MonoBehaviour[] bestScripts = null;
                float bestDistance = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    Collider collider = _near[i];
                    if (collider == null) continue;
                    MonoBehaviour[] scripts = collider.GetComponentsInParent<MonoBehaviour>();
                    if (!IsButton(scripts)) continue;
                    float distance = (collider.ClosestPoint(hit.point) - hit.point).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = collider;
                        bestScripts = scripts;
                    }
                }
                if (best == null)
                {
                    ModKit.Notify("Button Clicker", "No button there");
                    return;
                }
                RaycastHit at = hit;
                at.point = best.ClosestPoint(hit.point);
                PressOn(best, at, bestScripts);
                if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(false, 0.3f, 0.05f);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Button Clicker: " + exception.Message);
            }
        }

        private static bool IsButton(MonoBehaviour[] scripts)
        {
            for (int s = 0; s < scripts.Length; s++)
            {
                if (scripts[s] == null) continue;
                string name = scripts[s].GetType().Name;
                if (name.Contains("Button") || name.Contains("Pressable")) return true;
            }
            return false;
        }

        private static void PressOn(Collider collider, RaycastHit hit, MonoBehaviour[] scripts)
        {
            // PCButtonClicker.Press sends the press to hit.collider.
            RaycastHit target = hit;
            if (target.collider != collider)
            {
                // RaycastHit.collider is read-only: aim a tiny ray at the button to get a hit on it.
                Vector3 from = collider.bounds.center + Vector3.up * (collider.bounds.extents.magnitude + 0.2f);
                RaycastHit fresh;
                if (collider.Raycast(new Ray(from, collider.bounds.center - from), out fresh, collider.bounds.extents.magnitude * 2f + 1f)) target = fresh;
                else
                {
                    collider.SendMessageUpwards("OnTriggerEnter", ProbeFor(collider), SendMessageOptions.DontRequireReceiver);
                    return;
                }
            }
            PCButtonClicker.Press(target, scripts);
        }

        private static Collider ProbeFor(Collider button)
        {
            var probe = new GameObject("NonsenseClickProbe");
            probe.transform.position = button.bounds.center;
            var sphere = probe.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            probe.AddComponent<Rigidbody>().isKinematic = true;
            PCButtonClicker.AddHandIndicator(probe);
            UnityEngine.Object.Destroy(probe, 0.1f);
            return sphere;
        }
    }
}
