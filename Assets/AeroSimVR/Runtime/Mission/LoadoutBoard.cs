using System.Linq;
using AeroSimVR.Combat;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>Second board of the briefing: what hangs on each pair of stations of the chosen jet. Presets on top, then one row
    /// per pair; weight and totals below.</summary>
    public class LoadoutBoard : HandBoard
    {
        public GameObject aircraft;
        public System.Action Picked;
        /// <summary>Weapons of a jet without a choice; null = the set for the mission.</summary>
        public LoadoutPreset? usual;
        TextMeshPro total; string shown = "";
        /// <summary>How much higher the title stands, for a board with more rows.</summary>
        protected virtual float Up => 0f;
        protected virtual string Title => "LOADOUT";
        protected virtual void Extra() { }
        int[] Picks(StationPair[] stations) => SortieSettings.PicksFor(aircraft.name, stations, usual);
        protected override Vector2 Extents => new(0.98f, 0.62f);
        protected override void Submit() { }

        public void Show(GameObject prefab)
        {
            aircraft = prefab; if (shown == prefab.name) { Refresh(); return; }
            Clear(); Build(); Refresh();
        }

        protected override void Build()
        {
            if (aircraft == null) return;
            shown = aircraft.name; var stations = aircraft.GetComponent<WeaponSystem>().stations; string id = aircraft.name;
            Panel("Rule", new Rect(-0.92f, 0.415f + Up, 1.84f, 0.004f), 0.01f, new Color(0.45f, 0.9f, 0.6f, 0.9f), 1);
            Label(Title, new Rect(-0.92f, 0.43f + Up, 1.1f, 0.13f), 0.9f, TextAlignmentOptions.Left, Color.white);
            Label(Name(id), new Rect(0.2f, 0.43f + Up, 0.72f, 0.13f), 0.5f, TextAlignmentOptions.Right, new Color(0.55f, 0.9f, 0.68f));
            string mission = usual == null ? "FOR MISSION" : "USUAL";
            Line(0.325f, "SET", new[] { mission, "AIR", "STRIKE", "MIXED" },
                i => i == 0 ? !SortieSettings.HasLoadout(id) : SortieSettings.HasLoadout(id) && Picks(stations).SequenceEqual(LoadoutTotal.Preset(stations, (LoadoutPreset)(i - 1))),
                i => { SortieSettings.SetLoadout(id, i == 0 ? null : LoadoutTotal.Preset(stations, (LoadoutPreset)(i - 1))); Picked?.Invoke(); });
            for (int s = 0; s < stations.Length; s++)
            {
                int at = s;
                Line(0.175f - 0.125f * s, stations[s].name, stations[s].options.Select(o => o.name).ToArray(), i => Picks(stations)[at] == i,
                    i => { var p = Picks(stations); p[at] = i; SortieSettings.SetLoadout(id, p); Picked?.Invoke(); });
            }
            total = Label("", new Rect(-0.92f, -0.58f, 1.84f, 0.19f), 0.42f, TextAlignmentOptions.TopLeft, new Color(0.8f, 0.86f, 0.9f));
            Extra();
        }

        protected static string Name(string id) => id.StartsWith("F22") ? "F-22A RAPTOR" : "F/A-18-INSPIRED";

        protected void Line(float y, string title, string[] options, System.Func<int, bool> on, System.Action<int> set)
        {
            Label(title, new Rect(-0.92f, y - 0.05f, 0.34f, 0.10f), 0.42f, TextAlignmentOptions.Left, new Color(0.62f, 0.72f, 0.78f));
            float x0 = -0.57f, w = 1.49f / options.Length;
            for (int i = 0; i < options.Length; i++) { int k = i; Add(options[i], new Rect(x0 + i * w, y - 0.05f, w - 0.012f, 0.10f), options.Length > 6 ? 0.29f : options.Length > 5 ? 0.31f : options.Length > 4 ? 0.36f : 0.42f, () => on(k), () => set(k), false); }
        }

        protected override void Refresh()
        {
            if (total == null || aircraft == null) return;
            var w = aircraft.GetComponent<WeaponSystem>(); var t = LoadoutTotal.Of(w.stations, Picks(w.stations));
            string warn = usual != null ? "" : SortieSettings.Mission == MissionKind.CanyonStrike && t.strike + t.guided + t.small + t.bombs == 0 ? "\n<color=#ffb838>Nothing for ground targets: the canyon strike has five.</color>"
                : SortieSettings.Mission == MissionKind.AirSuperiority && t.heat + t.radar == 0 ? "\n<color=#ffb838>No air-to-air missiles, only the gun.</color>" : "";
            total.text = t + "\n" + $"GUN {w.gunRounds}   FLARES {w.flareCount}   CHAFF {w.chaffCount}   STORES {Mathf.RoundToInt(t.mass)} KG" + warn;
        }
    }
}
