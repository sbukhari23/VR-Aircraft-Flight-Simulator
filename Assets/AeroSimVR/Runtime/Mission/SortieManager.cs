using System.Collections;
using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.World;
using AeroSimVR.XR;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AeroSimVR.Mission
{
    /// <summary>
    /// The sortie scene: shows the menu with the chosen jet parked in front of the pilot, then spawns that aircraft,
    /// seats the scene's XR rig in it and hands over to the weather and the mission director. Holding the left menu
    /// button (Escape in the Editor) for one second returns to the menu.
    /// </summary>
    public sealed class SortieManager : MonoBehaviour
    {
        public GameObject[] aircraftPrefabs = System.Array.Empty<GameObject>();
        public WeatherController weather;
        public MissionDirector director;
        public SortieMenu menu;
        public XROrigin origin;
        [Tooltip("Runway start and hangar stands lie on the ground; each jet stands on it with its own wheels.")] public Vector3 runwayStart = new(0f, 0.01f, -50f), airborneStart = new(-1500f, 900f, 3800f);
        public float airborneHeading = 38f, airborneSpeed = 200f;
        public Transform previewSpot;
        [Tooltip("Where the jets stand in the hangar, in the order of aircraftPrefabs.")] public Transform[] hangarStands = System.Array.Empty<Transform>();
        [Tooltip("Where the pilot stands for a start on foot.")] public Transform walkStart;
        public Mesh ladder; public Material propMaterial;
        [Tooltip("Start straight away with the current settings (tests, captures).")]
        public bool skipMenu;

        /// <summary>
        /// Starts a flight from the airport scenes with this aircraft prefab. Set by the project that has those scenes
        /// (AirportSortie); null hides the choice in the menu.
        /// </summary>
        public static System.Action<GameObject> AirportFlight;

        public HangarWalk Walk { get; private set; }
        public GameObject Aircraft { get; private set; }
        public bool Flying => Aircraft != null;
        GameObject preview; InputAction back; float held;

        void Awake()
        {
            back = new InputAction("Menu", InputActionType.Button, "<XRController>{LeftHand}/menuButton");
            back.AddBinding("<XRController>{LeftHand}/{Menu}"); back.AddBinding("<Keyboard>/escape");
            back.Enable();
            WorldOrigin.Clear();
        }

        void OnDestroy() { back.Disable(); back.Dispose(); }

        void Start()
        {
            weather.Apply(SortieSettings.Weather, SortieSettings.Night);
            if (skipMenu) { Launch(); return; }
            ShowPreview(); if (menu != null) menu.ShowLoadout(Prefab);
            if (menu != null) { menu.Changed += OnMenuChanged; menu.FlyPressed += Launch; }
        }

        void OnMenuChanged() { weather.Apply(SortieSettings.Weather, SortieSettings.Night); ShowPreview(); menu.ShowLoadout(Prefab); }

        GameObject Prefab => aircraftPrefabs.FirstOrDefault(p => p != null && p.name == SortieSettings.AircraftId) ?? aircraftPrefabs[0];

        /// <summary>A jet for the pilot has just been brought in; the project may prepare it (cheaper drawing, see AirportSortie).</summary>
        public static event System.Action<GameObject> JetSpawned;

        /// <summary>Instantiates without running Awake, so settings can be changed first.</summary>
        public static GameObject Dormant(GameObject prefab, out GameObject holder)
        {
            holder = new GameObject("Spawn"); holder.SetActive(false);
            var a = Instantiate(prefab, holder.transform); a.name = prefab.name;
            return a;
        }

        void ShowPreview()
        {
            string load = string.Join(",", SortieSettings.PicksFor(Prefab.name, Prefab.GetComponent<WeaponSystem>().stations));
            if (previewSpot == null || (preview != null && preview.name == Prefab.name && load == previewLoad)) return;
            if (preview != null) Destroy(preview);
            preview = ArmedCopy(Prefab, transform).gameObject; previewLoad = load;
            preview.transform.SetPositionAndRotation(previewSpot.position + Vector3.up * StandHeight(Prefab), previewSpot.rotation);
        }

        string previewLoad = "";

        /// <summary>A parked dummy with the weapons picked for this jet.</summary>
        public static Transform ArmedCopy(GameObject prefab, Transform parent)
        {
            var a = Dormant(prefab, out var holder); SortieSettings.Arm(a, prefab.name);
            var t = VisualCopy(a.transform, parent); t.name = prefab.name;
            if (Application.isPlaying) Destroy(holder); else DestroyImmediate(holder);
            return t;
        }

        /// <summary>
        /// Meshes and materials only. A copy of the full prefab with its scripts disabled still ran their Awake, which
        /// seated the player's rig in the parked jet (2026-12-22).
        /// </summary>
        public static Transform VisualCopy(Transform source, Transform parent)
        {
            var t = new GameObject(source.name).transform; t.SetParent(parent, false);
            t.localPosition = source.localPosition; t.localRotation = source.localRotation; t.localScale = source.localScale;
            if (source.TryGetComponent<MeshFilter>(out var mf) && source.TryGetComponent<MeshRenderer>(out var mr) && mf.sharedMesh != null && mr.enabled
                && !source.TryGetComponent<TMPro.TMP_Text>(out _) && !source.TryGetComponent<Avionics.HudRenderer>(out _) && !source.TryGetComponent<Avionics.TacticalDisplay>(out _))
            {
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                t.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            }
            foreach (Transform c in source) if (c.gameObject.activeSelf) VisualCopy(c, t);
            return t;
        }

        public void Launch()
        {
            if (Aircraft != null || Walk != null) return;
            if (SortieSettings.World == WorldKind.Airport && AirportFlight != null)
            {
                if (menu != null) menu.gameObject.SetActive(false);
                AirportFlight(Prefab); return;
            }
            if (preview != null) { preview.SetActive(false); Destroy(preview); }
            if (menu != null) menu.gameObject.SetActive(false);
            var mode = SortieSettings.Start; bool air = mode == StartMode.Airborne;
            weather.Apply(SortieSettings.Weather, SortieSettings.Night);
            if (mode == StartMode.Hangar && walkStart != null && hangarStands.Length > 0)
            {
                var stands = new HangarWalk.Stand[Mathf.Min(hangarStands.Length, aircraftPrefabs.Length)];
                for (int i = 0; i < stands.Length; i++) stands[i] = new HangarWalk.Stand { prefab = aircraftPrefabs[i], position = hangarStands[i].position + Vector3.up * StandHeight(aircraftPrefabs[i]), rotation = hangarStands[i].rotation };
                Walk = HangarWalk.Begin(origin, walkStart.position, walkStart.rotation, stands, ladder, propMaterial,
                    s => StartCoroutine(Board(s)));
                return;
            }
            Spawn(mode, air ? airborneStart : runwayStart + Vector3.up * StandHeight(Prefab), air ? Quaternion.Euler(0f, airborneHeading, 0f) : Quaternion.identity);
            if (Application.isPlaying) StartCoroutine(FindSeat());
        }

        /// <summary>Straight into the cockpit: the head belongs at the seat's eye point as soon as the headset has switched to seated.</summary>
        IEnumerator FindSeat()
        {
            var jet = Aircraft; if (jet == null || !jet.TryGetComponent(out CockpitPilotRig pilot)) yield break;
            yield return RigSettling.Settled(pilot.SeatedOrigin);
            var seat = FindAnyObjectByType<SeatCalibration>(); if (jet != null && pilot.SeatedOrigin != null && seat != null) seat.Recenter();
        }

        IEnumerator Board(HangarWalk.Stand s)
        {
            var light = Darken();                                       // no visible jump
            yield return new WaitForSecondsRealtime(0.25f);
            SortieSettings.AircraftId = s.prefab.name; Walk.End(); Walk = null;
            Spawn(StartMode.ColdStart, s.position, s.rotation);
            yield return RigSettling.Settled(Aircraft.TryGetComponent(out CockpitPilotRig pilot) ? pilot.SeatedOrigin : null);
            var seat = FindAnyObjectByType<SeatCalibration>(); if (seat != null) seat.Recenter();      // it stands in the scene, not on the jet
            yield return new WaitForSecondsRealtime(0.1f);
            light();
        }

        /// <summary>Turns the picture black; the result turns it on again.</summary>
        System.Action Darken()
        {
            Camera eye = origin.Camera; int mask = eye.cullingMask; CameraClearFlags clear = eye.clearFlags; Color colour = eye.backgroundColor;
            eye.cullingMask = 0; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black;
            return () => { eye.cullingMask = mask; eye.clearFlags = clear; eye.backgroundColor = colour; };
        }

        bool changingSeat;
        void ClimbOut() { if (!changingSeat && Walk == null && Aircraft != null) StartCoroutine(GetOut()); }

        /// <summary>Out of the parked jet; the pilot walks around it and can board it again.</summary>
        IEnumerator GetOut()
        {
            changingSeat = true; var light = Darken();
            yield return new WaitForSecondsRealtime(0.25f);
            ServicePoint.TurnOut(Aircraft);
            HangarWalk.AtLadder(Aircraft, 0.5f, out Vector3 at, out Quaternion facing);
            if (Aircraft.GetComponent<CockpitPilotRig>().LeaveSeat(at, facing))
            {
                yield return RigSettling.Settled(origin);          // the headset switches to standing first
                Walk = HangarWalk.AroundJet(origin, Aircraft, 0.5f, ladder, propMaterial, s => StartCoroutine(BoardAgain()));
                OpenService();
            }
            yield return new WaitForSecondsRealtime(0.1f);
            light(); changingSeat = false;
        }

        ServiceBoard service;
        void OpenService()
        {
            service = ServiceBoard.Open(Aircraft, aircraftPrefabs, null, origin, p => { if (!changingSeat && Walk != null) StartCoroutine(Serve(p)); });
            if (service == null) Walk.Note = "WEAPONS AND OTHER JETS: PARK AT THE HANGAR";
        }
        void CloseService() { if (service != null) Destroy(service.gameObject); service = null; }

        /// <summary>A fresh jet where the old one stood; the pilot stays on foot next to it.</summary>
        IEnumerator Serve(GameObject jet)
        {
            changingSeat = true; var light = Darken();
            yield return new WaitForSecondsRealtime(0.25f);
            Walk.End(); Walk = null; CloseService();
            HangarWalk.AtLadder(Aircraft, 0f, out Vector3 ground, out Quaternion facing);
            Vector3 at = Aircraft.transform.position; at.y = ground.y + StandHeight(jet);
            GameObject old = Aircraft; old.SetActive(false);
            SortieSettings.AircraftId = jet.name;
            Spawn(StartMode.ColdStart, at, facing * Quaternion.Euler(0f, -90f, 0f), false);
            Destroy(old);
            yield return null;
            Walk = HangarWalk.AroundJet(origin, Aircraft, 0.5f, ladder, propMaterial, s => StartCoroutine(BoardAgain()));
            OpenService();
            yield return new WaitForSecondsRealtime(0.1f);
            light(); changingSeat = false;
        }

        IEnumerator BoardAgain()
        {
            changingSeat = true; var light = Darken();
            yield return new WaitForSecondsRealtime(0.25f);
            Walk.End(); Walk = null; CloseService();
            Aircraft.GetComponent<CockpitPilotRig>().SeatPilot();
            yield return RigSettling.Settled(origin);
            var seat = FindAnyObjectByType<SeatCalibration>(); if (seat != null) seat.Recenter();
            yield return new WaitForSecondsRealtime(0.1f);
            light(); changingSeat = false;
        }

        /// <summary>Height of the aircraft's origin above the ground when it stands on its wheels (suspension at its rest position).</summary>
        public static float StandHeight(GameObject jet)
        {
            float low = 0f; Transform root = jet.transform;
            foreach (var w in jet.GetComponentsInChildren<WheelCollider>(true))
                low = Mathf.Min(low, root.InverseTransformPoint(w.transform.TransformPoint(w.center)).y - w.radius - w.suspensionDistance * w.suspensionSpring.targetPosition);
            return low < 0f ? -low : 1.75f;
        }

        void Spawn(StartMode mode, Vector3 at, Quaternion heading, bool seated = true)
        {
            bool air = mode == StartMode.Airborne, cold = mode is StartMode.ColdStart or StartMode.Hangar;
            var a = Dormant(Prefab, out var holder);
            var systems = a.GetComponent<AircraftSystems>(); systems.hotStart = !cold;
            SortieSettings.Arm(a, Prefab.name);
            var rig = a.GetComponent<CockpitPilotRig>(); if (rig != null) { rig.farClip = 120000f; rig.seatPilotOnStart = seated; }
            a.transform.SetPositionAndRotation(at, heading);
            a.transform.SetParent(null, true);          // Awake runs here: systems start, the scene rig is seated
            Destroy(holder);
            Aircraft = a;
            JetSpawned?.Invoke(a);
            var flight = a.GetComponent<FlightModel>();
            if (air)
            {
                systems.StartAirborne();
                flight.Body.linearVelocity = a.transform.forward * airborneSpeed;
                flight.commands.Throttle = 0.7f;
            }
            weather.aircraft = flight; weather.Apply(SortieSettings.Weather, SortieSettings.Night);
            if (SortieSettings.Night && a.TryGetComponent<AircraftLights>(out var lights)) lights.SetForNight(!cold);
            var world = FindAnyObjectByType<WorldOrigin>(); if (world == null) world = new GameObject("World Origin").AddComponent<WorldOrigin>();
            world.focus = a.transform;
            SessionControls.Exit = Leave; SessionControls.ClimbOut = ClimbOut;
            if (!seated) { director.Take(a); return; }
            SortieSettings.Debrief = "";
            if (hangarStands.Length > 0 && FindAnyObjectByType<ServicePoint>() == null)
            {
                Vector3 middle = Vector3.zero; foreach (var s in hangarStands) middle += s.position / hangarStands.Length;
                ServicePoint.Put(hangarStands[0].parent, middle, 60f).Hangar(hangarStands[0].rotation, new Vector2(30f, 26f), System.Array.ConvertAll(hangarStands, s => s.position)).name = "Hangar Service";
            }
            director.Begin(a, SortieSettings.Mission);
            Debug.Log($"[AeroSim] Sortie {SortieSettings.Mission} in {SortieSettings.AircraftId}, {SortieSettings.Weather}{(SortieSettings.Night ? " at night" : "")}, {mode}.");
        }

        void Update()
        {
            held = back.IsPressed() && (Flying || Walk != null) ? held + Time.unscaledDeltaTime : 0f;
            if (held > 1f) { held = -999f; Leave(); }
        }

        /// <summary>Back to the briefing.</summary>
        void Leave() { SessionControls.Exit = SessionControls.ClimbOut = null; SceneManager.LoadScene(SceneManager.GetActiveScene().name); }
    }
}
