using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using GorillaNetworking;
using GorillaTag.CosmeticSystem;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace NonsenseMenu.Mods.Fun
{
    [PluginToggleable]
    [ModCategory("Fun")]
    //decteded
    public sealed class ProjectileSpray : Mod
    {
        private const float MinimumInterval = 0.25f;
        private const float SyncDelay = 0.5f;
        private int activeIndex = -1;
        private VRRig activeRig;
        private float nextShotTime;
        private int previousIndex = -1;

        public ProjectileSpray()
        {
            Name = "Projectile Spray";
            isToggle = true;

            AddSetting(ModSetting.Info("banWarning", "Warning",
                "Using Projectile Spray may lead to a ban.",
                () => "Using this feature may lead to a ban."));

            AddSetting(ModSetting.Button("toggleSpray", "Toggle spray",
                "Turn Projectile Spray on or off",
                "Toggle",
                () => ModRegistry.SetEffect(this, !(Enabled && IsActive))));

            AddSetting(ModSetting.Button("previousProjectile", "Previous projectile",
                "Select the previous projectile used by Projectile Spray",
                "Previous projectile",
                () => ChangeProjectileType.Instance?.SelectPrevious()));

            AddSetting(ModSetting.Button("nextProjectile", "Next projectile",
                "Select the next projectile used by Projectile Spray",
                "Next projectile",
                () => ChangeProjectileType.Instance?.SelectNext()));
        }

        public override void LateUpdate()
        {
            NetworkSystem network = NetworkSystem.Instance;

            if (network == null || !network.InRoom || !VrInput.Held(VrButton.RightTrigger))
            {
                RestoreThrowable();
                return;
            }

            VRRig rig = GorillaTagger.Instance.offlineVRRig;
            SnowballThrowable throwable = ChangeProjectileType.Instance?.SelectedProjectile;

            if (!rig || !throwable)
            {
                RestoreThrowable();
                return;
            }

            int projectileIndex = throwable.throwableMakerIndex;

            if (activeRig != rig || activeIndex != projectileIndex)
            {
                RestoreThrowable();
                activeRig = rig;
                previousIndex = rig.RightThrowableProjectileIndex;
                activeIndex = projectileIndex;
                rig.RightThrowableProjectileIndex = projectileIndex;
                nextShotTime = Time.time + SyncDelay;
                return;
            }

            if (Time.time < nextShotTime)
                return;

            nextShotTime = Time.time + GetFireInterval(rig);
            LaunchProjectile(rig, throwable);
        }

        private static void LaunchProjectile(VRRig rig, SnowballThrowable throwable)
        {
            // This is a NonsenseMenu-native utility.
            GorillaTagger tagger = GorillaTagger.Instance;
            Transform hand = tagger != null ? tagger.rightHandTransform : null;
            if (hand == null) return;

            Vector3 position = hand.position + hand.forward * 0.1f;
            Vector3 velocity = hand.forward * throwable.maxLinSpeed;
            float scale = rig.scaleFactor;
            Color32 color = rig.RightThrowableProjectileColor;

            GameObject projectileObject = ObjectPools.instance.Instantiate(throwable.projectilePrefab);
            if (!projectileObject) return;

            SlingshotProjectile projectile = projectileObject.GetComponent<SlingshotProjectile>();
            if (!projectile)
            {
                ObjectPools.instance.Destroy(projectileObject);
                return;
            }

            Type trackerType = typeof(SlingshotProjectile).Assembly.GetType("ProjectileTracker");
            MethodInfo addProjectile = trackerType?.GetMethod("AddAndIncrementLocalProjectile",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (addProjectile == null)
            {
                ObjectPools.instance.Destroy(projectileObject);
                return;
            }

            int projectileCount = (int)addProjectile.Invoke(null, new object[] { projectile, velocity, position, scale });

            projectile.Launch(position, velocity, NetworkSystem.Instance.LocalPlayer, false, false,
                projectileCount, scale, throwable.randomizeColor, color);

            Type roomSystemType = typeof(SlingshotProjectile).Assembly.GetType("RoomSystem");
            MethodInfo sendLaunch = roomSystemType?.GetMethod("SendLaunchProjectile",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (sendLaunch != null)
            {
                ParameterInfo[] parameters = sendLaunch.GetParameters();
                object source = Enum.Parse(parameters[2].ParameterType, "RightHand");
                sendLaunch.Invoke(null, new object[] { position, velocity, source, projectileCount,
                    throwable.randomizeColor, color.r, color.g, color.b, color.a });
            }
        }

        private static float GetFireInterval(VRRig rig)
        {
            FXSystemSettings settings = rig.fxSettings;
            if (!settings || settings.callSettings == null) return MinimumInterval;

            CallLimiter limiter = settings.callSettings[(int)FXType.Projectile]?.CallLimitSettings;
            if (limiter == null) return MinimumInterval;

            Type type = limiter.GetType();
            int historyLength = (int)type.GetField("callHistoryLength", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(limiter);
            float cooldown = (float)type.GetField("timeCooldown", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(limiter);
            if (historyLength <= 0) return MinimumInterval;

            float interval = cooldown / historyLength;
            return Mathf.Max(MinimumInterval, interval * 1.2f);
        }

        private void RestoreThrowable()
        {
            if (activeRig && activeRig.RightThrowableProjectileIndex == activeIndex)
                activeRig.RightThrowableProjectileIndex = previousIndex;

            activeRig = null;
            activeIndex = -1;
            previousIndex = -1;
        }

        public override void OnDisable() => RestoreThrowable();
    }

    [PluginToggleable]
    [ModCategory("Fun")]
    public class ChangeProjectileType : Mod
    {
        private readonly List<(int Index, string Name, string Id)> projectiles = new();
        private bool catalogueLoaded;
        private int selectedIndex;
        private int requestedIndex = -1;
        private VRRig requestedRig;
        private float nextRequestTime;

        public static ChangeProjectileType Instance { get; private set; }

        public ChangeProjectileType()
        {
            Name = "Change Projectile Type";
            Instance = this;
        }

        public SnowballThrowable SelectedProjectile
        {
            get
            {
                RefreshProjectiles();
                if (projectiles.Count == 0) return null;

                VRRig rig = VRRig.LocalRig;
                if (!rig || rig.cosmeticsObjectRegistry == null) return null;

                var entry = projectiles[Mathf.Clamp(selectedIndex, 0, projectiles.Count - 1)];
                RequestProjectile(entry, rig);

                SnowballMaker maker = SnowballMaker.rightHandInstance;
                if (!maker) return null;

                foreach (SnowballThrowable throwable in maker.snowballs)
                {
                    if (!throwable || throwable.throwableMakerIndex != entry.Index) continue;
                    return throwable;
                }

                return null;
            }
        }

        public override void Execute() => SelectNext();

        public void SelectNext() => SelectByOffset(1);

        public void SelectPrevious() => SelectByOffset(-1);

        private void SelectByOffset(int offset)
        {
            RefreshProjectiles();
            if (projectiles.Count == 0) return;

            selectedIndex = (selectedIndex + offset + projectiles.Count) % projectiles.Count;
            requestedIndex = -1;
            requestedRig = null;
            nextRequestTime = 0f;
            Name = "Projectile: " + projectiles[selectedIndex].Name;

            VRRig rig = VRRig.LocalRig;
            if (rig && rig.cosmeticsObjectRegistry != null)
                RequestProjectile(projectiles[selectedIndex], rig);
        }

        private void RequestProjectile((int Index, string Name, string Id) entry, VRRig rig)
        {
            if (requestedIndex != entry.Index || requestedRig != rig)
            {
                requestedIndex = entry.Index;
                requestedRig = rig;
                nextRequestTime = 0f;
            }

            if (Time.unscaledTime < nextRequestTime) return;

            rig.cosmeticsObjectRegistry.Cosmetic(entry.Id);
            nextRequestTime = Time.unscaledTime + 1f;
        }

        private void RefreshProjectiles()
        {
            if (catalogueLoaded || !CosmeticsV2Spawner_Dirty.isPrepared || !CosmeticsController.hasInstance) return;

            CosmeticInfoV2[] catalogue = CosmeticsController.instance.v2_allCosmetics;
            if (catalogue == null || catalogue.Length == 0) return;

            HashSet<int> registeredIndices = new();
            projectiles.Clear();

            foreach (CosmeticInfoV2 info in catalogue)
            {
                if (!info.isThrowable) continue;
                if (!CosmeticsV2Spawner_Dirty.GetPlayfabIdFromThrowableIndex(false, info.throwableIndex, out string cosmeticId)) continue;
                if (!registeredIndices.Add(info.throwableIndex)) continue;

                string name = info.displayName
                                  .Replace("Throwable", "", StringComparison.OrdinalIgnoreCase)
                                  .Replace("Right Hand", "", StringComparison.OrdinalIgnoreCase)
                                  .Replace("Left Hand", "", StringComparison.OrdinalIgnoreCase)
                                  .Replace("RIGHT", "", StringComparison.OrdinalIgnoreCase)
                                  .Replace("LEFT", "", StringComparison.OrdinalIgnoreCase)
                                  .Trim()
                                  .TrimEnd('.');

                projectiles.Add((info.throwableIndex, name, cosmeticId));
            }

            projectiles.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            catalogueLoaded = projectiles.Count > 0;
        }
    }
}
