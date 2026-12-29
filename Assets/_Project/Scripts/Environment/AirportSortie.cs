using System.Collections;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using AeroSimVR.World;
using AeroSimVR.XR;
using FlightSim.Core;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FlightSim.Environments
{
    /// <summary>
    /// Flies the aircraft chosen in the briefing menu from the airport scenes. SceneFlow loads Cockpit and Airport as
    /// always; this puts the chosen jet in place of the one in the Cockpit scene and seats the pilot. For a start on foot the
    /// jets stand in hangars 1 and 2 and the pilot walks to one (HangarWalk). Holding the left menu button for a second goes back
    /// to the briefing. Entering the airport in any other way leaves the Cockpit scene untouched.
    /// </summary>
    public sealed class AirportSortie : MonoBehaviour
    {
        const string MenuScene = "Sortie";
        static readonly Vector3 RunwayStart = new Vector3(300f, 0.01f, 60f), AirborneStart = new Vector3(300f, 900f, -3000f);

        static GameObject[] fleet = System.Array.Empty<GameObject>();     // every jet of the briefing, for the hangars
        static Mesh ladder; static Material props;
        static GameObject prefab;           // set while a flight from the menu is running
        static bool flownOnce;              // after a crash an airborne start becomes a runway start

        FlightModel flight;
        CockpitPilotRig cockpit;
        GameObject visitor;                 // the standing player rig of the Cockpit scene
        HangarWalk walk;
        EnvironmentSwitch world;
        InputAction back;
        float held, seconds, visitorHeight; bool changingSeat; XROrigin.TrackingOriginMode standing = XROrigin.TrackingOriginMode.Floor;

        public static AirportSortie Current { get; private set; }
        public FlightModel Flight => flight;
        public HangarWalk Walk => walk;
        public bool Seated => cockpit != null && cockpit.SeatedOrigin != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            prefab = null; flownOnce = false; Current = null;
            SortieSettings.GetFailure = () => (FailureKind)(int)SessionState.Instance.Data.failure;       // same order in both lists
            SortieSettings.SetFailure = k => SessionState.Instance.Data.failure = (FailureType)(int)k;
            SortieSettings.GetSeverity = () => SessionState.Instance.Data.failureSeverity; SortieSettings.SetSeverity = v => SessionState.Instance.Data.failureSeverity = v;
            SortieSettings.MainMenu = Application.CanStreamedLevelBeLoaded(SceneFlow.MainMenu) ? () => SceneFlow.Instance.GoTo(SceneFlow.MainMenu) : null;
            SortieManager.AirportFlight = Application.CanStreamedLevelBeLoaded(SceneFlow.Airport) && Application.CanStreamedLevelBeLoaded(SceneFlow.Cockpit) ? Enter : null;
            SortieManager.JetSpawned -= DrawCheaply; SortieManager.JetSpawned += DrawCheaply;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        /// <summary>What AircraftSelector gives its jets: the outside as one mesh, and no cockpit details from far away.</summary>
        static void DrawCheaply(GameObject jet) { CockpitDetail.Apply(jet); JetSkinRenderer.Apply(jet); }

        static bool Dusk => SortieSettings.Night || SortieSettings.Weather == WeatherKind.GoldenHour;

        static void Enter(GameObject aircraft)
        {
            prefab = aircraft; flownOnce = false; AircraftSelector.Suspended = true;
            var menu = FindAnyObjectByType<SortieManager>();
            if (menu != null) { fleet = menu.aircraftPrefabs; ladder = menu.ladder; props = menu.propMaterial; }
            SessionData data = SessionState.Instance.Data;
            data.aircraftId = aircraft.name; data.scenarioId = FlightSim.UI.SelectionMenuScreen.Free; data.weather = "clear";
            data.timeOfDay = Dusk ? TimeOfDay.Dusk : TimeOfDay.Day;
            data.enginesRunning = SortieSettings.Start is StartMode.RunwayHot or StartMode.Airborne; data.airborne = SortieSettings.Start == StartMode.Airborne;
            data.view = SortieSettings.Start != StartMode.Hangar ? ViewPoint.Cockpit : ViewPoint.AirportFront;
            SceneFlow.Instance.EnterEnvironment(SceneFlow.Airport);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == MenuScene || scene.name == SceneFlow.MainMenu) { prefab = null; AircraftSelector.Suspended = false; return; }
            if (prefab == null)
            {
                // A flight from the main menu: nothing may be left over from a sortie on the island.
                if (scene.name == SceneFlow.Cockpit) { WorldOrigin.Clear(); DayNight.Night = SessionState.Instance.Data.timeOfDay == TimeOfDay.Dusk ? 0.6f : 0f; }
                return;
            }
            if (scene.name != SceneFlow.Cockpit) return;
            EnvironmentSwitch world = null;
            foreach (GameObject root in scene.GetRootGameObjects()) if (world == null) world = root.GetComponentInChildren<EnvironmentSwitch>(true);
            if (world == null) { Debug.LogError("[Airport] The Cockpit scene has no EnvironmentSwitch."); return; }
            var go = new GameObject("Airport Sortie");
            go.transform.SetParent(world.transform, false);
            go.AddComponent<AirportSortie>().Begin(world);
        }

        void Begin(EnvironmentSwitch cockpitScene)
        {
            Current = this; world = cockpitScene;
            WorldOrigin.Clear();
            StartMode start = SortieSettings.Start;
            if (start == StartMode.Airborne && flownOnce) start = StartMode.RunwayHot;
            if (start == StartMode.Hangar && fleet.Length == 0) start = StartMode.ColdStart;
            flownOnce = true;

            // The scene's own jet makes room for the chosen one.
            GameObject old = world.flight.gameObject;
            old.transform.GetPositionAndRotation(out Vector3 parking, out Quaternion heading);
            world.enabled = false;
            old.SetActive(false);
            Destroy(old);
            Transform detail = world.transform.Find("CockpitDetailLOD");
            if (detail != null) detail.gameObject.SetActive(false);         // it belongs to that jet
            DayNight.Night = Dusk ? 0.6f : 0f;

            var rig = FindAnyObjectByType<XROrigin>();
            visitor = rig != null ? rig.gameObject : null;
            visitorHeight = visitor != null ? visitor.transform.position.y : 0f;
            back = new InputAction("Menu", InputActionType.Button, "<XRController>{LeftHand}/menuButton");
            back.AddBinding("<XRController>{LeftHand}/{Menu}"); back.AddBinding("<Keyboard>/escape"); back.Enable();
            StartCoroutine(ClearTheApron());
            if (start == StartMode.Hangar && visitor != null)
            {
                world.flight = null; world.damage = null; world.enabled = true;       // holds time until the airport is there
                StartCoroutine(OnFoot());
                return;
            }
            if (start == StartMode.ColdStart || start == StartMode.Hangar) Place(StartMode.ColdStart, parking, heading);
            else Place(start, start == StartMode.Airborne ? AirborneStart : RunwayStart + Vector3.up * SortieManager.StandHeight(prefab), Quaternion.identity);
            Sit();
        }

        /// <summary>Spawns the chosen jet and hands it to the scene.</summary>
        void Place(StartMode start, Vector3 at, Quaternion heading)
        {
            GameObject jet = SortieManager.Dormant(prefab, out GameObject holder);
            jet.GetComponent<AircraftSystems>().hotStart = start != StartMode.ColdStart;
            SortieSettings.Arm(jet, prefab.name);
            cockpit = jet.GetComponent<CockpitPilotRig>();
            cockpit.seatPilotOnStart = false; cockpit.farClip = 120000f;
            jet.transform.SetPositionAndRotation(at, heading);
            world.enabled = false;
            jet.transform.SetParent(world.transform, true);                 // wakes up here
            Destroy(holder);
            DrawCheaply(jet);
            flight = jet.GetComponent<FlightModel>();
            SessionControls.Exit = () => StartCoroutine(LeaveWhenReady());
            SessionControls.ClimbOut = visitor != null ? () => { if (!changingSeat && walk == null && !SceneFlow.Busy) StartCoroutine(GetOut()); } : null;
            if (start == StartMode.Airborne)
            {
                jet.GetComponent<AircraftSystems>().StartAirborne();
                flight.Body.linearVelocity = jet.transform.forward * 200f;
                flight.commands.Throttle = 0.7f;
            }
            if (Dusk && jet.TryGetComponent(out AircraftLights lights)) lights.SetForNight(start != StartMode.ColdStart);
            world.flight = flight;
            world.damage = jet.GetComponent<AircraftDamage>();
            world.enabled = true;
        }

        static bool AirportReady => SceneManager.GetActiveScene().name == SceneFlow.Airport;

        /// <summary>The steps of the scene's own jet have no jet to lead to.</summary>
        IEnumerator ClearTheApron()
        {
            while (!AirportReady) yield return null;
            foreach (string name in new[] { "BoardingStand", "Walkthrough" }) { GameObject g = GameObject.Find(name); if (g != null) g.SetActive(false); }      // the pads of the guided tour belong to that jet too
        }

        IEnumerator OnFoot()
        {
            while (!AirportReady) yield return null;
            Physics.SyncTransforms();
            var stands = new HangarWalk.Stand[Mathf.Min(fleet.Length, 2)];
            for (int i = 0; i < stands.Length; i++)
                stands[i] = new HangarWalk.Stand { prefab = fleet[i], position = new Vector3(-70f * i, 0.01f + SortieManager.StandHeight(fleet[i]), -113f), rotation = Quaternion.identity };
            var rig = visitor.GetComponent<XROrigin>();
            walk = HangarWalk.Begin(rig, new Vector3(-31f, visitor.transform.position.y, -72f), Quaternion.Euler(0f, 180f, 0f), stands, ladder, props,
                s => StartCoroutine(Board(s)));
        }

        /// <summary>Takes the pilot into the seat, behind a short fade.</summary>
        IEnumerator Board(HangarWalk.Stand s)
        {
            var fader = SceneFlow.Instance.GetComponent<ScreenFader>();
            yield return fader.Fade(1f, 0.3f);
            walk.End(); walk = null; prefab = s.prefab; SortieSettings.AircraftId = prefab.name; SessionState.Instance.Data.aircraftId = prefab.name;
            Place(StartMode.ColdStart, s.position, s.rotation);
            Sit();
            yield return null;
            yield return fader.Fade(0f, 0.3f);
        }

        /// <summary>Out of the parked jet; the pilot walks around it and can board it again.</summary>
        IEnumerator GetOut()
        {
            changingSeat = true;
            var fader = SceneFlow.Instance.GetComponent<ScreenFader>();
            yield return fader.Fade(1f, 0.3f);
            ServicePoint.TurnOut(cockpit.gameObject);
            HangarWalk.AtLadder(cockpit.gameObject, visitorHeight, out Vector3 at, out Quaternion facing);
            if (cockpit.LeaveSeat(at, facing))
            {
                visitor.SetActive(true);
                visitor.GetComponent<XROrigin>().RequestedTrackingOriginMode = standing;      // the seat had switched the headset to "seated"
                yield return RigSettling.Settled(visitor.GetComponent<XROrigin>());           // the headset switches to standing first
                walk = HangarWalk.AroundJet(visitor.GetComponent<XROrigin>(), cockpit.gameObject, visitorHeight, ladder, props, s => StartCoroutine(BoardAgain()));
                OpenService();
            }
            yield return null;
            yield return fader.Fade(0f, 0.3f);
            changingSeat = false;
        }

        ServiceBoard service;
        void OpenService()
        {
            service = ServiceBoard.Open(cockpit.gameObject, fleet, null, visitor.GetComponent<XROrigin>(), p => { if (!changingSeat && walk != null && !SceneFlow.Busy) StartCoroutine(Serve(p)); });
            if (service == null) walk.Note = "WEAPONS AND OTHER JETS: PARK AT A HANGAR";
        }
        void CloseService() { if (service != null) Destroy(service.gameObject); service = null; }

        /// <summary>A fresh jet where the old one stood; the pilot stays on foot next to it.</summary>
        IEnumerator Serve(GameObject chosen)
        {
            changingSeat = true;
            var fader = SceneFlow.Instance.GetComponent<ScreenFader>();
            yield return fader.Fade(1f, 0.3f);
            walk.End(); walk = null; CloseService();
            GameObject old = cockpit.gameObject;
            HangarWalk.AtLadder(old, 0f, out Vector3 ground, out Quaternion facing);
            Vector3 at = old.transform.position; at.y = ground.y + SortieManager.StandHeight(chosen);
            old.SetActive(false);
            prefab = chosen; SortieSettings.AircraftId = chosen.name; SessionState.Instance.Data.aircraftId = chosen.name;
            Place(StartMode.ColdStart, at, facing * Quaternion.Euler(0f, -90f, 0f));
            Destroy(old);
            yield return null;
            walk = HangarWalk.AroundJet(visitor.GetComponent<XROrigin>(), cockpit.gameObject, visitorHeight, ladder, props, s => StartCoroutine(BoardAgain()));
            OpenService();
            yield return null;
            yield return fader.Fade(0f, 0.3f);
            changingSeat = false;
        }

        IEnumerator BoardAgain()
        {
            changingSeat = true;
            var fader = SceneFlow.Instance.GetComponent<ScreenFader>();
            yield return fader.Fade(1f, 0.3f);
            walk.End(); walk = null; CloseService();
            Sit();
            yield return RigSettling.Settled(cockpit.SeatedOrigin);
            yield return null;
            yield return fader.Fade(0f, 0.3f);
            changingSeat = false;
        }

        void OnDestroy()
        {
            back?.Dispose();
            if (Current == this) { Current = null; DayNight.Night = 0f; }
        }

        void Update()
        {
            seconds += Time.deltaTime;
            held = back.IsPressed() ? held + Time.unscaledDeltaTime : 0f;
            if (held > 1f && !SceneFlow.Busy) { held = -999f; Leave(); }
        }

        void Sit()
        {
            if (visitor != null && visitor.activeSelf) standing = CockpitPilotRig.StandingMode(visitor.GetComponent<XROrigin>());
            if (visitor != null) visitor.SetActive(false);          // the jet brings its own seated rig
            cockpit.SeatPilot();
            StartCoroutine(Recentre());
        }

        IEnumerator Recentre()
        {
            yield return RigSettling.Settled(cockpit.SeatedOrigin);                   // the head pose of the new rig arrives first
            var seat = FindAnyObjectByType<SeatCalibration>();
            if (seat != null) seat.Recenter();
        }

        /// <summary>SceneFlow ignores a call while it is loading.</summary>
        IEnumerator LeaveWhenReady() { while (SceneFlow.Busy) yield return null; Leave(); }

        void Leave()
        {
            SessionControls.Exit = SessionControls.ClimbOut = null;
            SortieSettings.Debrief = $"AIRPORT FLIGHT  {(int)seconds / 60}:{(int)seconds % 60:00}" + (flight != null && flight.TryGetComponent(out AircraftDamage d) && d.AnyDamage ? "\nDamage: " + d.DamageSummary().Replace('\n', ',') : "");
            SceneFlow.Instance.GoTo(MenuScene);
        }
    }
}
