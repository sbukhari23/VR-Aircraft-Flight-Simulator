using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using UnityEngine;

namespace AeroSimVR.Editor
{
    // Weapon stations and the arming panel (2026-12-25f).
    public static partial class FA18InspiredImport
    {
        static StationLoad Load(string name, Weapon a = Weapon.Gun, int countA = 0, Weapon b = Weapon.Gun, int countB = 0, string bomb = "") =>
            new() { name = name, a = a, countA = countA, b = b, countB = countB, bomb = bomb };

        /// <summary>What each pair of stations can carry: every place is chosen by itself, so any mix is possible (user, 2026-12-27).
        /// Counts are per side. The AGM-65 and MK-82 in the F-22A's bays are the user's wish; the real aircraft does not carry them.</summary>
        static StationPair[] Stations(bool internalBays)
        {
            StationLoad[] Pylon() => new[] { Load("AIM-120", Weapon.Radar, 1), Load("AIM-9X", Weapon.HeatSeeker, 1), Load("AGM-65", Weapon.Strike, 1), Load("GBU-38", Weapon.GuidedBomb, 1, bomb: "GBU-38"), Load("MK-82", Weapon.Bomb, 1), Load("EMPTY") };
            StationLoad[] Rail() => new[] { Load("AIM-9X", Weapon.HeatSeeker, 1), Load("EMPTY") };
            StationLoad[] Bay(int missiles) => new[]
            {
                Load(missiles > 1 ? missiles + " AIM-120" : "AIM-120", Weapon.Radar, missiles), Load(missiles > 1 ? missiles + " AIM-9X" : "AIM-9X", Weapon.HeatSeeker, missiles), Load("AGM-65", Weapon.Strike, 1),
                Load("GBU-32", Weapon.GuidedBomb, 1, bomb: "GBU-32"), Load("4 GBU-39", Weapon.SmallBomb, 4), Load("MK-82", Weapon.Bomb, 1), Load("EMPTY")
            };
            return internalBays
                ? new[]
                {
                    new StationPair { name = "SIDE BAYS", options = Rail(), preset = new[] { 0, 0, 0 } },
                    new StationPair { name = "MAIN BAY 1", options = Bay(1), preset = new[] { 0, 0, 0 } },
                    new StationPair { name = "MAIN BAY 2", options = Bay(2), preset = new[] { 0, 4, 4 } },
                }
                : new[]
                {
                    new StationPair { name = "WING TIPS", options = Rail(), preset = new[] { 0, 0, 0 } },
                    new StationPair { name = "OUTER WING", options = Pylon(), preset = new[] { 0, 0, 0 } },
                    new StationPair { name = "MID WING", options = Pylon(), preset = new[] { 0, 3, 0 } },
                    new StationPair { name = "INNER WING 1", options = Pylon(), preset = new[] { 0, 2, 2 } },
                    new StationPair { name = "INNER WING 2", options = Pylon(), preset = new[] { 0, 2, 3 } },
                };
        }

        static readonly (string left, string right)[][] StationStores =
        {
            new[] { ("TipL", "TipR") }, new[] { ("RadL1", "RadR1") }, new[] { ("RadL2", "RadR2") }, new[] { ("AgmL1", "AgmR1") }, new[] { ("AgmL2", "AgmR2") },
        };

        static void AddStations(GameObject root, WeaponSystem w)
        {
            var rt = root.transform;
            w.stations = Stations(spec.weaponBay); w.internalBay = spec.weaponBay; w.gunRounds = spec.weaponBay ? 480 : 578;
            w.weaponVisuals = new[] { null, GameContent.WeaponPrefab("AIM-9X"), GameContent.WeaponPrefab("AIM-120"), GameContent.WeaponPrefab("AGM-65"), GameContent.WeaponPrefab(spec.weaponBay ? "GBU-32" : "GBU-38"), GameContent.WeaponPrefab("MK-82"), GameContent.WeaponPrefab("GBU-39") };
            if (!spec.weaponBay)
                for (int i = 0; i < w.stations.Length; i++)
                {
                    // the stores of the model only mark the places: what hangs there is chosen in the briefing
                    Transform Place(string store)
                    {
                        var old = Find(rt, "Store_" + store); var at = PartCentre(old); var parent = old.parent;
                        var g = new GameObject("Station_" + store).transform; g.SetParent(parent, false); g.SetPositionAndRotation(at, rt.rotation);
                        Object.DestroyImmediate(old.gameObject); return g;
                    }
                    w.stations[i].left = StationStores[i].Select(s => Place(s.left)).ToArray(); w.stations[i].right = StationStores[i].Select(s => Place(s.right)).ToArray();
                }
            w.ApplyLoadout(LoadoutTotal.Preset(w.stations, LoadoutPreset.Mixed));
        }

