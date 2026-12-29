using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR.Haptics;

namespace AeroSimVR.XR
{
    public enum Hand { Left, Right }
    /// <summary>What a hand is doing: it decides what that controller's buttons mean (<see cref="ContextControls"/>).</summary>
    public enum ControlContext { Free, Stick, Throttle }

    /// <summary>
    /// One tracked controller in the cockpit. Owns at most one CockpitGrabControl at a time (single lease).
    /// Grip uses hysteresis (press above 0.6, release below 0.35). Losing tracking suspends the held control;
    /// it is released if tracking does not return within the grace period.
    /// </summary>
    public sealed class CockpitHand : MonoBehaviour
    {
        public Hand hand = Hand.Right;
        [Tooltip("Tracked pose; defaults to this transform (put the component on the XR controller object).")]
        public Transform pose;
        [Range(0.3f, 0.95f)] public float gripPress = 0.6f;
        [Range(0.05f, 0.6f)] public float gripRelease = 0.35f;
        [Min(0)] public float trackingGraceSeconds = 0.5f;
        [Tooltip("A shorter squeeze of the grip keeps hold of the stick or throttle until the grip is pressed again (s).")] [Range(0.1f, 1f)] public float tapSeconds = 0.3f;

        public CockpitGrabControl Held { get; private set; }
        /// <summary>Taken with a short squeeze: stays held with an open hand until the next press of the grip.</summary>
        public bool Latched { get; private set; }
        public bool Tracked { get; private set; } = true;
        public Transform Pose => pose != null ? pose : transform;

        public CockpitPokeControl Poking { get; private set; }
        /// <summary>Grab control currently in reach of this free hand (highlighted, buzzes once on entry).</summary>
        public CockpitGrabControl HoverTarget { get; private set; }

        /// <summary>Switch the free fingertip would press now; the glove settles on it.</summary>
        public CockpitPokeControl PokeTarget { get; private set; }
        public PilotGlove Glove { get; internal set; }
        public float GripValue { get; private set; }
        public float TriggerValue { get; private set; }

        /// <summary>Where the hand points. The runtime's pointing pose if it has one: the pose of the controller itself follows
        /// the handle, which leans away from the direction of the fingers.</summary>
        public Quaternion Aim
        {
            get
            {
                if (aim == null || aim.activeControl == null) return Pose.rotation;
                var q = aim.ReadValue<Quaternion>();
                if (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w < 0.5f) return Pose.rotation;
                return (Pose.parent != null ? Pose.parent.rotation : Quaternion.identity) * q;
            }
        }

        /// <summary>The point that presses switches: the tip of the glove's index finger.</summary>
        public Vector3 FingerTip => Glove != null ? Pose.position + Aim * PilotGlove.Tip(hand) : Pose.position;
        public Ray AimRay => new(FingerTip, Aim * Vector3.forward);

        InputAction grip, gripButton, tracked, trigger, aim;
        bool gripDown, triggerDown, frozen;
        float gripSince;
        float lostTimer;
        int generation;

        static readonly List<CockpitHand> hands = new();
        public static IReadOnlyList<CockpitHand> All => hands;

        Hand bound;
        /// <summary>The controller this hand listens to ("<XRController>{LeftHand}").</summary>
        public string Controller => "<XRController>" + (bound == Hand.Left ? "{LeftHand}" : "{RightHand}");

        void Awake() => Bind();

        /// <summary>AddComponent runs Awake before the caller can say which hand it is, so a side set afterwards connects again:
        /// otherwise a left hand made at run time listens to the right controller.</summary>
        public void Rebind()
        {
            if (grip == null || bound == hand) return;      // a controller that sleeps has not run Awake yet; it connects when it wakes up
            bool on = grip.enabled;
            if (on) Switch(false);
            Dispose(); Bind();
            if (on) Switch(true);
        }

        void Switch(bool on)
        {
            foreach (var a in new[] { grip, gripButton, tracked, trigger, aim }) if (on) a.Enable(); else a.Disable();
        }

