using System;
using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>
    /// Stands next to the ladder of a jet that is parked at a hangar while its pilot is on foot (2026-12-27): another jet, other
    /// weapons, fuel and repairs. The caller puts a fresh jet, cold and dark, where the old one stood.
    /// </summary>
    public sealed class ServiceBoard : LoadoutBoard
    {
        GameObject[] fleet; Action<GameObject> serve; string present, state = "";
        protected override Vector2 Extents => new(0.98f, 0.80f);
        protected override float Up => 0.18f;
        protected override string Title => "HANGAR SERVICE";
        static Material panel;

        /// <summary>Null if the jet does not stand at a hangar. usual: the weapons of a jet without a choice; null = those for the mission.</summary>
        public static ServiceBoard Open(GameObject jet, GameObject[] fleet, Combat.LoadoutPreset? usual, XROrigin rig, Action<GameObject> serve)
        {
            if (jet == null || fleet == null || fleet.Length == 0 || !ServicePoint.Near(jet.transform.position) || !jet.TryGetComponent(out SessionControls s) || s.boardMaterial == null) return null;
            if (panel == null) { panel = new Material(s.boardMaterial) { name = "Service Board", renderQueue = 2950 }; panel.SetFloat("_ZT", 4f); }      // stands in the world: things in front of it hide it
            var g = new GameObject("Service Board"); g.SetActive(false);
            var b = g.AddComponent<ServiceBoard>(); b.fleet = fleet; b.serve = serve; b.usual = usual; b.present = jet.name; b.panelMaterial = panel; b.click = s.click;
            b.aircraft = fleet.FirstOrDefault(p => p != null && p.name == jet.name) ?? fleet[0];
            if (rig != null) { b.leftController = CockpitPilotRig.FindController(rig, Hand.Left); b.rightController = CockpitPilotRig.FindController(rig, Hand.Right); }
            if (jet.TryGetComponent(out FlightModel f) && f.config != null && f.config.fuelKg > 0f) b.state = $"FUEL {Mathf.RoundToInt(100f * f.FuelKg / f.config.fuelKg)} %   ";
            b.state += jet.TryGetComponent(out AircraftDamage d) && d.AnyDamage ? "<color=#ffb838>DAMAGED</color>" : "NO DAMAGE";
            HangarWalk.AtLadder(jet, 0f, out Vector3 pilot, out Quaternion facing); Quaternion heading = facing * Quaternion.Euler(0f, -90f, 0f);
            Vector3 at = jet.transform.position + heading * new Vector3(-2.9f, 0f, 6.3f); at.y = pilot.y + 1.4f;
            Vector3 away = at - pilot; away.y = 0f; g.transform.SetPositionAndRotation(at, Quaternion.LookRotation(away)); g.transform.localScale = Vector3.one * 0.9f;
            g.SetActive(true);
            return b;
        }

        protected override void Extra()
        {
            Line(0.475f, "JET", fleet.Select(p => Name(p.name)).ToArray(), i => fleet[i].name == aircraft.name, i => Show(fleet[i]));
            Label("NOW   " + state + "\nThe jet comes back fuelled, repaired and armed.", new Rect(-0.92f, -0.77f, 1.12f, 0.15f), 0.42f, TextAlignmentOptions.Left, new Color(0.8f, 0.86f, 0.9f));
            Add(aircraft.name == present ? "REARM + REPAIR" : "BRING THIS JET", new Rect(0.24f, -0.77f, 0.68f, 0.15f), 0.6f, () => false, () => serve?.Invoke(aircraft), true);
        }
    }
}
