using System;
using System.Collections.Generic;
using System.Reflection;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using GorillaLocomotion;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NonsenseMenu.Mods.Movement
{
    /// <summary>
    /// Hand Touch: VR-style hands on PC.
    ///
    /// Hold E for your right hand, Q for your left (both at once works too).
    /// While held, the hand reaches out where the mouse points:
    /// - Left mouse = trigger, right mouse = grip,
    ///   middle mouse / side buttons = the face buttons (A/B, X/Y).
    /// - Scroll wheel = reach further or pull the hand back.
    /// - Point at a button, key or screen to press it with your hand.
    ///
    /// When you let go, your arms rest out in front of you (first person, like
    /// a VR player). Works on its own or with Walk Sim.
    ///
    /// Always first person: the hands reach out from your head, even when the
    /// PC screen shows a third-person or spectator camera (the mouse still
    /// aims at what you see; the hand goes there from your head). Before,
    /// the arms were placed from that camera, so they ended up behind you.
    /// Grip keeps holding (on by default): squeeze once to grab an item or
    /// rope and it stays held when you let go of Q / E; squeeze again to drop.
    ///
    /// Xbox controller (Controller Play): hold RB / LB for the right / left
    /// hand; it reaches where the screen centre points. RT = trigger, LT =
    /// grip, Y / X = the face buttons, D-pad up / down = reach further / closer.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Movement")]
    public sealed class HandTouchMod : Mod
    {
        internal static HandTouchMod Instance;

        private float _reach = 1.2f;
        private float _startDistance = 0.55f;
        private bool _armsOut = true;
        private bool _pointPress = true;
        private bool _taps = true;
        private bool _stickyGrip = true;

        private sealed class Hand
        {
            public bool Left;
            public bool Held;
            public float Distance = 0.55f;
            public float Weight;
            public Vector3 Pos;
            public Quaternion Rot = Quaternion.identity;
            public bool Trigger, Grip, Primary, Secondary;
            public bool GripRawPrev, GripLatched;
            public Collider Touching;
            public bool OnSurface;
            public float NextTap;

            // Our own drive (when Walk Sim is not moving the hands).
            public VRMap Map;
            public Transform SavedOverride;
            public Transform Drive;
            public Transform Controller;
            public Vector3 ControllerLocalPos;
            public Quaternion ControllerLocalRot;
        }

        private readonly Hand _left = new Hand { Left = true };
        private readonly Hand _right = new Hand { Left = false };

        internal static bool GripLeft, GripRight, TriggerLeft, TriggerRight;
        internal static bool PrimaryLeft, PrimaryRight, SecondaryLeft, SecondaryRight;

        /// <summary>True while a hand is held (Q / E): the mouse buttons belong to the hands, not to mouse-look.</summary>
        internal static bool MouseBusy
        {
            get { return Instance != null && Instance.IsActive && (Instance._left.Held || Instance._right.Held); }
        }

        public HandTouchMod()
        {
            Name = "Hand Touch";
            isToggle = true;
            Instance = this;
            AddSetting(ModSetting.Info("how", "Controls",
                "Hold E (right hand) or Q (left hand), then use the mouse",
                () => "Hold E / Q + left mouse trigger, right mouse grip, middle/side buttons A/B, wheel reach"));
            AddSetting(ModSetting.Toggle("arms", "Arms out", "When no hand is held, rest both arms out in front of you",
                () => _armsOut, v => _armsOut = v));
            AddSetting(ModSetting.Slider("start", "Start distance", "How far out the hand starts when you press Q / E",
                0.2f, 1.2f, () => _startDistance, v => _startDistance = v, v => v.ToString("0.00") + " m"));
            AddSetting(ModSetting.Slider("reach", "Arm reach", "The furthest the scroll wheel lets the hand go",
                0.6f, 2f, () => _reach, v => _reach = v, v => v.ToString("0.0") + " m"));
            AddSetting(ModSetting.Toggle("point", "Press by pointing",
                "A held hand presses the button, key or screen it touches",
                () => _pointPress, v => _pointPress = v));
            AddSetting(ModSetting.Toggle("sticky", "Grip keeps holding",
                "Squeeze grip once to grab and it stays held (even after you let go of Q / E or the bumper); squeeze again to let go",
                () => _stickyGrip, v => { _stickyGrip = v; if (!v) { _left.GripLatched = _right.GripLatched = false; } }));
            AddSetting(ModSetting.Toggle("taps", "Hand tap sounds", "Tap sounds when a hand touches a surface (only you hear them)",
                () => _taps, v => _taps = v));
        }

        public override void OnDisable()
        {
            for (int side = 0; side < 2; side++)
            {
                Hand hand = side == 0 ? _left : _right;
                SetTouch(hand, null);
                hand.Held = false;
                AimedByPad = false;
                hand.Weight = 0f;
                hand.Trigger = hand.Grip = hand.Primary = hand.Secondary = false;
                hand.GripLatched = hand.GripRawPrev = false;
                ReleaseDrive(hand);
            }
            PublishInput();
        }

        /// <summary>For Walk Sim: this hand's pose and how much it wins over walking (0..1).</summary>
        internal static bool TryPose(bool left, out Vector3 position, out Quaternion rotation, out float weight)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            weight = 0f;
            HandTouchMod mod = Instance;
            if (mod == null || !mod.IsActive) return false;
            Hand hand = left ? mod._left : mod._right;
            position = hand.Pos;
            rotation = hand.Rot;
            weight = hand.Weight;
            return weight > 0.001f;
        }

        // -----------------------------------------------------------------
        // Input + pose
        // -----------------------------------------------------------------
        public override void Update()
        {
            Keyboard keys = ModKit.Keys;
            Mouse mouse = Mouse.current;
            bool menu = NonsenseMenuBehaviour.IsMenuOpen;
            Camera display = NonsenseMenuBehaviour.ResolveViewCamera();
            GTPlayer player = GTPlayer.Instance;
            if (player == null) return;
            // First person: everything is measured from your own head.
            Transform view = player.mainCamera != null ? player.mainCamera.transform
                : (player.headCollider != null ? player.headCollider.transform : (display != null ? display.transform : null));
            if (view == null) return;
            float s = Mathf.Max(0.05f, player.scale);
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.1f);

            bool eHeld = !menu && keys != null && keys.eKey.isPressed;
            bool qHeld = !menu && keys != null && keys.qKey.isPressed;
            float wheel = !menu && mouse != null ? mouse.scroll.ReadValue().y : 0f;
            Ray ray = AimRay(display, view, mouse);

            // Xbox controller: bumpers hold the hands, aimed at the screen centre.
            Gamepad pad = GamepadInput.Pad;
            NonsenseMenuBehaviour behaviour = NonsenseMenuBehaviour.Instance;
            bool padFree = pad != null && !menu && (behaviour == null || !behaviour.AnyMenuOpen);
            bool rbHeld = padFree && pad.rightShoulder.isPressed;
            bool lbHeld = padFree && pad.leftShoulder.isPressed;
            float reachRate = padFree ? (pad.dpad.up.isPressed ? 0.8f : 0f) - (pad.dpad.down.isPressed ? 0.8f : 0f) : 0f;
            Ray padRay = new Ray(view.position, view.forward);

            UpdateHand(_right, eHeld || rbHeld, mouse, wheel, rbHeld && !eHeld ? padRay : ray, view, player, s, dt);
            UpdateHand(_left, qHeld || lbHeld, mouse, wheel, lbHeld && !qHeld ? padRay : ray, view, player, s, dt);
            ApplyPad(_right, rbHeld, pad, reachRate, s, dt);
            ApplyPad(_left, lbHeld, pad, reachRate, s, dt);
            FinishGrip(_right);
            FinishGrip(_left);
            AimedByPad = rbHeld || lbHeld;
            PublishInput();
        }

        private void UpdateHand(Hand hand, bool held, Mouse mouse, float wheel, Ray ray, Transform view, GTPlayer player, float s, float dt)
        {
            if (held && !hand.Held) hand.Distance = _startDistance * s;
            hand.Held = held;

            Vector3 head = player.headCollider != null ? player.headCollider.transform.position : view.position;
            float side = hand.Left ? -1f : 1f;
            Vector3 shoulder = head + view.right * (side * 0.18f * s) - view.up * (0.15f * s);

            if (held)
            {
                // Scroll wheel: reach out / pull back (a notch is about 6 cm).
                if (Mathf.Abs(wheel) > 0.01f) hand.Distance += Mathf.Sign(wheel) * 0.06f * s;
                hand.Distance = Mathf.Clamp(hand.Distance, 0.15f * s, _reach * s);

                Vector3 target = ray.GetPoint(hand.Distance);
                Collider touch = null;
                RaycastHit hit;
                if (Aim(ray, player, hand.Distance + 0.05f * s, out hit))
                {
                    // Something is in the way: the hand stops on it (and touches it).
                    target = hit.point + hit.normal * (0.015f * s);
                    touch = hit.collider;
                }
                // Arms only stretch so far.
                target = shoulder + Vector3.ClampMagnitude(target - shoulder, _reach * s);
                bool landed = touch != null && !hand.OnSurface;
                hand.OnSurface = touch != null;

                float k = 1f - Mathf.Exp(-18f * dt);
                hand.Pos = hand.Weight <= 0.001f ? target : Vector3.Lerp(hand.Pos, target, k);
                hand.Rot = Quaternion.Slerp(hand.Rot, Quaternion.LookRotation(ray.direction, view.up), k);
                hand.Weight = Mathf.MoveTowards(hand.Weight, 1f, dt * 8f);

                hand.Trigger = mouse != null && mouse.leftButton.isPressed;
                hand.Grip = mouse != null && mouse.rightButton.isPressed;
                hand.Primary = mouse != null && (mouse.middleButton.isPressed || mouse.forwardButton.isPressed);
                hand.Secondary = mouse != null && mouse.backButton.isPressed;

                SetTouch(hand, _pointPress && IsTouchable(touch) ? touch : null);
                if (landed && _taps) Tap(hand, touch);
                return;
            }

            hand.Trigger = hand.Grip = hand.Primary = hand.Secondary = false;
            hand.OnSurface = false;
            SetTouch(hand, null);

            if (_armsOut && !WalkSimMod.DrivingHands)
            {
                // Resting: arms out in front, like a VR player in first person.
                Vector3 rest = head + view.forward * (0.38f * s) + view.right * (side * 0.22f * s)
                               - view.up * (0.32f * s);
                Quaternion restRot = Quaternion.LookRotation(view.forward, view.up) *
                                     Quaternion.Euler(20f, side * -10f, 0f);
                float k = 1f - Mathf.Exp(-12f * dt);
                hand.Pos = hand.Weight <= 0.001f ? rest : Vector3.Lerp(hand.Pos, rest, k);
                hand.Rot = Quaternion.Slerp(hand.Rot, restRot, k);
                hand.Weight = Mathf.MoveTowards(hand.Weight, 1f, dt * 6f);
            }
            else
            {
                hand.Weight = Mathf.MoveTowards(hand.Weight, 0f, dt * 6f);
            }
        }

        /// <summary>
        /// Grip keeps holding: a new squeeze while the hand is out grabs (and the
        /// grab stays when the hand goes back); the next squeeze lets go.
        /// </summary>
        private void FinishGrip(Hand hand)
        {
            bool raw = hand.Held && hand.Grip;
            if (_stickyGrip)
            {
                if (raw && !hand.GripRawPrev)
                {
                    hand.GripLatched = !hand.GripLatched;
                    ModKit.Notify("Hand Touch", (hand.Left ? "Left" : "Right") + (hand.GripLatched ? " hand holding: squeeze grip again to let go" : " hand let go"));
                }
                hand.Grip = hand.GripLatched;
            }
            hand.GripRawPrev = raw;
        }

        /// <summary>True while a bumper holds a hand out (the overlay shows a crosshair).</summary>
        internal static bool AimedByPad;

        /// <summary>A pad-held hand: triggers and face buttons, and the D-pad reach.</summary>
        private void ApplyPad(Hand hand, bool held, Gamepad pad, float reachRate, float s, float dt)
        {
            if (!held || pad == null) return;
            if (Mathf.Abs(reachRate) > 0f)
                hand.Distance = Mathf.Clamp(hand.Distance + reachRate * s * dt, 0.15f * s, _reach * s);
            hand.Trigger |= pad.rightTrigger.isPressed;
            hand.Grip |= pad.leftTrigger.isPressed;
            hand.Primary |= pad.buttonNorth.isPressed;
            hand.Secondary |= pad.buttonWest.isPressed;
        }

        private static void PublishInput()
        {
            HandTouchMod mod = Instance;
            bool on = mod != null && mod.IsActive;
            GripLeft = on && mod._left.Grip;
            GripRight = on && mod._right.Grip;
            TriggerLeft = on && mod._left.Trigger;
            TriggerRight = on && mod._right.Trigger;
            PrimaryLeft = on && mod._left.Primary;
            PrimaryRight = on && mod._right.Primary;
            SecondaryLeft = on && mod._left.Secondary;
            SecondaryRight = on && mod._right.Secondary;
        }

        /// <summary>
        /// The ray a hand reaches along, always from your head. With a free
        /// cursor it aims at what the mouse points at on screen, even when the
        /// screen shows a third-person camera.
        /// </summary>
        private static Ray AimRay(Camera display, Transform view, Mouse mouse)
        {
            if (mouse == null || display == null || Cursor.lockState == CursorLockMode.Locked)
                return new Ray(view.position, view.forward);
            Ray screen = display.ScreenPointToRay(mouse.position.ReadValue());
            if ((display.transform.position - view.position).sqrMagnitude < 0.0025f) return screen;
            RaycastHit hit;
            Vector3 point = Physics.Raycast(screen, out hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point : screen.GetPoint(10f);
            Vector3 dir = point - view.position;
            return new Ray(view.position, dir.sqrMagnitude > 0.0001f ? dir.normalized : view.forward);
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[24];

        /// <summary>
        /// The nearest thing under the cursor that a hand can touch: solid
        /// surfaces and hand buttons. Invisible trigger zones (map changes,
        /// room joins, effects) are skipped, so pointing never sets them off.
        /// </summary>
        private static bool Aim(Ray ray, GTPlayer player, float distance, out RaycastHit best)
        {
            best = default(RaycastHit);
            int count = Physics.RaycastNonAlloc(ray, Hits, distance, Physics.AllLayers, QueryTriggerInteraction.Collide);
            float nearest = float.MaxValue;
            bool found = false;
            Transform me = player.transform;
            VRRig rig = VRRig.LocalRig;
            Transform tagger = GorillaTagger.Instance != null ? GorillaTagger.Instance.transform : null;
            for (int i = 0; i < count; i++)
            {
                Collider c = Hits[i].collider;
                if (c == null || Hits[i].distance >= nearest) continue;
                Transform t = c.transform;
                if (t.IsChildOf(me) || (rig != null && t.IsChildOf(rig.transform)) || (tagger != null && t.IsChildOf(tagger))) continue;
                if (c.isTrigger && !IsTouchable(c)) continue;
                nearest = Hits[i].distance;
                best = Hits[i];
                found = true;
            }
            return found;
        }

        // -----------------------------------------------------------------
        // Moving the hands (only when Walk Sim isn't already doing it)
        // -----------------------------------------------------------------
        public override void LateUpdate()
        {
            GTPlayer player = GTPlayer.Instance;
            for (int side = 0; side < 2; side++)
            {
                Hand hand = side == 0 ? _left : _right;
                if (WalkSimMod.DrivingHands || hand.Weight <= 0.001f || player == null)
                {
                    ReleaseDrive(hand);
                    continue;
                }
                VRMap map = MapFor(hand.Left);
                if (map == null) continue;
                if (hand.Map != map)
                {
                    ReleaseDrive(hand);
                    hand.Map = map;
                    hand.SavedOverride = map.overrideTarget;
                    if (hand.Drive == null)
                    {
                        var go = new GameObject("NonsenseHandTouch_" + (hand.Left ? "Left" : "Right"));
                        if (Plugin.Root != null) go.transform.SetParent(Plugin.Root.transform, false);
                        hand.Drive = go.transform;
                    }
                    try { hand.Controller = player.GetControllerTransform(hand.Left); }
                    catch { hand.Controller = null; }
                    if (hand.Controller != null)
                    {
                        hand.ControllerLocalPos = hand.Controller.localPosition;
                        hand.ControllerLocalRot = hand.Controller.localRotation;
                    }
                }

                // Blend from where the hand would be on its own.
                Vector3 natural = hand.Controller != null && hand.Controller.parent != null
                    ? hand.Controller.parent.TransformPoint(hand.ControllerLocalPos) : hand.Pos;
                Quaternion naturalRot = hand.Controller != null && hand.Controller.parent != null
                    ? hand.Controller.parent.rotation * hand.ControllerLocalRot : hand.Rot;
                Vector3 pos = Vector3.Lerp(natural, hand.Pos, hand.Weight);
                Quaternion rot = Quaternion.Slerp(naturalRot, hand.Rot, hand.Weight);

                map.overrideTarget = hand.Drive;
                hand.Drive.SetPositionAndRotation(pos, rot);
                if (hand.Controller != null) hand.Controller.SetPositionAndRotation(pos, rot);
            }
        }

        private static void ReleaseDrive(Hand hand)
        {
            if (hand.Map == null && hand.Controller == null) return;
            if (hand.Map != null && hand.Map.overrideTarget == hand.Drive) hand.Map.overrideTarget = hand.SavedOverride;
            if (hand.Controller != null) hand.Controller.SetLocalPositionAndRotation(hand.ControllerLocalPos, hand.ControllerLocalRot);
            hand.Map = null;
            hand.SavedOverride = null;
            hand.Controller = null;
        }

        private static VRMap MapFor(bool left)
        {
            VRRig rig = VRRig.LocalRig;
            if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
            if (rig == null) return null;
            return left ? rig.leftHand : rig.rightHand;
        }

        // -----------------------------------------------------------------
        // Hand taps
        // -----------------------------------------------------------------
        private static void Tap(Hand hand, Collider surface)
        {
            if (Time.time < hand.NextTap) return;
            hand.NextTap = Time.time + 0.12f;
            PlayTap(hand.Left, surface);
        }

        /// <summary>The game's own local hand-tap sound for a surface (only you hear it). Walk Sim uses it too.</summary>
        internal static void PlayTap(bool left, Collider surface)
        {
            try
            {
                VRRig rig = VRRig.LocalRig;
                if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
                if (rig == null) return;
                int index = 0;
                if (surface != null)
                {
                    GorillaSurfaceOverride over = surface.GetComponent<GorillaSurfaceOverride>();
                    if (over != null) index = over.overrideIndex;
                }
                float volume = GorillaTagger.Instance != null ? GorillaTagger.Instance.DefaultHandTapVolume : 0.1f;
                rig.PlayHandTapLocal(index, left, volume);
            }
            catch { }
        }

        // -----------------------------------------------------------------
        // Touching buttons: run the game's own "a hand touched me" code
        // -----------------------------------------------------------------
        // Only these kinds of things react to a hand (found in the game's
        // code); everything else is never "touched", so trigger zones that
        // change maps or join rooms are never set off.
        private static readonly HashSet<string> TouchableTypes = new HashSet<string>
        {
            "GorillaPressableButton", "GorillaPressableDelayButton", "GorillaPressableReleaseButton", "GorillaPhysicalButton",
            "GorillaKeyButton`1", "GorillaPlayerLineButton", "GorillaPlayerTimerButton", "GorillaHatButton",
            "GamePressableButton", "HeldButton", "SimpleButton", "ConsentHoldButton", "CosmeticButton",
            "CosmeticSwipeReactor", "NonCosmeticItemProvider", "SIScreenRegion", "SITouchscreenButton",
            "CustomMapsScreenTouchPoint", "BuilderSmallHandTrigger"
        };

        private static readonly Dictionary<Type, bool> TouchableCache = new Dictionary<Type, bool>();
        private static readonly Dictionary<Type, MethodInfo> EnterMethods = new Dictionary<Type, MethodInfo>();
        private static readonly Dictionary<Type, MethodInfo> ExitMethods = new Dictionary<Type, MethodInfo>();
        private static readonly Type[] ColliderArg = { typeof(Collider) };
        private static readonly List<MonoBehaviour> Behaviours = new List<MonoBehaviour>();

        private static bool IsTouchableType(Type type)
        {
            bool result;
            if (TouchableCache.TryGetValue(type, out result)) return result;
            result = false;
            for (Type t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                if (TouchableTypes.Contains(t.Name)) { result = true; break; }
            }
            TouchableCache[type] = result;
            return result;
        }

        private static bool IsTouchable(Collider collider)
        {
            if (collider == null) return false;
            if (HasTouchable(collider.gameObject)) return true;
            Rigidbody body = collider.attachedRigidbody;
            return body != null && body.gameObject != collider.gameObject && HasTouchable(body.gameObject);
        }

        private static bool HasTouchable(GameObject go)
        {
            go.GetComponents(Behaviours);
            for (int i = 0; i < Behaviours.Count; i++)
            {
                if (Behaviours[i] != null && IsTouchableType(Behaviours[i].GetType())) return true;
            }
            return false;
        }

        /// <summary>For the PC Button Clicker: can a hand press this?</summary>
        internal static bool CanTouch(Collider collider) { return IsTouchable(collider); }

        /// <summary>For the PC Button Clicker: one touch (enter) or release (exit) with a real hand collider.</summary>
        internal static void TouchOnce(Collider target, bool left, bool enter)
        {
            var temp = new Hand { Left = left };
            Call(temp, target, enter ? EnterMethods : ExitMethods, enter ? "OnTriggerEnter" : "OnTriggerExit");
        }

        private static void SetTouch(Hand hand, Collider target)
        {
            if (hand.Touching == target) return;
            if (hand.Touching != null) Call(hand, hand.Touching, ExitMethods, "OnTriggerExit");
            hand.Touching = target;
            if (target != null) Call(hand, target, EnterMethods, "OnTriggerEnter");
        }

        private static void Call(Hand hand, Collider target, Dictionary<Type, MethodInfo> cache, string name)
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            if (tagger == null || target == null) return;
            GameObject handObject = hand.Left ? tagger.leftHandTriggerCollider : tagger.rightHandTriggerCollider;
            Collider handCollider = handObject != null ? handObject.GetComponent<Collider>() : null;
            if (handCollider == null) return;
            var args = new object[] { handCollider };
            GameObject first = target.gameObject;
            GameObject second = target.attachedRigidbody != null ? target.attachedRigidbody.gameObject : null;
            Send(first, cache, name, args);
            if (second != null && second != first) Send(second, cache, name, args);
        }

        private static void Send(GameObject go, Dictionary<Type, MethodInfo> cache, string name, object[] args)
        {
            var behaviours = go.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour == null || !behaviour.enabled) continue;
                Type type = behaviour.GetType();
                if (!IsTouchableType(type)) continue;
                MethodInfo method;
                if (!cache.TryGetValue(type, out method))
                {
                    method = FindMethod(type, name);
                    cache[type] = method;
                }
                if (method == null) continue;
                try { method.Invoke(behaviour, args); }
                catch (Exception exception)
                {
                    Plugin.Log?.LogWarning("Hand Touch " + type.Name + "." + name + ": " + (exception.InnerException ?? exception).Message);
                }
            }
        }

        /// <summary>Finds a message method quietly (AccessTools logs a warning for every miss).</summary>
        private static MethodInfo FindMethod(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                MethodInfo method = t.GetMethod(name, flags, null, ColliderArg, null);
                if (method != null) return method;
            }
            return null;
        }
    }
}