        void Dispose() { grip.Dispose(); gripButton.Dispose(); tracked.Dispose(); trigger.Dispose(); aim.Dispose(); }

        void Bind()
        {
            bound = hand;
            string side = hand == Hand.Left ? "{LeftHand}" : "{RightHand}";
            grip = new InputAction("Grip " + hand, InputActionType.Value, "<XRController>" + side + "/{Grip}", expectedControlType: "Axis");
            grip.AddBinding("<XRController>" + side + "/grip");            // named control (Meta Touch / OpenXR profiles)
            grip.AddBinding("<XRController>" + side + "/gripValue");
            // Fallback: some runtime/profile combinations expose the grip only as a button.
            gripButton = new InputAction("Grip Button " + hand, InputActionType.Button, "<XRController>" + side + "/{GripButton}");
            gripButton.AddBinding("<XRController>" + side + "/gripPressed");
            gripButton.AddBinding("<XRController>" + side + "/gripButton");
            tracked = new InputAction("Tracked " + hand, InputActionType.Button, "<XRController>" + side + "/isTracked");
            trigger = new InputAction("Trigger " + hand, InputActionType.Value, "<XRController>" + side + "/{Trigger}", expectedControlType: "Axis");
            aim = new InputAction("Aim " + hand, InputActionType.Value, "<XRController>" + side + "/pointerRotation", expectedControlType: "Quaternion");
        }

        void OnEnable() { hands.Add(this); Switch(true); }
        void OnDisable()
        {
            hands.Remove(this); ReleaseHeld(); EndPoke(); Switch(false);
            if (HoverTarget != null && !HoverTarget.IsHeld && !AnyOtherHandHovers(HoverTarget)) HoverTarget.SetHovered(false);
            HoverTarget = null; PokeTarget = null;
        }
        void OnDestroy() => Dispose();

        public ControlContext Context => Held is VirtualFlightStick ? ControlContext.Stick : Held is VirtualThrottle ? ControlContext.Throttle : ControlContext.Free;

        public static CockpitHand Get(Hand h) { foreach (var x in hands) if (x.hand == h) return x; return null; }
        public static ControlContext ContextOf(Hand h) { var x = Get(h); return x != null ? x.Context : ControlContext.Free; }
        /// <summary>The hand holding the stick or the throttle; null when nobody does.</summary>
        public static CockpitHand Holding(ControlContext c) { foreach (var x in hands) if (x.Context == c) return x; return null; }

        /// <summary>True when this hand's trigger is being used on a cockpit switch (so it is not a brake input).</summary>
        public static bool IsPoking(Hand h)
        {
            foreach (var x in hands) if (x.hand == h && x.Poking != null) return true;
            return false;
        }

        /// <summary>Presses the nearest switch within reach. Public so tests and desktop tools can drive it.</summary>
        public bool TryPoke()
        {
            if (Poking != null || Held != null || !Tracked) return false;
            var c = CockpitPokeControl.FindNearest(FingerTip, PokeTarget);
            if (c == null) return false;
            Poking = c; c.Press(this);
            return true;
        }

        public void EndPoke()
        {
            if (Poking == null) return;
            var c = Poking; Poking = null; c.Release(this);
        }

        /// <summary>Same hand through the XR InputDevices API: a second source for grip and tracking, because on device
        /// the left hand could not move the stick/throttle while the right could (2026-11-25d). If the Input System's
        /// isTracked never reads pressed for one hand, a grab started but HoldUpdate never ran and the lever was dropped
        /// after the grace period.</summary>
        UnityEngine.XR.InputDevice XrDevice() =>
            UnityEngine.XR.InputDevices.GetDeviceAtXRNode(hand == Hand.Left ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);

