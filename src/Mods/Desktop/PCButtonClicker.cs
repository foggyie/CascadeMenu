using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Movement;

namespace NonsenseMenu.Mods.Desktop
{
    /// <summary>
    /// PC button clicker: left-click an in-game button (on the screen you see,
    /// first or third person) to press it, as if your hand touched it.
    ///
    /// Fixed:
    /// - One click is one press. Before, each click fired the button two or
    ///   three times (a message, a direct call, and the physics of a test
    ///   collider), so toggle buttons flipped and flipped back.
    /// - It presses with your real hand collider, the way the game expects.
    /// - Clicks only count while the game window is focused (it used to read
    ///   clicks anywhere on the desktop), never while a Nonsense menu is open,
    ///   and never through a wall.
    /// </summary>
    [ModCategory("Desktop")]
    public class PCButtonClicker : Mod
    {
        private CursorLockMode _savedLock;
        private bool _cursorWasVisible;

        public PCButtonClicker()
        {
            Name = "PC Button Clicker";
            isToggle = true;
            AddSetting(ModSetting.Info("how", "How",
                "Point the mouse at a button in the game and left-click it",
                () => "Left-click a button you can see to press it"));
        }

        public override void OnEnable()
        {
            _savedLock = Cursor.lockState;
            _cursorWasVisible = Cursor.visible;
            if (!DesktopControls.FreeLook)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public override void OnDisable()
        {
            Cursor.lockState = _savedLock;
            Cursor.visible = _cursorWasVisible;
        }

        public override void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || !Application.isFocused) return;
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            if (menu != null && menu.AnyMenuOpen) return;
            if (DesktopControls.InputBlocked) return;
            // A hand held out by Hand Touch / VR Simulation: left mouse is its trigger.
            if (HandTouchMod.MouseBusy || VRSimMod.MouseBusy || NonsenseMenu.Mods.Overlays.HudEditorMod.Editing) return;
            if (!mouse.leftButton.wasPressedThisFrame) return;

            try
            {
                Camera cam = NonsenseMenuBehaviour.ResolveViewCamera();
                if (cam == null) cam = Camera.main;
                if (cam == null) return;
                Ray ray = Cursor.lockState == CursorLockMode.Locked
                    ? new Ray(cam.transform.position, cam.transform.forward)
                    : cam.ScreenPointToRay(mouse.position.ReadValue());
                Collider target = FindButton(ray, 60f);
                if (target != null) ButtonPress.PressOnce(target);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense PC Button Clicker: " + exception.Message);
            }
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>The nearest pressable thing along the ray, stopping at the first wall.</summary>
        private static Collider FindButton(Ray ray, float distance)
        {
            int count = Physics.RaycastNonAlloc(ray, Hits, distance, Physics.AllLayers, QueryTriggerInteraction.Collide);
            Array.Sort(Hits, 0, count, HitComparer.Instance);
            VRRig rig = VRRig.LocalRig;
            Transform tagger = GorillaTagger.Instance != null ? GorillaTagger.Instance.transform : null;
            GorillaLocomotion.GTPlayer player = GorillaLocomotion.GTPlayer.Instance;
            for (int i = 0; i < count; i++)
            {
                Collider c = Hits[i].collider;
                if (c == null) continue;
                Transform t = c.transform;
                if ((rig != null && t.IsChildOf(rig.transform)) || (tagger != null && t.IsChildOf(tagger)) ||
                    (player != null && t.IsChildOf(player.transform))) continue;
                if (HandTouchMod.CanTouch(c) || ButtonPress.LooksLikeButton(c)) return c;
                // A solid wall stops the click; invisible trigger zones don't.
                if (!c.isTrigger) return null;
            }
            return null;
        }

        private sealed class HitComparer : IComparer<RaycastHit>
        {
            internal static readonly HitComparer Instance = new HitComparer();
            public int Compare(RaycastHit a, RaycastHit b) { return a.distance.CompareTo(b.distance); }
        }

        /// <summary>Kept for the Button Clicker Gun: presses the hit collider once.</summary>
        internal static void Press(RaycastHit hit, MonoBehaviour[] scripts)
        {
            if (hit.collider != null) ButtonPress.PressOnce(hit.collider);
        }

