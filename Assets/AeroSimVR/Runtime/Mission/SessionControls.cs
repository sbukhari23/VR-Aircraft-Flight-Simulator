using System;
using AeroSimVR.Avionics;
using AeroSimVR.Flight;
using AeroSimVR.Combat;
using AeroSimVR.XR;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AeroSimVR.Mission
{
    /// <summary>
    /// Pause and outside camera for the jet the pilot sits in (2026-12-25). Works from the two buttons behind the seat switches;
    /// a short press on the left menu button also pauses. (Holding it for a second still goes back to the briefing.)
    /// While paused time and sound stop, the head and hands do not, and a board in front of the pilot has the choices.
    /// </summary>
    [DefaultExecutionOrder(210)]       // after the outside camera has moved
    public sealed class SessionControls : MonoBehaviour
    {
        const string VolumeKey = "AeroSim.Volume";
        public static bool Paused { get; private set; }
        /// <summary>Goes back to the briefing. Set by the scene that started the flight; without it the board has no such button.</summary>
        public static Action Exit;
        /// <summary>Lets the pilot climb out of the parked jet. Set by whoever seated the pilot; without it the board has no such button.</summary>
        public static Action ClimbOut;
        public static float Volume { get => PlayerPrefs.GetFloat(VolumeKey, 0.7f); set { PlayerPrefs.SetFloat(VolumeKey, value); AudioListener.volume = value; } }

        public Material boardMaterial, textMaterial;
        public AudioClip click;

        public OutsideView View { get; private set; }
        public PauseBoard Board { get; private set; }
        InputAction menu; float held; CockpitSessionButton[] buttons; SeatAdjuster seat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Paused = false; Exit = null; ClimbOut = null; }

        void Awake()
        {
            menu = new InputAction("Pause", InputActionType.Button, "<XRController>{LeftHand}/menuButton"); menu.AddBinding("<XRController>{LeftHand}/{Menu}"); menu.AddBinding("<Keyboard>/f10");
            View = GetComponent<OutsideView>(); seat = GetComponent<SeatAdjuster>();
            buttons = GetComponentsInChildren<CockpitSessionButton>(true);
        }

        void OnEnable() { menu.Enable(); foreach (var b in buttons) b.Pressed += OnButton; AudioListener.volume = Volume; }
        void OnDisable() { menu.Disable(); foreach (var b in buttons) if (b != null) b.Pressed -= OnButton; Resume(); }
        void OnDestroy() { menu.Dispose(); if (Board != null) Destroy(Board.gameObject); }

        void OnButton(CockpitSessionButton.Action a) { if (a == CockpitSessionButton.Action.Pause) Toggle(); else if (View != null) View.Next(); }

        void Update()
        {
            if (OnFoot) { onFoot = Time.unscaledTime; used = false; }
            else if (!used && TryGetComponent(out AircraftSystems engines)) used = Turning(engines, 0) || Turning(engines, 1);
            if (menu.IsPressed()) held += Time.unscaledDeltaTime;
            else { if (held > 0f && held < 0.6f) Toggle(); held = 0f; }
#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame && View != null) View.Next();
#endif
        }

        void LateUpdate() { if (Paused && Board != null && !OnFoot) Place(); }

        /// <summary>Nobody in the seat: the pilot walks around the jet.</summary>
        public bool OnFoot => TryGetComponent(out CockpitPilotRig rig) && rig.SeatedOrigin == null && (seat == null || seat.origin == null);

        /// <summary>Standing still on the ground, so the pilot can climb out.</summary>
        public bool Parked => TryGetComponent(out FlightModel f) && f.State.onGround && f.State.groundSpeed < 1f && !(TryGetComponent(out AircraftDamage d) && d.Crashed);

        float onFoot; bool used;
        /// <summary>Parked with both engines off and the canopy open: holding A or X with an empty hand climbs out.</summary>
        public bool CanClimbOut => ClimbOut != null && !Paused && !OutsideView.Active && !OnFoot && Time.unscaledTime - onFoot > 1.5f && Parked && ShutDown;
        /// <summary>The same after the engines have run: then the pilot is told so (not in a jet that is only being started).</summary>
        public bool OfferClimbOut => used && CanClimbOut;
        bool ShutDown => TryGetComponent(out AircraftSystems s) && s.CabinOpen && !Turning(s, 0) && !Turning(s, 1);
        static bool Turning(AircraftSystems s, int i) => s.EngineStateOf(i) is EngineState.Running or EngineState.Starting;
        public void Leave() => ClimbOut?.Invoke();

        public void Toggle() { if (Paused) Resume(); else Pause(); }

        public void Pause()
        {
            if (Paused || Time.timeScale == 0f) return;             // time already stands still while a scene loads
            Paused = true; Time.timeScale = 0f; AudioListener.pause = true;
            if (TryGetComponent(out WeaponSystem w)) w.Trigger(false);
            if (Board != null) Destroy(Board.gameObject);         // its choices depend on where the pilot is
            Board = null; Build();
            if (Board != null) Place();
        }

        public void Resume()
        {
            if (!Paused) return;
            Paused = false; Time.timeScale = 1f; AudioListener.pause = false;
            if (Board != null) Board.gameObject.SetActive(false);
        }

        void Build()
        {
            if (boardMaterial == null) return;
            var g = new GameObject("Pause Board"); g.SetActive(false);
            Board = g.AddComponent<PauseBoard>(); Board.session = this; Board.panelMaterial = boardMaterial; Board.text = textMaterial; Board.click = click;
            Board.leftController = Pose(Hand.Left); Board.rightController = Pose(Hand.Right);
            g.SetActive(true);
        }

        static Transform Pose(Hand h)
        {
            var x = CockpitHand.Get(h); if (x != null) return x.Pose;
            var rig = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>(); return rig != null ? CockpitPilotRig.FindController(rig, h) : null;
        }

        public void Recentre() { var s = FindAnyObjectByType<SeatCalibration>(); if (s != null) s.Recenter(); }

        /// <summary>In front of the seat, or in front of the outside camera; drawn over everything.</summary>
        void Place()
        {
            if (View != null && OutsideView.Active) { Transform rig = View.Camera.transform.parent; Board.transform.SetPositionAndRotation(rig.position + rig.forward * 1.6f - rig.up * 0.05f, rig.rotation); Board.transform.localScale = Vector3.one * 0.72f; return; }
            if (OnFoot && Camera.main != null)
            {
                Transform head = Camera.main.transform; Vector3 ahead = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized; if (ahead == Vector3.zero) ahead = Vector3.forward;
                Board.transform.SetPositionAndRotation(head.position + ahead * 1.1f - Vector3.up * 0.08f, Quaternion.LookRotation(ahead)); Board.transform.localScale = Vector3.one * 0.5f; return;
            }
            Transform eye = seat != null && seat.eyeAnchor != null ? seat.eyeAnchor : transform;
            Board.transform.SetPositionAndRotation(eye.position + transform.forward * 0.64f - transform.up * 0.03f, transform.rotation); Board.transform.localScale = Vector3.one * 0.30f;
        }
    }

    /// <summary>The choices while the simulation is paused.</summary>
    public sealed class PauseBoard : HandBoard
    {
        public SessionControls session; public Material text;
        protected override Vector2 Extents => new(1.05f, 0.62f);
        protected override Material TextMaterial => text;
        protected override int Order => 60;
        protected override void Submit() => session.Resume();
        protected override Ray AimRay(Transform c) => OutsideView.Active && session.View != null ? session.View.Outside(c.position, c.forward) : base.AimRay(c);

        protected override void Build()
        {
            Panel("Rule", new Rect(-0.98f, 0.435f, 1.96f, 0.004f), 0.01f, new Color(0.45f, 0.9f, 0.6f, 0.9f), 1);
            Label("PAUSED", new Rect(-0.98f, 0.45f, 1.2f, 0.13f), 1.0f, TextAlignmentOptions.Left, Color.white);
            if (!session.OnFoot)
            {
                Row(0.335f, "CAMERA", new[] { ("COCKPIT", OutsideView.Mode.Cockpit), ("BEHIND", OutsideView.Mode.Chase), ("SIDE", OutsideView.Mode.Side), ("AHEAD", OutsideView.Mode.Ahead), ("FLY-BY", OutsideView.Mode.FlyBy) },
                    v => session.View != null && session.View.Current == v, v => { if (session.View != null) session.View.Show(v); });
                Row(0.205f, "HELMET SIGHT", new[] { ("ON", true), ("OFF", false) }, v => HelmetDisplay.Shown == v, v => HelmetDisplay.Shown = v);
                Row(0.075f, "BUTTON HELP", new[] { ("SHOW AT MY HANDS", true), ("HIDE", false) }, v => ControlHints.Shown == v, v => ControlHints.Shown = v);
            }
            Row(-0.055f, "VOLUME", new[] { ("QUIET", 0.35f), ("NORMAL", 0.7f), ("FULL", 1f) }, v => Mathf.Abs(SessionControls.Volume - v) < 0.05f, v => SessionControls.Volume = v);
            if (!session.OnFoot)
                Label("Outside the cockpit: the thumbstick of an empty hand turns and zooms, its B or Y changes the camera.", new Rect(-0.98f, -0.235f, 1.96f, 0.10f), 0.40f, TextAlignmentOptions.Left, new Color(0.8f, 0.86f, 0.9f));
            Add("RESUME", new Rect(0.505f, -0.52f, 0.475f, 0.19f), 0.80f, () => false, () => session.Resume(), true);
            if (!session.OnFoot) Add("CENTRE SEAT", new Rect(0.01f, -0.52f, 0.475f, 0.19f), 0.46f, () => false, () => session.Recentre(), false);
            if (SessionControls.ClimbOut != null && !session.OnFoot)
                Add(session.Parked ? "CLIMB OUT" : "CLIMB OUT\n<size=62%>when parked", new Rect(-0.485f, -0.52f, 0.475f, 0.19f), 0.46f, () => false, () => { if (!session.Parked) return; var climb = SessionControls.ClimbOut; session.Resume(); climb?.Invoke(); }, false);
            if (SessionControls.Exit != null) Add("LEAVE FLIGHT", new Rect(-0.98f, -0.52f, 0.475f, 0.19f), 0.46f, () => false, () => { var exit = SessionControls.Exit; session.Resume(); exit?.Invoke(); }, false);
        }
    }
}