        bool XrTracked(out bool known)
        {
            var d = XrDevice();
            known = d.isValid && d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool t);
            return known && d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out t) && t;
        }

        float XrGrip()
        {
            var d = XrDevice();
            if (!d.isValid) return 0f;
            float g = d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float v) ? v : 0f;
            if (d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool b) && b) g = Mathf.Max(g, 1f);
            return g;
        }

        float nextDiag;
        int diagCount;

        void Update()
        {
            Rebind();
            bool hasDevice = tracked.activeControl != null || grip.activeControl != null;
            bool xrTracked = XrTracked(out bool xrKnown);
            UpdateTracking(!(hasDevice || xrKnown) || tracked.IsPressed() || xrTracked, Time.deltaTime);
            float isGrip = Mathf.Max(grip.ReadValue<float>(), gripButton.IsPressed() ? 1f : 0f);
            float xrGrip = XrGrip();
            float g = Mathf.Max(isGrip, xrGrip);
            if (Application.isPlaying && diagCount < 3 && Time.unscaledTime >= nextDiag && Time.unscaledTime > 3f)
            {
                // A few startup lines per hand: which controls resolved, so device logs show why a hand cannot grab.
                nextDiag = Time.unscaledTime + 10f; diagCount++;
                var d = XrDevice();
                Debug.Log($"[AeroSim] Hand {hand} grip={grip.activeControl?.path ?? "none"} gripBtn={gripButton.activeControl?.path ?? "none"} " +
                          $"tracked={tracked.activeControl?.path ?? "none"}:{tracked.IsPressed()} xr={(d.isValid ? d.name : "none")} " +
                          $"xrTracked={xrTracked}({xrKnown}) isGrip={isGrip:0.00} xrGrip={xrGrip:0.00} pose={Pose.position} " +
                          $"aim={(aim.activeControl != null ? "yes" : "no")} lean={Quaternion.Angle(Aim, Pose.rotation):0}");
            }
            Squeeze(g, Time.unscaledTime);
            // While paused the hand points at the board; the control waits and goes on from where it was.
            if (Time.timeScale == 0f) frozen = Held != null;
            else
            {
                if (frozen && Held != null) Held.Rebase(this);
                frozen = false;
                if (Held != null && Tracked) Held.HoldUpdate(this, Time.deltaTime);
            }
            UpdateHover();
            float t = trigger.ReadValue<float>();
            GripValue = g; TriggerValue = t;
            UpdatePokeTarget();
            if (!triggerDown && t >= gripPress) { triggerDown = true; TryPoke(); }
            else if (triggerDown && t <= gripRelease) { triggerDown = false; EndPoke(); }
            if (Poking != null) Poking.HoldUpdate(this, Time.deltaTime);
        }

        /// <summary>
        /// The grip (user, 2026-12-28): squeezed and kept = holds as long as it is squeezed; a tap = holds until the next press.
        /// Public so tests and desktop tools can drive it.
        /// </summary>
        public void Squeeze(float value, float now)
        {
            if (!gripDown && value >= gripPress)
            {
                gripDown = true; gripSince = now;
                if (Latched) { ReleaseHeld(); Pulse(0.25f, 0.03f); return; }       // this press only lets go
                LogGrab(TryGrab());
            }
            else if (gripDown && value <= gripRelease)
            {
                gripDown = false;
                if (Held != null && now - gripSince < tapSeconds) { Latched = true; Pulse(0.6f, 0.06f); }
                else ReleaseHeld();
            }
        }

        /// <summary>Logcat diagnostics for grab attempts (tag Unity, prefix [AeroSim]); cheap, only on grip edges.</summary>
        void LogGrab(bool ok)
        {
            string near = "";
            foreach (var c in CockpitGrabControl.All)
                if (c != null) near += $" {c.GetType().Name}:{Vector3.Distance(Pose.position, c.GrabCentre):0.00}m/r{c.grabRadius:0.00}";
            Debug.Log($"[AeroSim] Grip {hand} {(ok ? "GRABBED " + Held.GetType().Name : "missed")} tracked={Tracked} pose={Pose.name} at {Pose.position}{near}");
        }

        /// <summary>Highlights the grab control a free hand could take now, with a short buzz when it comes into reach.</summary>
        public void UpdateHover()
        {
            var target = Held == null ? CockpitGrabControl.FindBest(Pose.position, this) : null;
            if (target == HoverTarget) return;
            if (HoverTarget != null && !HoverTarget.IsHeld && !AnyOtherHandHovers(HoverTarget)) HoverTarget.SetHovered(false);
            HoverTarget = target;
            if (target != null) { target.SetHovered(true); Pulse(0.15f, 0.02f); }
        }

        /// <summary>Follows the switch under the fingertip, with a tick when the finger settles on another one.</summary>
        public void UpdatePokeTarget()
        {
            var next = Held != null || !Tracked ? null : Poking != null ? Poking : CockpitPokeControl.FindNearest(FingerTip, PokeTarget);
            if (next == PokeTarget) return;
            PokeTarget = next;
            if (next != null && Poking == null) Pulse(0.12f, 0.015f);
        }

        bool AnyOtherHandHovers(CockpitGrabControl c)
        {
            foreach (var h in hands) if (h != this && h.HoverTarget == c) return true;
            return false;
        }

        public void UpdateTracking(bool isTracked, float dt)
        {
            Tracked = isTracked;
            if (isTracked) { if (lostTimer > 0f && Held != null) Held.Rebase(this); lostTimer = 0f; return; }
            lostTimer += dt;
            if (Held != null && lostTimer > trackingGraceSeconds)
            {
                if (Application.isPlaying) Debug.Log($"[AeroSim] Grip {hand} dropped {Held.GetType().Name}: tracking lost {lostTimer:0.0}s");
                ReleaseHeld();
            }
        }

        /// <summary>Grabs the best free control within reach. Public so tests and desktop tools can drive it.</summary>
        public bool TryGrab()
        {
            // Tracking is not required to *start* a grab (2026-11-25b): on some Quest runtime/profile combinations the
            // isTracked control never reads pressed, which silently refused every grab. Lost tracking still releases a
            // held control after the grace period (UpdateTracking).
            if (Held != null) return false;
            var best = CockpitGrabControl.FindBest(Pose.position, this);
            if (best == null || !best.TryAcquire(this, ++generation)) return false;
            Held = best;
            Pulse(0.4f, 0.05f);
            return true;
        }

        public void ReleaseHeld()
        {
            Latched = false;
            if (Held == null) return;
            var c = Held; Held = null;
            c.Release(this, generation);
        }

        public void Pulse(float amplitude, float duration)
        {
            if (amplitude <= 0f) return;
            LastPulse = amplitude;
            var device = HapticDevice;
            if (device != null) { var cmd = SendHapticImpulseCommand.Create(0, Mathf.Clamp01(amplitude), duration); if (device.ExecuteCommand(ref cmd) >= 0) return; }
            var xr = XrDevice(); if (xr.isValid) xr.SendHapticImpulse(0u, Mathf.Clamp01(amplitude), duration);
        }

        /// <summary>Strength of the last pulse asked for (tests and tools).</summary>
        public float LastPulse { get; private set; }

        UnityEngine.InputSystem.InputDevice buzzer;
        /// <summary>The controller that shakes. An action only knows its control while it is used, so a hand that holds without squeezing
        /// (tap to hold) felt nothing at all (2026-12-29): the controllers the actions are connected to count as well.</summary>
        public UnityEngine.InputSystem.InputDevice HapticDevice
        {
            get
            {
                if (grip == null) return null;
                var used = grip.activeControl?.device ?? tracked.activeControl?.device; if (used != null) return buzzer = used;
                if (buzzer != null && buzzer.added) return buzzer;
                buzzer = null;
                foreach (var a in new[] { grip, trigger, tracked }) foreach (var c in a.controls) if (buzzer == null || c.device.lastUpdateTime > buzzer.lastUpdateTime) buzzer = c.device;
                return buzzer;
            }
        }
    }
}
