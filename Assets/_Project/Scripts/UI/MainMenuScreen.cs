using FlightSim.Core;
using UnityEngine;

namespace FlightSim.UI
{
    /// <summary>
    /// Main Menu scene (report §2.3: "Main Menu (settings, calibration)"). Two pages: the menu itself and Settings.
    /// Every setting writes SessionState and saves at once; SessionBindings applies it to the rig and audio.
    /// </summary>
    public sealed class MainMenuScreen : MonoBehaviour
    {
        [Tooltip("Optional click sound for buttons.")]
        public AudioClip clickSound;

        MenuKit.Page menu, settings;
        Canvas canvas;
        AudioSource click;

        static SessionData D => SessionState.Instance != null ? SessionState.Instance.Data : null;
        static void Save() { if (SessionState.Instance != null) SessionState.Instance.Save("settings"); }

        /// <summary>The briefing for combat sorties, when this build has it.</summary>
        const string Missions = "Sortie";
        bool missions;

        void Start()
        {
            missions = Application.CanStreamedLevelBeLoaded(Missions);
            canvas = MenuKit.CreateCanvas("MainMenuCanvas", transform, new Vector2(1100, 920));
            click = canvas.gameObject.AddComponent<AudioSource>();
            click.playOnAwake = false; click.spatialBlend = 0.5f;
            MenuKit.Clicked += PlayClick;

            menu = MenuKit.CreatePage(canvas, "Menu", "VR Aircraft Flight Simulator",
                "Walk around the jet, climb in, start the engines and fly.");
            menu.Space(30);
            menu.Button("Start flight", () => SceneFlow.Instance.GoTo(SceneFlow.SelectionMenu), primary: true);
            if (missions) menu.Button("Missions", () => SceneFlow.Instance.GoTo(Missions));
            menu.Button("Settings", () => ShowSettings(true));
            menu.Button("Quit", Quit);
            menu.Space(40);
            menu.Text("Point at a button with either controller and pull the TRIGGER.", 26, MenuKit.MutedText, TMPro.FontStyles.Italic, 40);

            settings = MenuKit.CreatePage(canvas, "Settings", "Settings", "Changes are saved straight away.");
            settings.Choice("Turning", new[] { "Snap", "Smooth" },
                () => D != null && !D.snapTurn ? 1 : 0, i => { if (D == null) return; D.snapTurn = i == 0; Save(); },
                "Snap turning is more comfortable for most people.");
            settings.Stepper("Snap angle", () => D != null ? Mathf.RoundToInt(D.snapTurnDegrees) + "°" : "-",
                () => { if (D == null) return; D.snapTurnDegrees = Mathf.Max(15f, D.snapTurnDegrees - 15f); Save(); },
                () => { if (D == null) return; D.snapTurnDegrees = Mathf.Min(90f, D.snapTurnDegrees + 15f); Save(); });
            settings.Choice("Walk with stick", new[] { "Off", "On" },
                () => D != null && D.smoothMove ? 1 : 0, i => { if (D == null) return; D.smoothMove = i == 1; Save(); },
                "Off = move by teleporting, which avoids motion sickness.");
            settings.Stepper("Volume", () => D != null ? Mathf.RoundToInt(D.masterVolume * 100f) + "%" : "-",
                () => { if (D == null) return; D.masterVolume = Mathf.Max(0f, Mathf.Round(D.masterVolume * 10f - 1f) / 10f); Save(); },
                () => { if (D == null) return; D.masterVolume = Mathf.Min(1f, Mathf.Round(D.masterVolume * 10f + 1f) / 10f); Save(); });
            settings.Choice("Vibration", new[] { "Off", "On" },
                () => D != null && D.haptics ? 1 : 0, i => { if (D == null) return; D.haptics = i == 1; Save(); });
            settings.Button("Reset seat position", () => { if (D == null) return; D.seatOffset = Vector2.zero; Save(); });
            settings.Space(10);
            settings.Button("Back", () => ShowSettings(false), primary: true);

            ShowSettings(false);
            Place();
            Invoke(nameof(Place), 1f);   // again once the headset pose is known
        }

        void OnDestroy() => MenuKit.Clicked -= PlayClick;

        void ShowSettings(bool on)
        {
            settings.Show(on); menu.Show(!on);
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1100, on ? 1130 : missions ? 775 : 640);   // panel fits its page
        }

        void Place() => MenuKit.PlaceInFront(canvas.transform, 2f, 0.1f);

        void PlayClick() { if (clickSound != null && click != null) click.PlayOneShot(clickSound, 0.6f); }

        static void Quit()
        {
            if (SessionState.Instance != null) SessionState.Instance.Save("quit");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
