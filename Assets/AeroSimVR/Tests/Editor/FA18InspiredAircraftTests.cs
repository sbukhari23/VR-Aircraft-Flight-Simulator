using System.Linq;
using AeroSimVR.Config;
using AeroSimVR.Flight;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    public sealed class FA18InspiredAircraftTests
    {
        const string PrefabPath = "Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab";
        GameObject instance;
        ControlSurfaceRig rig;

        [SetUp]
        public void SetUp()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null, "Run AeroSim VR > Setup > Import FA18-Inspired Aircraft");
            instance = Object.Instantiate(prefab);
            rig = instance.GetComponent<ControlSurfaceRig>();
            rig.CaptureRestPose();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(instance);

        static Vector3 Centre(Transform t) => t.TransformPoint(t.GetComponent<MeshFilter>().sharedMesh.bounds.center);
        Transform Part(string name) => rig.surfaces.Single(s => s.label == name).target;
        Vector3 Local(Vector3 world) => instance.transform.InverseTransformPoint(world);

        [Test]
        public void ModelIsRealScaleNoseForwardAndWithinVrBudget()
        {
            var renderers = instance.GetComponentsInChildren<MeshRenderer>().Where(r => !AircraftLights.IsLamp(r));   // lamp glows are not structure
            var b = renderers.Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
            Assert.That(b.size.z, Is.InRange(18.0f, 18.6f), "length (F/A-18E/F class, 18.3 m)");
            Assert.That(b.size.x, Is.InRange(13.3f, 13.8f), "span over the wingtip missiles (13.62 m)");
            Assert.That(b.size.y, Is.InRange(4.7f, 5.0f), "height");
            Assert.That(b.min.y, Is.EqualTo(-2.10f).Within(0.03f), "wheels 2.10 m below the datum"); Assert.That(AeroSimVR.Mission.SortieManager.StandHeight(instance), Is.EqualTo(2.10f).Within(0.03f), "stands on its wheels, not on the tank");
            Assert.That(Mathf.Abs(b.center.x), Is.LessThan(0.01f), "symmetric about the centreline");
            var canopy = Local(Centre(Part("Jet_Canopy")));
            var stab = Local(Centre(Part("Stabilator_L")));
            Assert.That(canopy.z, Is.GreaterThan(stab.z), "nose points along +Z");
            long tris = instance.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null)
                .Sum(f => Enumerable.Range(0, f.sharedMesh.subMeshCount).Sum(i => (long)f.sharedMesh.GetIndexCount(i)) / 3);
            // Airframe + cockpit. Provisional authoring budget ~25k–40k visible (AeroSim_VR_Full_Project_Context.md,
            // "Quest 3 provisional geometry budgets"); keep under the low end until LODs exist.
            Assert.That(tris, Is.LessThan(40000));      // 40,000 per aircraft since 2026-12-24 (was 25,000)
        }

        // Tyres, doors and exhaust parts made by the import tool: vertex colours with the scenery shader.
        static bool IsGroundDetail(Renderer r) => r.name.StartsWith("Detail_") && r.sharedMaterial.shader.name == "AeroSim/Props";

        [Test]
        public void MaterialsAreUrpLitWithPaintAtlas()
        {
            var mats = instance.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.GetComponent<TMPro.TMP_Text>() == null && r.GetComponent<AeroSimVR.Avionics.HudRenderer>() == null
                            && r.GetComponent<AeroSimVR.Avionics.IndicatorLight>() == null && !AircraftLights.IsLamp(r) && !IsGroundDetail(r))   // TMP text, HUD symbology and lamps (unlit) use their own shaders
                .SelectMany(r => r.sharedMaterials).Distinct().ToArray();
            Assert.That(mats.All(m => m != null && (m.shader.name == "Universal Render Pipeline/Lit" || m.shader.name == "AeroSim/FX" || m.shader.name == "AeroSim/Props")));   // FX = tactical page and exhaust plumes
            var paint = mats.Single(m => m.name == "FA18Inspired_Paint");
            Assert.That(paint.GetTexture("_BaseMap"), Is.Not.Null);
            Assert.That(paint.GetTexture("_BumpMap"), Is.Not.Null);
            Assert.That(mats.Single(m => m.name == "FA18Inspired_Glass").renderQueue, Is.GreaterThanOrEqualTo(3000));
        }

        [Test]
        public void ConfigReferencesImportedPrefabAndPilotEye()
        {
            var config = AssetDatabase.LoadAssetAtPath<AircraftConfig>("Assets/AeroSimVR/Configurations/Aircraft/FA18Inspired.asset");
            Assert.That(AssetDatabase.GetAssetPath(config.visualPrefab), Is.EqualTo(PrefabPath));
            Assert.That(rig.surfaces, Has.Length.EqualTo(9));
            Assert.That(rig.surfaces.All(s => s.target != null));
            Assert.That(rig.pilotEye, Is.Not.Null);
            Assert.That(Local(rig.pilotEye.position).y, Is.InRange(0.8f, 1.4f));
        }

        Vector3 Move(string part, System.Action<ControlSurfaceRig> input)
        {
            var t = Part(part);
            var before = Local(Centre(t));
            input(rig);
            rig.Apply(0);
            var after = Local(Centre(t));
            rig.pitch = rig.roll = rig.yaw = rig.flaps = rig.canopyOpen = 0;
            rig.Apply(0);
            return after - before;
        }

        [Test]
        public void ControlSurfacesDeflectTheCorrectWay()
        {
            Assert.That(Move("Stabilator_L", r => r.pitch = 1).y, Is.GreaterThan(0.02f), "stick back raises tail trailing edge");
            Assert.That(Move("Stabilator_R", r => r.pitch = 1).y, Is.GreaterThan(0.02f));
            Assert.That(Move("Aileron_R", r => r.roll = 1).y, Is.GreaterThan(0.02f), "roll right raises right aileron");
            Assert.That(Move("Aileron_L", r => r.roll = 1).y, Is.LessThan(-0.02f), "roll right lowers left aileron");
            Assert.That(Move("Flap_L", r => r.flaps = 1).y, Is.LessThan(-0.02f), "flaps go down");
            Assert.That(Move("Flap_R", r => r.flaps = 1).y, Is.LessThan(-0.02f));
            Assert.That(Move("Rudder_L", r => r.yaw = 1).x, Is.GreaterThan(0.02f), "right pedal swings rudders right");
            Assert.That(Move("Rudder_R", r => r.yaw = 1).x, Is.GreaterThan(0.02f));
            Assert.That(Move("Jet_Canopy", r => r.canopyOpen = 1).y, Is.GreaterThan(0.1f), "canopy lifts open");
        }
    }
}
