using System;
using System.Collections.Generic;
using FlightSim.Core;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace FlightSim.Walkthrough
{
    /// <summary>Adds steps to the guide (e.g. the cockpit part). Put it on the same object as the guide.</summary>
    public interface IWalkthroughSteps { void AddTo(WalkthroughGuide guide); }

    /// <summary>
    /// Guided walkthrough as a rule-based state machine: one step at a time, each step finishes when the real action
    /// has happened (the player stands on a pad, is seated, a switch is on...), never on a button press alone.
    /// Steps are data (title, instruction, hint, target, completion rule), so adding the cockpit steps later only
    /// adds entries to the list.
    /// </summary>
    public sealed class WalkthroughGuide : MonoBehaviour
    {
        public sealed class Step
        {
            public string title, body, hint;
            public Func<Transform> target;             // what the beacon points at (null = nothing)
            public float beaconHeight = 1.6f, beaconSize = 1.4f;
            public Func<bool> isDone;                  // completion rule
            public float dwellSeconds;                 // must stay done this long (time to look around)
            public Func<string> liveHint;              // optional status line (e.g. "APU 64%"); null result = normal hint
            public Action onDone;
        }

        [Tooltip("Start automatically when the scene loads.")]
        public bool startOnLoad = true;
        public Material beaconMaterial;
        [Tooltip("Distance (m) from a pad's centre that counts as standing on it.")]
        public float padRadius = 0.8f;

        [Header("Feedback")]
        [Tooltip("Short chime when a step is done.")]
        public AudioClip stepChime;
        [Range(0, 1)] public float chimeVolume = 0.6f;
        [Tooltip("Controller vibration when a step is done (0 = off).")]
        [Range(0, 1)] public float hapticAmplitude = 0.35f;
        public float hapticSeconds = 0.08f;

        [Header("Skip")]
        [Tooltip("Hold the RIGHT thumbstick click this long to skip the walkthrough (a hold avoids accidental skips).")]
        public float skipHoldSeconds = 2f;

        public static WalkthroughGuide Instance { get; private set; }
        public int CurrentIndex { get; private set; } = -1;
        public int StepCount => steps.Count;
        public bool Running => CurrentIndex >= 0 && CurrentIndex < steps.Count;
        public event Action<int> StepChanged;   // index of the new step (StepCount when finished)
        public event Action Finished;

        readonly List<Step> steps = new List<Step>();
        WalkthroughPanel panel;
        WalkthroughBeacon beacon;
        XROrigin origin;
        Vector3 startPosition, lastPlacedFrom;
        float dwell, nextHint, skipHeld;
        AudioSource chime;

        void Awake()
        {
            Instance = this;
            panel = WalkthroughPanel.Create(transform);
            panel.Hide();
            beacon = WalkthroughBeacon.Create(transform, beaconMaterial);
            chime = panel.gameObject.AddComponent<AudioSource>();   // comes from the panel, where the user is looking
            chime.playOnAwake = false; chime.spatialBlend = 0.6f; chime.minDistance = 1f; chime.dopplerLevel = 0f;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (panel != null) Destroy(panel.gameObject);   // it may have been re-parented to the jet
            if (beacon != null) Destroy(beacon.gameObject);
        }

        void Start()
        {
            BuildAirportSteps();
            foreach (var provider in GetComponents<IWalkthroughSteps>()) provider.AddTo(this);
            // Free flight (chosen in the Selection Menu) skips the guide; anything else, including old saves, is guided.
            var session = SessionState.Instance;
            bool freeFlight = session != null && session.Data.scenarioId == "free";
            if (startOnLoad && !freeFlight) Begin();
        }

        // ---------------- Steps ----------------

        Transform Find(string name) { var t = transform.parent != null ? transform.parent.Find(name) : null; return t; }

        bool OnPad(string name)
        {
            var pad = Find(name);
            if (pad == null || Head == null) return false;
            Vector3 a = OriginPosition, b = pad.position; a.y = b.y = 0f;
            return Vector3.Distance(a, b) <= padRadius;
        }

        void SetView(ViewPoint v) { var s = SessionState.Instance; if (s != null) s.Data.view = v; }

        void BuildAirportSteps()
        {
            const string moveHint = "Move: push the RIGHT stick forward, aim at a pad, let go.";
            steps.Add(new Step
            {
                title = "Welcome, pilot",
                body = "Before every flight, pilots walk around the jet to check it is safe. You will do the same in a few short steps.",
                hint = moveHint + " Try any green pad.",
                target = () => Find("View_Front"),
                isDone = () => origin != null && Flat(OriginPosition - startPosition) > 1f,
            });
            steps.Add(new Step
            {
                title = "Check the nose",
                body = "Go to the green pad in FRONT of the jet. Look at the pointed nose, the small tube sticking out of it (it measures airspeed) and the nose wheel.",
                hint = "Stay on the pad for a few seconds to look around.",
                target = () => Find("View_Front"),
                isDone = () => OnPad("View_Front"), dwellSeconds = 3f,
                onDone = () => SetView(ViewPoint.AirportFront),
            });
            steps.Add(new Step
            {
                title = "Check the left wing",
                body = "Go to the green pad on the LEFT. Look at the left wing, the long flaps along its back edge, and the left landing gear.",
                hint = moveHint,
                target = () => Find("View_Left"),
                isDone = () => OnPad("View_Left"), dwellSeconds = 3f,
                onDone = () => SetView(ViewPoint.AirportLeft),
            });
            steps.Add(new Step
            {
                title = "Check the engines",
                body = "Go to the green pad BEHIND the jet. Look at the two round engine exhausts. Never stand here when the engines are running.",
                hint = moveHint,
                target = () => Find("View_Rear"),
                isDone = () => OnPad("View_Rear"), dwellSeconds = 3f,
                onDone = () => SetView(ViewPoint.AirportRear),
            });
            steps.Add(new Step
            {
                title = "Check the right wing",
                body = "Go to the green pad on the RIGHT. Look at the right wing and the two tall tail fins.",
                hint = moveHint,
                target = () => Find("View_Right"),
                isDone = () => OnPad("View_Right"), dwellSeconds = 3f,
                onDone = () => SetView(ViewPoint.AirportRight),
            });
            boardStep = steps.Count;
            steps.Add(new Step
            {
                title = "Board the jet",
                body = "The walk-around is done. Go to the AMBER pad at the foot of the ladder to climb into the cockpit.",
                hint = "The screen will fade for a moment while you take your seat.",
                target = () => Find("Board_Stand"),
                beaconHeight = 3.5f, // above the jet's spine, so it is visible from the far side too
                isDone = () => BoardingPad.IsSeated,
            });
        }

        /// <summary>Adds steps after the existing ones (used for the cockpit part).</summary>
        public void AddSteps(IEnumerable<Step> more) => steps.AddRange(more);

        // ---------------- State machine ----------------

        public void Begin()
        {
            origin = FindFirstObjectByType<XROrigin>();
            startPosition = OriginPosition;
            Go(0);
        }

        int boardStep = -1, resumeStep;

        /// <summary>The pilot climbed out again: asks to board, and goes on afterwards where the cockpit part stopped.</summary>
        public void BackToBoarding()
        {
            if (!Running || boardStep < 0 || CurrentIndex <= boardStep) return;
            resumeStep = CurrentIndex;
            panel.transform.SetParent(transform, true);
            Go(boardStep);
        }

        /// <summary>Ends the walkthrough now (Skip).</summary>
        public void Stop()
        {
            CurrentIndex = steps.Count;
            panel.Hide(); beacon.Hide();
            StepChanged?.Invoke(CurrentIndex);
            Finished?.Invoke();
        }

        void Go(int index)
        {
            CurrentIndex = index;
            dwell = 0f;
            if (index >= steps.Count) { Stop(); return; }
            var s = steps[index];
            panel.Show("STEP " + (index + 1) + " OF " + steps.Count, s.title, s.body, s.hint);
            PlacePanel();
            var t = s.target != null ? s.target() : null;
            if (t != null) beacon.Show(t, s.beaconHeight, s.beaconSize); else beacon.Hide();
            StepChanged?.Invoke(index);
        }

        void Update()
        {
            if (!Running) return;
            if (origin == null) origin = FindFirstObjectByType<XROrigin>();
            if (SkipHeld()) { Stop(); return; }

            // Re-place the panel after a teleport (big jump), never while the head merely moves.
            if (Flat(OriginPosition - lastPlacedFrom) > 0.5f && !BoardingPad.IsSeated) PlacePanel();

            var s = steps[CurrentIndex];
            if (s.liveHint != null && Time.time >= nextHint)
            {
                nextHint = Time.time + 0.25f;
                panel.SetHint(s.liveHint() ?? s.hint);
                var t = s.target != null ? s.target() : null;   // target can change within a step (cover, then switch)
                if (t != null) beacon.Show(t, s.beaconHeight, s.beaconSize); else beacon.Hide();
            }
            if (s.isDone != null && s.isDone())
            {
                dwell += Time.deltaTime;
                if (dwell >= s.dwellSeconds) { s.onDone?.Invoke(); Celebrate(CurrentIndex + 1 >= steps.Count); Go(Mathf.Max(CurrentIndex + 1, CurrentIndex == boardStep ? resumeStep : 0)); }
            }
            else dwell = 0f;
        }

        // ---------------- Feedback and Skip ----------------

        /// <summary>Success feedback: chime + short vibration on both controllers (stronger at the very end).</summary>
        void Celebrate(bool last)
        {
            if (stepChime != null && chime != null) { chime.pitch = last ? 1.25f : 1f; chime.PlayOneShot(stepChime, chimeVolume); }
            if (hapticAmplitude <= 0f) return;
            var devices = new List<UnityEngine.XR.InputDevice>();
            UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(UnityEngine.XR.InputDeviceCharacteristics.Controller, devices);
            foreach (var d in devices) d.SendHapticImpulse(0u, last ? Mathf.Min(1f, hapticAmplitude * 2f) : hapticAmplitude, last ? hapticSeconds * 3f : hapticSeconds);
        }

        bool SkipHeld()
        {
            var d = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
            bool down = d.isValid && d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out bool pressed) && pressed;
            skipHeld = down ? skipHeld + Time.unscaledDeltaTime : 0f;
            return skipHeld >= skipHoldSeconds;
        }

        public Func<Transform, bool> CustomPlacement;   // lets the cockpit part place the panel itself

        void PlacePanel()
        {
            lastPlacedFrom = OriginPosition;
            if (CustomPlacement != null && CustomPlacement(panel.transform)) return;
            panel.PlaceInFrontOf(Head, 1.6f, 0.3f, -0.6f); // left of and below the line of sight, so the target stays visible
        }

        Transform Head => origin != null && origin.Camera != null ? origin.Camera.transform : (Camera.main != null ? Camera.main.transform : null);
        Vector3 OriginPosition => origin != null ? origin.transform.position : Vector3.zero;
        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        public WalkthroughPanel Panel => panel;
        public WalkthroughBeacon Beacon => beacon;
    }
}
