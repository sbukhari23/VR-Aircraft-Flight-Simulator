using System.Collections.Generic;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.World;
using UnityEngine;

namespace AeroSimVR.Mission
{
    public enum MissionKind { FreeFlight, CanyonStrike, AirSuperiority }
    /// <summary>The main base on our combat island, or the second base: the team's airport with the large terrain around it.</summary>
    public enum WorldKind { CombatIsland, Airport }
    public enum StartMode { ColdStart, RunwayHot, Airborne, Hangar }

    /// <summary>What the pilot picked in the sortie menu. Static, so it survives the scene reload after a sortie.</summary>
    public static class SortieSettings
    {
        /// <summary>Aircraft id = prefab name ("FA18Inspired", "F22Inspired").</summary>
        public static string AircraftId = "F22Inspired";
        public static WorldKind World = WorldKind.CombatIsland;
        public static MissionKind Mission = MissionKind.CanyonStrike;
        public static WeatherKind Weather = WeatherKind.Clear;
        /// <summary>Night flying; combines with every weather.</summary>
        public static bool Night;
        public static StartMode Start = StartMode.Hangar;
        /// <summary>The failure to practise. It lives in the group's session data, which these two reach (set by AirportSortie; null = no choice in the menu).</summary>
        public static System.Func<FailureKind> GetFailure; public static System.Action<FailureKind> SetFailure;
        public static System.Func<FailureSeverity> GetSeverity; public static System.Action<FailureSeverity> SetSeverity;
        /// <summary>Goes to the main menu; null = no such button.</summary>
        public static System.Action MainMenu;
        /// <summary>Result text of the last sortie, shown on the menu.</summary>
        public static string Debrief = "";

        // ---- weapons per aircraft; none chosen = the set that suits the mission. Kept on the device, for missions and flights from the main menu.
        const string Key = "AeroSim.Loadout."; static readonly HashSet<string> read = new();
        static void Read(string id)
        {
            if (!Application.isPlaying || !read.Add(id) || loadouts.ContainsKey(id)) return;
            var parts = PlayerPrefs.GetString(Key + id, "").Split(','); var p = new int[parts.Length];
            for (int i = 0; i < p.Length; i++) if (!int.TryParse(parts[i], out p[i])) return;
            loadouts[id] = p;
        }
        static readonly Dictionary<string, int[]> loadouts = new();
        public static bool HasLoadout(string id) { Read(id); return loadouts.ContainsKey(id); }
        public static void SetLoadout(string id, int[] picks)
        {
            read.Add(id); if (picks == null) loadouts.Remove(id); else loadouts[id] = (int[])picks.Clone();
            if (!Application.isPlaying) return;
            if (picks == null) PlayerPrefs.DeleteKey(Key + id); else PlayerPrefs.SetString(Key + id, string.Join(",", picks));
            PlayerPrefs.Save();
        }
        /// <summary>usual: the set for a jet without a choice; null = the one that suits the mission.</summary>
        public static int[] PicksFor(string id, StationPair[] stations, LoadoutPreset? usual = null)
        {
            Read(id);
            if (loadouts.TryGetValue(id, out var p) && p.Length == stations.Length)
            {
                p = (int[])p.Clone(); for (int i = 0; i < p.Length; i++) p[i] = Mathf.Clamp(p[i], 0, Mathf.Max(0, stations[i].options.Length - 1));
                return p;
            }
            return LoadoutTotal.Preset(stations, usual ?? (World == WorldKind.Airport || Mission == MissionKind.FreeFlight ? LoadoutPreset.Mixed : Mission == MissionKind.CanyonStrike ? LoadoutPreset.Strike : LoadoutPreset.Air));
        }
        /// <summary>Arms a jet with what was picked in the briefing (named like its prefab).</summary>
        public static void Arm(GameObject jet, string id, LoadoutPreset? usual = null) { if (jet.TryGetComponent(out WeaponSystem w) && w.stations.Length > 0) w.ApplyLoadout(PicksFor(id, w.stations, usual)); }
    }
}
