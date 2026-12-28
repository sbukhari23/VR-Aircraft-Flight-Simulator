using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace AeroSimVR.Editor
{
    /// <summary>Exterior and cockpit lights of both aircraft (2026-12-22e).</summary>
    public static partial class FA18InspiredImport
    {
        static readonly Color NavRed = new(1f, 0.12f, 0.08f), NavGreen = new(0.15f, 1f, 0.35f), LampWhite = new(1f, 0.95f, 0.85f), BeaconRed = new(1f, 0.10f, 0.05f);

        /// <summary>One lamp as a two-triangle glow (AeroSim/LightPoints), carried by a part so that it leaves with it.</summary>
        static Renderer Glow(Transform root, Transform part, string name, Vector3 at, GameContent.Lamp lamp)
        {
            var g = new GameObject(AircraftLights.LampPrefix + name); g.transform.SetPositionAndRotation(root.TransformPoint(at), root.rotation);
            // a wide faint glow all round: the pilot sees that the light is on although the lamp itself faces away from the cockpit
            var halo = lamp; halo.facing = Vector3.zero; halo.size = lamp.size * 2.6f; halo.colour = lamp.colour * 0.42f;
            g.AddComponent<MeshFilter>().sharedMesh = GameContent.LightMesh("Lamp_" + name.TrimEnd('L', 'R', '_'), lamp, halo);
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = GameContent.JetLightMaterial(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false;
            g.transform.SetParent(part != null ? part : root, true);
            return r;
        }

        /// <summary>Formation-light strip laid onto the skin: a ribbon whose corners are found by casting onto the part's mesh from the side.</summary>
        static Renderer Strip(Transform root, Transform part, string name, float side, Vector2 z, Vector2 y, float height)
        {
            var mf = part.GetComponent<MeshFilter>(); var v = mf.sharedMesh.vertices.Select(q => root.InverseTransformPoint(mf.transform.TransformPoint(q))).ToArray(); var t = mf.sharedMesh.triangles;
            var pts = new List<Vector3>(); const int n = 2;
            for (int i = 0; i <= n; i++)
                foreach (float up in new[] { -0.5f, 0.5f })
                {
                    float qz = Mathf.Lerp(z.x, z.y, i / (float)n), qy = Mathf.Lerp(y.x, y.y, i / (float)n) + up * height, best = float.NegativeInfinity;
                    for (int k = 0; k < t.Length; k += 3)      // outermost skin at (y, z): barycentric test in the side view
                    {
                        Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]]; float d = (b.y - c.y) * (a.z - c.z) + (c.z - b.z) * (a.y - c.y); if (Mathf.Abs(d) < 1e-9f) continue;
                        float u = ((b.y - c.y) * (qz - c.z) + (c.z - b.z) * (qy - c.y)) / d, w = ((c.y - a.y) * (qz - c.z) + (a.z - c.z) * (qy - c.y)) / d;
                        if (u >= -1e-4f && w >= -1e-4f && u + w <= 1.0001f) best = Mathf.Max(best, side * (u * a.x + w * b.x + (1 - u - w) * c.x));
                    }
                    if (float.IsNegativeInfinity(best)) { Debug.LogWarning($"[AeroSim] {spec.name}: formation strip {name} misses the skin"); return null; }
                    pts.Add(new Vector3(side * (best + 0.024f), qy, qz));
                }
            var tri = new List<int>(); for (int i = 0; i < n; i++) { int a = i * 2; tri.AddRange(side > 0 ? new[] { a, a + 1, a + 3, a, a + 3, a + 2 } : new[] { a, a + 3, a + 1, a, a + 2, a + 3 }); }
            var m = new Mesh { name = name }; m.SetVertices(pts); m.SetColors(Enumerable.Repeat(Color.white, pts.Count).ToList()); m.SetUVs(0, new List<Vector2>(new Vector2[pts.Count])); m.SetTriangles(tri, 0); m.RecalculateBounds();
            var g = new GameObject(AircraftLights.LampPrefix + name); g.transform.SetPositionAndRotation(root.position, root.rotation); g.AddComponent<MeshFilter>().sharedMesh = GameContent.SaveMesh(m, spec.name + "_" + name);
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = GameContent.FormationMaterial(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false;
            g.transform.SetParent(part, true);
            return r;
        }

        static void AddLights(GameObject root)
        {
            var rt = root.transform; Transform body = Find(rt, "Jet_Fuselage"), gear = Find(rt, "Gear_Nose");
            Vector3 left = Vector3.left; var list = new List<Renderer>();
            foreach (var (tag, s) in new[] { ("L", -1f), ("R", 1f) })
            {
                Transform outer = Find(rt, "WingTip_" + tag), fin = Find(rt, "Jet_Fin_" + tag);
                Vector3 tip = spec.navTip, tail = spec.tailLight; tip.x *= s; tail.x *= s;
                list.Add(Glow(rt, outer, "Nav" + (s < 0 ? "Red" : "Green") + "_" + tag, tip, new GameContent.Lamp { colour = s < 0 ? NavRed : NavGreen, size = 0.30f, facing = new Vector3(s, 0f, 0.55f).normalized }));
                list.Add(Glow(rt, fin, "TailWhite_" + tag, tail, new GameContent.Lamp { colour = LampWhite, size = 0.24f, facing = Vector3.back }));
                list.Add(Strip(rt, spec.formationNose == "" ? body : Find(rt, spec.formationNose), "FormationNose_" + tag, s, spec.formNoseZ, spec.formNoseY, 0.07f));
                list.Add(Strip(rt, fin, "FormationFin_" + tag, s, spec.formFinZ, spec.formFinY, 0.09f));
            }
            list.Add(Glow(rt, body, "Beacon_Top", spec.beaconTop, new GameContent.Lamp { colour = BeaconRed, size = 0.50f, facing = Vector3.up, period = 1.2f, lit = 0.14f }));
            list.Add(Glow(rt, body, "Beacon_Belly", spec.beaconBelly, new GameContent.Lamp { colour = BeaconRed, size = 0.50f, facing = Vector3.down, period = 1.2f, lit = 0.14f, phase = 0.5f }));

            float noseZ = -spec.noseAxle.x, stand = AeroSimVR.Mission.SortieManager.StandHeight(root);
            var lights = root.AddComponent<AircraftLights>(); lights.systems = root.GetComponent<AircraftSystems>();
            lights.exterior = list.Where(r => r != null).ToArray();
            lights.landingGlare = Glow(rt, gear, "LandingGlare", new Vector3(0f, 0.9f - stand, noseZ + 0.16f), new GameContent.Lamp { colour = LampWhite, size = 0.55f, facing = Vector3.forward });
            var holder = Child(rt, "Lights", Vector3.zero, Quaternion.identity);
            var lampAt = Child(holder, "LandingLamp", new Vector3(0f, 1.15f - stand, noseZ + 1.6f), Quaternion.Euler(4f, 0f, 0f));
            var lamp = lampAt.gameObject.AddComponent<SceneLamp>(); lamp.colour = LampWhite; lamp.intensity = 11f; lamp.range = 520f; lamp.outerAngle = 21f; lamp.innerAngle = 3f; lamp.priority = 10; lamp.enabled = false;
            var beam = lampAt.gameObject.AddComponent<Light>(); beam.type = LightType.Spot; beam.color = LampWhite; beam.intensity = 260f; beam.range = 220f; beam.spotAngle = 42f; beam.innerSpotAngle = 8f; beam.shadows = LightShadows.None; beam.enabled = false;
            lights.landingLamp = lamp; lights.landingBeam = beam;
            Vector3 eye = rt.InverseTransformPoint(Find(rt, "PilotEye").position);
            var f = Child(holder, "CockpitFlood", eye + new Vector3(0f, -0.06f, 0.16f), Quaternion.identity).gameObject.AddComponent<Light>();
            f.type = LightType.Point; f.color = new Color(0.62f, 1f, 0.80f); f.range = 1.5f; f.shadows = LightShadows.None; f.enabled = false;
            lights.flood = f;
            lights.screens = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.sharedMaterials.Any(m => m != null && m.name.StartsWith(AircraftLights.ScreenMaterial))).ToArray();
            lights.legends = root.GetComponentsInChildren<TMPro.TMP_Text>(true).Where(t => t.name.StartsWith("Label_")).ToArray();
        }
    }
}
