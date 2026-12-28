using System;
using AeroSimVR.Flight;
using AeroSimVR.World;
using AeroSimVR.XR;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>The briefing board: aircraft, base, mission, weather, time and start (<see cref="HandBoard"/> does the pointing).</summary>
    public sealed class SortieMenu : HandBoard
    {
        public event Action Changed, FlyPressed;
        TextMeshPro debrief, detail;
        /// <summary>The loadout board, to the right of this one.</summary>
        public LoadoutBoard Loadout { get; private set; }

        /// <summary>Shows the stations of this jet on the second board (made on first use).</summary>
        public void ShowLoadout(GameObject prefab)
        {
            if (Loadout == null)
            {
                var g = new GameObject("Loadout Board"); g.SetActive(false); g.transform.SetParent(transform.parent, false);
                // hinged on the right edge of the briefing, turned toward the pilot
                var turn = transform.rotation * Quaternion.Euler(0f, 32f, 0f); float k = transform.lossyScale.x;
                g.transform.SetPositionAndRotation(transform.position + transform.right * (1.10f * k) + turn * Vector3.right * (1.0f * k), turn); g.transform.localScale = transform.localScale;
                Loadout = g.AddComponent<LoadoutBoard>(); Loadout.panelMaterial = panelMaterial; Loadout.leftController = leftController; Loadout.rightController = rightController; Loadout.click = click;
                Loadout.aircraft = prefab; Loadout.Picked = () => Changed?.Invoke(); g.SetActive(true);
            }
            Loadout.Show(prefab);
        }

        void OnDisable() { if (Loadout != null) Loadout.gameObject.SetActive(false); }
        protected override Vector2 Extents => new(1.05f, 0.855f);
        protected override void Submit() => FlyPressed?.Invoke();

        protected override void Build()
        {
            Panel("Rule", new Rect(-0.98f, 0.670f, 1.96f, 0.004f), 0.01f, new Color(0.45f, 0.9f, 0.6f, 0.9f), 1);
            Label("AEROSIM VR", new Rect(-0.98f, 0.685f, 1.2f, 0.13f), 1.0f, TextAlignmentOptions.Left, Color.white);
            Label("SORTIE BRIEFING", new Rect(0.2f, 0.685f, 0.78f, 0.13f), 0.5f, TextAlignmentOptions.Right, new Color(0.55f, 0.9f, 0.68f));
            Row(0.580f, "AIRCRAFT", new[] { ("F-22A RAPTOR", "F22Inspired"), ("F/A-18-INSPIRED", "FA18Inspired") }, v => SortieSettings.AircraftId == v, v => { SortieSettings.AircraftId = v; Changed?.Invoke(); });
            if (SortieManager.AirportFlight != null)
                Row(0.462f, "BASE", new[] { ("MAIN BASE, ISLAND", WorldKind.CombatIsland), ("SECOND BASE, AIRPORT", WorldKind.Airport) }, v => SortieSettings.World == v, v => { SortieSettings.World = v; Changed?.Invoke(); });
            Row(0.344f, "MISSION", new[] { ("CANYON STRIKE", MissionKind.CanyonStrike), ("AIR SUPERIORITY", MissionKind.AirSuperiority), ("FREE FLIGHT", MissionKind.FreeFlight) }, v => SortieSettings.Mission == v, v => { SortieSettings.Mission = v; Changed?.Invoke(); });
            Row(0.226f, "WEATHER", new[] { ("CLEAR", WeatherKind.Clear), ("GOLDEN", WeatherKind.GoldenHour), ("OVERCAST", WeatherKind.Overcast), ("STORM", WeatherKind.Storm), ("SNOW", WeatherKind.Snow) }, v => SortieSettings.Weather == v, v => { SortieSettings.Weather = v; Changed?.Invoke(); });
            Row(0.108f, "TIME", new[] { ("DAY", false), ("NIGHT", true) }, v => SortieSettings.Night == v, v => { SortieSettings.Night = v; Changed?.Invoke(); });
            Row(-0.010f, "START", new[] { ("WALK TO HANGAR", StartMode.Hangar), ("COLD COCKPIT", StartMode.ColdStart), ("RUNWAY, HOT", StartMode.RunwayHot), ("AIRBORNE", StartMode.Airborne) }, v => SortieSettings.Start == v, v => { SortieSettings.Start = v; Changed?.Invoke(); });
            Row(-0.128f, "BUTTON HELP", new[] { ("SHOW AT MY HANDS", true), ("HIDE", false) }, v => ControlHints.Shown == v, v => { ControlHints.Shown = v; Changed?.Invoke(); });
            if (SortieSettings.GetFailure != null)
            {
                Row(-0.246f, "EMERGENCY", new[] { ("NONE", FailureKind.None), ("ENGINE", FailureKind.Engine), ("HYDRAULICS", FailureKind.Hydraulics), ("ELECTRICS", FailureKind.Electrical), ("CONTROLS", FailureKind.ControlJam) }, v => SortieSettings.GetFailure() == v, v => { SortieSettings.SetFailure(v); Changed?.Invoke(); });
                Row(-0.364f, "HOW BAD", new[] { ("LOW", FailureSeverity.Low), ("MEDIUM", FailureSeverity.Medium), ("HIGH", FailureSeverity.High) }, v => SortieSettings.GetSeverity() == v, v => { SortieSettings.SetSeverity(v); Changed?.Invoke(); });
            }
            detail = Label("", new Rect(-0.98f, -0.625f, 1.45f, 0.20f), 0.42f, TextAlignmentOptions.TopLeft, new Color(0.8f, 0.86f, 0.9f));
            debrief = Label(SortieSettings.Debrief, new Rect(-0.98f, -0.815f, 1.45f, 0.17f), 0.42f, TextAlignmentOptions.Left, new Color(1f, 0.82f, 0.4f));
            Add("FLY", new Rect(0.55f, -0.635f, 0.43f, 0.19f), 0.95f, () => false, () => FlyPressed?.Invoke(), true);
            if (SortieSettings.MainMenu != null) Add("MAIN MENU", new Rect(0.55f, -0.785f, 0.43f, 0.12f), 0.5f, () => false, () => SortieSettings.MainMenu(), false);
        }

        protected override void Refresh()
        {
            detail.text = (SortieSettings.GetFailure != null && SortieSettings.GetFailure() != FailureKind.None ? "30 seconds after take-off: " + FailureScenario.Describe(SortieSettings.GetFailure(), SortieSettings.GetSeverity()) + " " : "") + (SortieSettings.Start == StartMode.Hangar ? "On foot: left stick walks, trigger runs, A boards the jet you walk up to. " : "") + (SortieSettings.World == WorldKind.Airport && SortieManager.AirportFlight != null
                ? "Free flight from the airport. Above 500 m the 100 km terrain takes over. Golden hour or night gives dusk."
                : SortieSettings.Mission switch
            {
                MissionKind.CanyonStrike => "Join your wingman, fly the river canyon under the radar, destroy the lake site, beat the fighters, come home.",
                MissionKind.AirSuperiority => "Three waves of fighters over the island. They carry radar missiles from wave two: notch and chaff.",
                _ => "No enemies. The whole island is yours: canyon, coast, mountains, runway.",
            });
        }
    }
}
