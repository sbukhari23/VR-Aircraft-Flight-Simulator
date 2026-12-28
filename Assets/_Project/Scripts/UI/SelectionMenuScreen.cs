using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using FlightSim.Core;
using UnityEngine;

namespace FlightSim.UI
{
    /// <summary>
    /// Selection Menu scene (report §2.3: scenario selection). Only offers choices that work today: aircraft (from
    /// AircraftCatalog), time of day (Akhtar's day/dusk lighting), weapons for every station (second page), mode (guided walkthrough or free
    /// flight) and a failure to practise in the air. Weather is left out until something uses it.
    /// </summary>
    public sealed class SelectionMenuScreen : MonoBehaviour
    {
        public const string Guided = "guided", Free = "free";

        [Tooltip("Optional click sound for buttons.")]
        public AudioClip clickSound;

        /// <summary>In the order of FailureType.</summary>
        public static readonly string[] Failures = { "None", "Engine failure", "Hydraulic failure", "Electrical failure", "Jammed aileron" };

        MenuKit.Page page, weapons;
        Canvas canvas;
        AudioSource click;
        AircraftCatalog catalog;

        static SessionData D => SessionState.Instance != null ? SessionState.Instance.Data : null;

        void Start()
        {
            catalog = AircraftCatalog.Load();
            canvas = MenuKit.CreateCanvas("SelectionCanvas", transform, new Vector2(1100, 1240));
            click = canvas.gameObject.AddComponent<AudioSource>();
            click.playOnAwake = false; click.spatialBlend = 0.5f;
            MenuKit.Clicked += PlayClick;

            page = MenuKit.CreatePage(canvas, "Selection", "Choose your flight", "Pick a jet, the light and how you want to start.");

            var names = new string[catalog != null ? catalog.aircraft.Length : 0];
            for (int i = 0; i < names.Length; i++) { string dn = catalog.aircraft[i].displayName; int cut = dn.IndexOf(" ("); names[i] = cut > 0 ? dn.Substring(0, cut) : dn; }   // short label, fits the button
            page.Choice("Aircraft", names, AircraftIndex, i => { if (D != null) D.aircraftId = catalog.aircraft[i].id; });

            page.Choice("Weapons", new[] { "Choose weapons" }, () => -1, _ => OpenWeapons());
            page.Info(() => { var w = Jet(out string id); return w == null ? "" : LoadoutTotal.Of(w.stations, SortieSettings.PicksFor(id, w.stations, LoadoutPreset.Mixed)).ToString(); });

            page.Choice("Time of day", new[] { "Day", "Dusk" },
                () => D != null && D.timeOfDay == TimeOfDay.Dusk ? 1 : 0,
                i => { if (D != null) D.timeOfDay = i == 1 ? TimeOfDay.Dusk : TimeOfDay.Day; });

            page.Choice("Mode", new[] { "Guided start", "Free flight" },
                () => D != null && D.scenarioId == Free ? 1 : 0,
                i => { if (D != null) D.scenarioId = i == 1 ? Free : Guided; },
                "Guided: step-by-step walk-around and engine start. Free: no guide.");

            page.Stepper("Failure", () => D != null ? Failures[(int)D.failure] : "-", () => NextFailure(-1), () => NextFailure(1), "<", ">");
            page.Choice("How bad", new[] { "Low", "Medium", "High" }, () => D != null ? (int)D.failureSeverity : 1, i => { if (D != null) D.failureSeverity = (FailureSeverity)i; });
            page.Info(() => D == null ? "" : D.failure == FailureType.None ? "Practise an emergency in the air." : "About 30 seconds after take-off: " + FailureScenario.Describe(SessionBindings.KindOf(D.failure), D.failureSeverity));

            page.Space(24);
            page.Button("Fly", Fly, primary: true);
            page.Button("Back", () => SceneFlow.Instance.GoTo(SceneFlow.MainMenu));

            page.Show(true);
            Place();
            Invoke(nameof(Place), 1f);
        }

        /// <summary>Weapons of the chosen jet (from its prefab); null = it has no stations.</summary>
        WeaponSystem Jet(out string id)
        {
            id = null; if (catalog == null || catalog.aircraft.Length == 0) return null;
            var entry = catalog.aircraft[AircraftIndex()]; id = entry.id;
            return entry.prefab != null && entry.prefab.TryGetComponent(out WeaponSystem w) && w.stations.Length > 0 ? w : null;
        }

        /// <summary>Second page: one row per pair of stations, so every mix is possible. Made anew because the jets differ.</summary>
        public void OpenWeapons()
        {
            var w = Jet(out string id); if (w == null) return;
            if (weapons != null) { weapons.root.SetActive(false); Destroy(weapons.root); }
            var stations = w.stations; int[] Picks() => SortieSettings.PicksFor(id, stations, LoadoutPreset.Mixed);
            weapons = MenuKit.CreatePage(canvas, "Weapons", "Choose your weapons", "Mix them as you like. Left and right side carry the same.");
            var sets = new[] { LoadoutTotal.Preset(stations, LoadoutPreset.Air), LoadoutTotal.Preset(stations, LoadoutPreset.Strike), LoadoutTotal.Preset(stations, LoadoutPreset.Mixed), LoadoutTotal.Clean(stations) };
            weapons.Choice("Ready-made", new[] { "Air", "Strike", "Mixed", "Gun only" }, () => { var now = Picks(); return System.Array.FindIndex(sets, s => s.SequenceEqual(now)); }, i => SortieSettings.SetLoadout(id, sets[i]));
            for (int s = 0; s < stations.Length; s++)
            {
                int at = s, n = stations[s].options.Length; string name = stations[s].name;
                void Step(int by) { var p = Picks(); p[at] = (p[at] + by + n) % n; SortieSettings.SetLoadout(id, p); }
                weapons.Stepper(name.Substring(0, 1) + name.Substring(1).ToLowerInvariant(), () => stations[at].options[Picks()[at]].name, () => Step(-1), () => Step(1), "<", ">");
            }
            weapons.Info(() => { var t = LoadoutTotal.Of(stations, Picks()); return $"{t}\n{Mathf.RoundToInt(t.mass)} kg of weapons, {w.gunRounds} gun rounds"; }, 84, 32);
            weapons.Button("Done", CloseWeapons, primary: true);
            page.Show(false); weapons.Show(true);
        }

        public void CloseWeapons() { weapons.Show(false); page.Show(true); }

        void OnDestroy() => MenuKit.Clicked -= PlayClick;

        static void NextFailure(int step) { if (D != null) D.failure = (FailureType)(((int)D.failure + step + Failures.Length) % Failures.Length); }

        int AircraftIndex()
        {
            if (catalog == null || D == null) return 0;
            for (int i = 0; i < catalog.aircraft.Length; i++) if (catalog.aircraft[i].id == D.aircraftId) return i;
            return 0;
        }

        static void Fly()
        {
            if (SessionState.Instance != null) SessionState.Instance.Save("selection");
            SceneFlow.Instance.EnterEnvironment(SceneFlow.Airport);
        }

        void Place() => MenuKit.PlaceInFront(canvas.transform, 2f, 0.1f);

        void PlayClick() { if (clickSound != null && click != null) click.PlayOneShot(clickSound, 0.6f); }
    }
}