namespace NonsenseMenu.Patches
{
    using NonsenseMenu.Mods.Movement;

    /// <summary>Hand Touch's buttons: written after the game reads the controllers, before it uses them.</summary>
    [HarmonyPatch(typeof(ControllerInputPoller), "_UpdatePressFlags")]
    internal static class HandTouchPressPatch
    {
        [HarmonyPrefix]
        private static void Prefix(ControllerInputPoller __instance)
        {
            HandTouchInput.Apply(__instance);
        }
    }

    [HarmonyPatch(typeof(ControllerInputPoller), "LateUpdate")]
    internal static class HandTouchPollPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ControllerInputPoller __instance)
        {
            // With a remap on, a second write here would undo its swaps.
            if (VRInputRemapMod.Changing) return;
            HandTouchInput.Apply(__instance);
        }
    }

    internal static class HandTouchInput
    {
        internal static void Apply(ControllerInputPoller poller)
        {
            if (poller == null) return;
            if (HandTouchMod.GripLeft)
            {
                poller.leftControllerGripFloat = 1f;
                poller.leftGrab = true;
                poller.leftGrabRelease = false;
            }
            if (HandTouchMod.GripRight)
            {
                poller.rightControllerGripFloat = 1f;
                poller.rightGrab = true;
                poller.rightGrabRelease = false;
            }
            if (HandTouchMod.TriggerLeft)
            {
                poller.leftControllerIndexFloat = 1f;
                poller.leftControllerTriggerButton = true;
            }
            if (HandTouchMod.TriggerRight)
            {
                poller.rightControllerIndexFloat = 1f;
                poller.rightControllerTriggerButton = true;
            }
            if (HandTouchMod.PrimaryLeft) poller.leftControllerPrimaryButton = true;
            if (HandTouchMod.PrimaryRight) poller.rightControllerPrimaryButton = true;
            if (HandTouchMod.SecondaryLeft) poller.leftControllerSecondaryButton = true;
            if (HandTouchMod.SecondaryRight) poller.rightControllerSecondaryButton = true;
        }
    }
}