        /// <summary>MASTER ARM switch with the A/A and A/G keys: under the up-front panel on the F/A-18, at the foot of the right panel
        /// on the F-22A. Made here, so the cockpit model stays as it is.</summary>
        static void AddArmPanel(GameObject root, WeaponSystem w)
        {
            var rt = root.transform; var ct = Find(rt, "BTN_Pause").parent; bool glass = spec.glassCockpit;
            var systems = root.GetComponent<AircraftSystems>();
            var face = Find(ct, glass ? "Face_RightWing" : "Face_Main"); var f = Panel(ct, rt, face.name, glass ? Vector3.back + Vector3.left * 0.5f : Vector3.back);
            Vector3 centre = rt.InverseTransformPoint(PartCentre(face)) + (glass ? f.V * -0.118f : f.V * 0.082f + f.U * 0.004f);
            var facing = Quaternion.LookRotation(f.V, f.N);
            Transform Piece(string name, Vector3 at, PropMesh m, Transform parent = null)
            {
                var g = new GameObject(name); g.transform.SetParent(parent != null ? parent : ct, false); g.transform.SetPositionAndRotation(rt.TransformPoint(at), rt.rotation * facing);
                g.AddComponent<MeshFilter>().sharedMesh = GameContent.SaveMesh(m.Build(name), spec.name + "_" + name + "_Mesh"); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = GameContent.PropMaterial();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return g.transform;
            }
            var yellow = new Color(.80f, .62f, .08f); var dark = new Color(.07f, .075f, .08f); var metal = new Color(.72f, .74f, .76f); var red = new Color(.75f, .08f, .05f);
            // switch on the left, keys on the right; on the narrow side panel the keys sit below the switch
            Vector3 lever = centre + (glass ? f.V * 0.024f : f.U * -0.042f), air = centre + (glass ? f.V * -0.026f - f.U * 0.019f : f.U * 0.012f), ground = centre + (glass ? f.V * -0.026f + f.U * 0.019f : f.U * 0.050f);
            var plate = new PropMesh(); plate.Box(Vector3.zero, new Vector3(0.026f, 0.0025f, 0.030f), yellow); Piece("ArmPlate", lever, plate);
            float tilt = ToggleRestDegrees * Mathf.Deg2Rad; Vector3 lean = new(0f, Mathf.Cos(tilt), -Mathf.Sin(tilt));
            var bat = new PropMesh(); bat.Rod(Vector3.zero, lean * 0.026f, 0.0032f, 6, metal); bat.at = Matrix4x4.TRS(lean * 0.024f, Quaternion.FromToRotation(Vector3.up, lean), Vector3.one); bat.Box(Vector3.zero, new Vector3(0.0095f, 0.011f, 0.0095f), red);
            var t = Piece("SW_MasterArm", lever + f.N * 0.002f, bat);
            var press = Child(t, "SW_MasterArm_Press", t.InverseTransformPoint(PartCentre(t)), Quaternion.identity);
            var sw = t.gameObject.AddComponent<CockpitToggleSwitch>(); sw.function = SwitchFunction.MasterArm; sw.lever = t; sw.axis = f.U; sw.positionValues = new[] { 0f, 2f * ToggleRestDegrees * SwingSign(t, rt, f.U, f.V) };
            sw.pressPoint = press; sw.pressRadius = 0.022f; sw.aircraftFrame = rt; sw.systems = systems;
            Text(ct, "Label_MasterArm", lever - f.V * (glass ? 0.028f : 0.030f) + f.N * 0.0035f, OnFace(f.N, f.V), K(0.040f), TMPro.TextAlignmentOptions.Center, new Color(1f, 0.8f, 0.2f), new Vector2(K(0.05f), K(0.014f)), "MASTER ARM");
            foreach (var (mode, at, label) in new[] { (MasterMode.Air, air, "A/A"), (MasterMode.Ground, ground, "A/G") })
            {
                var m = new PropMesh(); m.Box(Vector3.zero, new Vector3(0.028f, 0.007f, 0.022f), dark);
                var k = Piece(mode == MasterMode.Air ? "KEY_AirToAir" : "KEY_AirToGround", at, m); var key = k.gameObject.AddComponent<MasterModeKey>();
                key.mode = mode; key.weapons = w; key.cap = k; key.aircraftFrame = rt; key.systems = systems; key.pressRadius = 0.018f;
                key.label = Text(k, "Label", new Vector3(0f, 0.0076f, 0f), Quaternion.Inverse(facing) * OnFace(f.N, f.V), K(0.085f), TMPro.TextAlignmentOptions.Center, Color.gray, new Vector2(0.028f, 0.018f), label);
            }
        }
    }
}
