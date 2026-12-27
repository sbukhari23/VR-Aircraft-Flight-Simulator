using FlightSim.Core;
using UnityEngine;

namespace FlightSim.UI
{
    /// <summary>
    /// Selection Menu scene (report §2.3: scenario selection). Only offers choices that work today: aircraft (from
    /// AircraftCatalog), time of day (Akhtar's day/dusk lighting), mode (guided walkthrough or free flight) and a failure to
    /// practise in the air. Weather is left out until something uses it.
    /// </summary>
    public sealed class SelectionMenuScreen : MonoBehaviour
    {
        public const string Guided = "guided", Free = "free";

        [Tooltip("Optional click sound for buttons.")]
        public AudioClip clickSound;

        /// <summary>In the order of FailureType.</summary>
        public static readonly string[] Failures = { "None", "Engine failure", "Hydraulic failure", "Electrical failure", "Jammed aileron" };

        MenuKit.Page page;
        Canvas canvas;
        AudioSource click;
        AircraftCatalog catalog;

        static SessionData D => SessionState.Instance != null ? SessionState.Instance.Data : null;

        void Start()
        {
            catalog = AircraftCatalog.Load();
            canvas = MenuKit.CreateCanvas("SelectionCanvas", transform, new Vector2(1100, 950));
            click = canvas.gameObject.AddComponent<AudioSource>();
            click.playOnAwake = false; click.spatialBlend = 0.5f;
            MenuKit.Clicked += PlayClick;

            page = MenuKit.CreatePage(canvas, "Selection", "Choose your flight", "Pick a jet, the light and how you want to start.");

            var names = new string[catalog != null ? catalog.aircraft.Length : 0];
            for (int i = 0; i < names.Length; i++) { string dn = catalog.aircraft[i].displayName; int cut = dn.IndexOf(" ("); names[i] = cut > 0 ? dn.Substring(0, cut) : dn; }   // short label, fits the button
            page.Choice("Aircraft", names, AircraftIndex, i => { if (D != null) D.aircraftId = catalog.aircraft[i].id; });

            page.Choice("Time of day", new[] { "Day", "Dusk" },
                () => D != null && D.timeOfDay == TimeOfDay.Dusk ? 1 : 0,
                i => { if (D != null) D.timeOfDay = i == 1 ? TimeOfDay.Dusk : TimeOfDay.Day; });

            page.Choice("Mode", new[] { "Guided start", "Free flight" },
                () => D != null && D.scenarioId == Free ? 1 : 0,
                i => { if (D != null) D.scenarioId = i == 1 ? Free : Guided; },
                "Guided: step-by-step walk-around and engine start. Free: no guide.");

            page.Stepper("Failure", () => D != null ? Failures[(int)D.failure] : "-", () => NextFailure(-1), () => NextFailure(1), "<", ">",
                "Practise an emergency: it happens about 30 seconds after take-off.");

            page.Space(24);
            page.Button("Fly", Fly, primary: true);
            page.Button("Back", () => SceneFlow.Instance.GoTo(SceneFlow.MainMenu));

            page.Show(true);
            Place();
            Invoke(nameof(Place), 1f);
        }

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