        /// <summary>Kept for the Button Clicker Gun's fallback probe.</summary>
        internal static void AddHandIndicator(GameObject probe)
        {
            try
            {
                Type type = AccessToolsType("GorillaTriggerColliderHandIndicator");
                if (type != null && typeof(Component).IsAssignableFrom(type) && probe.GetComponent(type) == null)
                    probe.AddComponent(type);
            }
            catch (Exception exception)
            {
                Plugin.Log?.LogWarning("Nonsense PC Button Clicker hand indicator failed: " + exception.Message);
            }
        }

        private static Type AccessToolsType(string name)
        {
            return HarmonyLib.AccessTools.TypeByName(name);
        }
    }

    /// <summary>
    /// One clean press of an in-game button: the right hand's real trigger
    /// collider "touches" it once and lets go a moment later.
    /// </summary>
    internal static class ButtonPress
    {
        private const float HoldSeconds = 0.15f;
        private static Runner _runner;
        private static readonly Dictionary<Type, MethodInfo[]> Methods = new Dictionary<Type, MethodInfo[]>();
        private static readonly Type[] ColliderArg = { typeof(Collider) };

        /// <summary>Has a component whose name says button / pressable (for buttons the hand list doesn't know).</summary>
        internal static bool LooksLikeButton(Collider c)
        {
            foreach (MonoBehaviour b in c.GetComponents<MonoBehaviour>())
            {
                if (b == null) continue;
                string n = b.GetType().Name;
                if (n.Contains("Button") || n.Contains("Pressable")) return true;
            }
            return false;
        }

        internal static void PressOnce(Collider target)
        {
            if (target == null) return;
            EnsureRunner();
            _runner.ReleaseNow();
            if (HandTouchMod.CanTouch(target))
            {
                HandTouchMod.TouchOnce(target, false, true);
                _runner.Schedule(target, true);
                return;
            }
            // Buttons the hand list doesn't know: call their trigger method once.
            if (Call(target, "OnTriggerEnter")) _runner.Schedule(target, false);
        }

        private static bool Call(Collider target, string name)
        {
            Collider hand = HandCollider();
            if (hand == null) return false;
            bool any = false;
            var args = new object[] { hand };
            foreach (MonoBehaviour b in target.GetComponents<MonoBehaviour>())
            {
                if (b == null || !b.enabled) continue;
                Type type = b.GetType();
                if (!type.Name.Contains("Button") && !type.Name.Contains("Pressable")) continue;
                MethodInfo method = Find(type, name);
                if (method == null) continue;
                try { method.Invoke(b, args); any = true; }
                catch (Exception e) { Plugin.Log?.LogWarning("Button press " + type.Name + ": " + (e.InnerException ?? e).Message); }
            }
            return any;
        }

        private static MethodInfo Find(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                MethodInfo m = t.GetMethod(name, flags, null, ColliderArg, null);
                if (m != null) return m;
            }
            return null;
        }

        private static Collider HandCollider()
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            GameObject go = tagger != null ? tagger.rightHandTriggerCollider : null;
            return go != null ? go.GetComponent<Collider>() : null;
        }

        private static void EnsureRunner()
        {
            if (_runner != null) return;
            var go = new GameObject("NonsenseButtonPress");
            if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
            _runner = go.AddComponent<Runner>();
        }

        /// <summary>Lets go of the pressed button after a short hold.</summary>
        private sealed class Runner : MonoBehaviour
        {
            private Collider _target;
            private bool _viaHand;
            private float _at;

            internal void Schedule(Collider target, bool viaHand)
            {
                _target = target;
                _viaHand = viaHand;
                _at = Time.unscaledTime + HoldSeconds;
            }

            internal void ReleaseNow()
            {
                if (_target == null) return;
                Collider t = _target;
                _target = null;
                try
                {
                    if (_viaHand) HandTouchMod.TouchOnce(t, false, false);
                    else Call(t, "OnTriggerExit");
                }
                catch { }
            }

            private void Update()
            {
                if (_target != null && Time.unscaledTime >= _at) ReleaseNow();
            }
        }
    }
}
