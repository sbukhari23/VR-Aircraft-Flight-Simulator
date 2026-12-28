using System;
using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTests
{
    /// <summary>
    /// Checks the saved Airport scene: solid flat pavement on the Ground layer, and the parked jet settling on its
    /// wheels, taxiing to the runway and taking off. Runs in a preview scene, so the open scene is not touched.
    /// </summary>
    public class AirportLayoutTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Airport.unity";
        const float Dt = 0.02f, RunwayX = 300f, RunwayLength = 3200f, TaxiZ = 60f;

        Scene scene;
        PhysicsScene physics;
        SimulationMode previousMode;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            physics = scene.GetPhysicsScene();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(scene);
            Physics.simulationMode = previousMode;
        }

        GameObject Find(string path)
        {
            string[] parts = path.Split(new[] { '/' }, 2);
            GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
            if (root == null || parts.Length == 1) return root;
            Transform child = root.transform.Find(parts[1]);
            return child != null ? child.gameObject : null;
        }

        /// <summary>Name of the ground piece under a point ("" if none).</summary>
        string Surface(float x, float z, out float height)
        {
            bool hit = physics.Raycast(new Vector3(x, 50f, z), Vector3.down, out RaycastHit h, 100f, LayerMask.GetMask("Ground"));
            height = hit ? h.point.y : float.NaN;
            return hit ? h.collider.name : "";
        }

        void AssertPaved(float x, float z, string expected)
        {
            Assert.That(Surface(x, z, out float y), Is.EqualTo(expected), $"surface at ({x}, {z})");
            Assert.That(y, Is.EqualTo(0f).Within(0.001f), $"height at ({x}, {z})");
        }

        [Test]
        public void PavementIsFlatSolidAndOnGroundLayer()
        {
            Assert.That(LayerMask.NameToLayer("Ground"), Is.GreaterThanOrEqualTo(6), "Ground layer exists");
            Assert.That(Find("Walkthrough/Apron_Placeholder"), Is.Null, "placeholder apron removed");

            for (int deg = 0; deg < 360; deg += 15)   // walkable circle around the jet
                for (float r = 0f; r <= 30f; r += 5f)
                    AssertPaved(r * Mathf.Cos(deg * Mathf.Deg2Rad), r * Mathf.Sin(deg * Mathf.Deg2Rad), "Apron");

            for (float z = 1f; z < RunwayLength; z += 25f)
                foreach (float x in new[] { -22f, 0f, 22f })
                    AssertPaved(RunwayX + x, z, "Runway");

            for (float x = 121f; x < RunwayX - 23f; x += 5f) AssertPaved(x, TaxiZ, "Taxiway_A");
            Assert.That(Surface(-5000f, 9000f, out _), Is.EqualTo("Grass"), "ground continues beyond the airport");
        }

        /// <summary>Colliders of the airport's props (everything that is not ground).</summary>
        Collider[] Obstacles()
        {
            GameObject dressing = Find("Environment_Airport/Dressing");
            Assert.That(dressing, Is.Not.Null, "airport is dressed");
            return dressing.GetComponentsInChildren<Collider>();
        }

        [Test]
        public void PropsKeepClearOfJetTaxiRouteAndRunway()
        {
            // Bounds are recomputed from the boxes: Collider.bounds is not reliable in a preview scene.
            foreach (Collider c in Obstacles())
            {
                var box = (BoxCollider)c;
                var b = new Bounds(c.transform.TransformPoint(box.center), Vector3.zero);
                for (int i = 0; i < 8; i++)
                    b.Encapsulate(c.transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f,
                        new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
                string name = c.name;

                Vector3 nearest = b.ClosestPoint(new Vector3(0f, b.center.y, 0f));
                Assert.That(new Vector2(nearest.x, nearest.z).magnitude, Is.GreaterThan(30f), name + " is outside the teleport area");

                bool Overlaps(float x0, float x1, float z0, float z1) => b.max.x > x0 && b.min.x < x1 && b.max.z > z0 && b.min.z < z1;
                Assert.That(Overlaps(-15f, 15f, 0f, 75f), Is.False, name + " is clear of the lead-out line");
                Assert.That(Overlaps(-15f, RunwayX, TaxiZ - 25f, TaxiZ + 25f), Is.False, name + " is clear of taxiway A");
                Assert.That(Overlaps(145f, 195f, TaxiZ, RunwayLength), Is.False, name + " is clear of the parallel taxiway");
                Assert.That(Overlaps(RunwayX - 75f, RunwayX + 75f, -1000f, RunwayLength + 1000f), Is.False, name + " is clear of the runway and approaches");
                // Fly-by path: 40 m up, 60 m beside the runway (or beside x = 0, as in the flight-test scene).
                if (b.max.y > 25f)
                    Assert.That(Overlaps(20f, 100f, -5000f, 5000f) || Overlaps(200f, 400f, -5000f, 5000f), Is.False, name + " is clear of the fly-by path");
            }
        }

        [Test]
        public void BoardingStandReachesCockpitWithoutBlockingTheJet()
        {
            GameObject stand = Find("Environment_Airport/Dressing/BoardingStand");
            Assert.That(stand, Is.Not.Null, "boarding stand exists");
            Assert.That(Vector3.Distance(stand.transform.position, new Vector3(-1.5f, 0f, 4.1f)), Is.LessThan(0.5f), "on the left of the cockpit");
            Assert.That(stand.GetComponentsInChildren<Collider>(), Is.Empty, "not solid: the wing passes over it when taxiing");
        }

        /// <summary>Every pad of the walk-around can be reached from the one before with an easy throw of the teleport arc.</summary>
        [Test]
        public void WalkAroundPadsAreWithinReach()
        {
            Transform Pad(string n) => Find("Walkthrough/" + n).transform;
            var tour = new[] { "View_Front", "View_Left", "View_Rear", "View_Right", "Board_Stand" }.Select(Pad).ToArray();
            var board = tour[4].GetComponents<MonoBehaviour>().First(b => b.GetType().Name == "BoardingPad");
            float v = new SerializedObject(board).FindProperty("beamVelocity").floatValue;
            for (int i = 1; i < tour.Length; i++)
            {
                float far = Vector3.Distance(tour[i - 1].position, tour[i].position);
                Assert.That(far, Is.LessThan(v * v / 9.8f * 0.7f), tour[i].name + " with room to spare");      // 45 degrees reaches v*v/g
            }
            foreach (var pad in tour) Assert.That(Mathf.Abs(pad.position.x) > 8f || Mathf.Abs(pad.position.z) > 12f || pad == tour[4], Is.True, pad.name + " is clear of the jet");
        }

        /// <summary>Green for whoever lands, red for whoever reaches the end, amber edge lights before it; from either side.</summary>
        [Test]
        public void RunwayLampsShowTheRightColourToEachSide()
        {
            var lamps = Find("Environment_Airport/Dressing/Lights/Light Points");
            Assert.That(lamps, Is.Not.Null, "lamps");
            Mesh m = lamps.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] at = m.vertices, facing = m.normals; Color[] colour = m.colors;
            bool Is_(Color c, float r, float g, float b) => Mathf.Abs(c.r - r) + Mathf.Abs(c.g - g) + Mathf.Abs(c.b - b) < 0.1f;
            int green = 0, red = 0, amber = 0;
            for (int i = 0; i < at.Length; i += 4)
            {
                float z = at[i].z, side = Mathf.Abs(at[i].x - RunwayX); bool south = z < RunwayLength / 2f; Vector3 outward = south ? Vector3.back : Vector3.forward;
                if (z < -3f || z > RunwayLength + 3f || side > 24.1f || Mathf.Abs(Mathf.Abs(z - RunwayLength / 2f) - RunwayLength / 2f) > 3f && side < 23f) continue;      // ends and edges only
                if (Is_(colour[i], 0.05f, 1f, 0.32f)) { green++; Assert.That(Vector3.Dot(facing[i], outward), Is.GreaterThan(0.9f), "green faces the approach"); }
                else if (Is_(colour[i], 1f, 0.1f, 0.06f)) { red++; Assert.That(Vector3.Dot(facing[i], outward), Is.LessThan(-0.9f), "red faces the runway"); }
                else if (Is_(colour[i], 1f, 0.68f, 0.12f) && side > 23f) { amber++; Assert.That(Vector3.Dot(facing[i], outward), Is.LessThan(-0.9f), "amber warns whoever runs toward this end"); Assert.That(south ? z : RunwayLength - z, Is.LessThan(610f)); }
            }
            Assert.That(new[] { green, red }, Is.EqualTo(new[] { 62, 32 })); Assert.That(amber, Is.GreaterThan(30));
        }

        [Test]
        public void JetSettlesTaxisAndTakesOff()
        {
            // The jet lives in the Cockpit scene (see CockpitSceneTests); put one at the same parking spot here.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab");
            var jet = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            jet.transform.position = new Vector3(0f, 2.11f, 0f);
            foreach (var input in jet.GetComponentsInChildren<ControllerFlightInput>()) input.enabled = false;
            var sys = jet.GetComponent<AircraftSystems>();
            var flight = jet.GetComponent<FlightModel>();
            var cmd = jet.GetComponent<AircraftCommandBuffer>();
            var damage = jet.GetComponent<AircraftDamage>();
            Transform t = jet.transform;
            flight.Initialise();
            Physics.SyncTransforms();
            Vector3 parked = t.position;

            // Returns false if the condition was not reached in time.
            bool Run(float seconds, Action each = null, Func<bool> until = null)
            {
                for (float time = 0f; time < seconds; time += Dt)
                {
                    each?.Invoke();
                    sys.Step(Dt); flight.Step(Dt); physics.Simulate(Dt); damage.Step(Dt);
                    if (until != null && until()) return true;
                }
                return until == null;
            }

            // Parked, cold: rests on its wheels where it was placed.
            Run(5f);
            Assert.That(flight.State.onGround, "wheels on the apron");
            Assert.That(Vector3.Distance(t.position, parked), Is.LessThan(0.3f), "does not fall or roll");
            Assert.That(Vector3.Angle(t.up, Vector3.up), Is.LessThan(5f), "sits level");

            // BATT, APU, ENG 1/2, APU off, brake off, nose-wheel steering on.
            sys.SetSwitch(SwitchFunction.Battery, 1);
            sys.SetSwitch(SwitchFunction.APU, 1);
            Run(10f);
            Assert.That(sys.SetSwitch(SwitchFunction.Engine1, 1) && sys.SetSwitch(SwitchFunction.Engine2, 1), "engine start accepted");
            Run(20f);
            sys.SetSwitch(SwitchFunction.APU, 0);
            sys.SetSwitch(SwitchFunction.ParkingBrake, 0);
            sys.SetSwitch(SwitchFunction.NoseWheelSteering, 1);

            // Taxi: follow the painted line, steering at a point ahead, and never leave the pavement.
            Vector2[] line = { new Vector2(0f, TaxiZ), new Vector2(RunwayX, TaxiZ), new Vector2(RunwayX, 250f) };
            int leg = 0;
            string strayed = null;
            bool linedUp = Run(240f, () =>
            {
                Vector2 pos = new Vector2(t.position.x, t.position.z);
                float distance = Vector2.Distance(pos, line[leg]);
                if (leg < line.Length - 1 && distance < 11f) distance = Vector2.Distance(pos, line[++leg]);
                Vector2 to = line[leg] - pos;
                if (leg > 0)   // aim along the leg so the jet returns to the line
                {
                    Vector2 dir = (line[leg] - line[leg - 1]).normalized;
                    to = line[leg - 1] + dir * (Vector2.Dot(pos - line[leg - 1], dir) + 18f) - pos;
                }
                float error = Mathf.DeltaAngle(flight.State.headingDegrees, Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg);
                bool slow = Mathf.Abs(error) > 8f || (leg < line.Length - 1 && distance < 45f);
                float speedError = (slow ? 4f : 10f) - flight.State.groundSpeed;
                cmd.yaw = Mathf.Clamp(error * 0.04f, -1f, 1f);
                cmd.Throttle = Mathf.Clamp(speedError * 0.12f, 0f, 0.5f);
                cmd.brake = Mathf.Clamp01(-speedError * 0.3f);
                if (strayed == null && Surface(pos.x, pos.y, out _) == "Grass") strayed = pos.ToString();
            }, () => leg == 2 && t.position.z > 130f && Mathf.Abs(t.position.x - RunwayX) < 3f
                     && Mathf.Abs(Mathf.DeltaAngle(flight.State.headingDegrees, 0f)) < 2f);
            Assert.That(strayed, Is.Null, "stays on the pavement while taxiing");
            Assert.That(linedUp, $"lines up on the runway (stopped at {t.position}, heading {flight.State.headingDegrees:0})");

            // Take-off: half flaps, 90 % throttle, rotate at 72 m/s.
            sys.SetSwitch(SwitchFunction.Flaps, 1);
            cmd.Throttle = 0.9f; cmd.brake = 0f;
            float startZ = t.position.z;
            bool airborne = Run(60f, () =>
            {
                var s = flight.State;
                if (s.onGround)
                    cmd.yaw = Mathf.Clamp(Mathf.DeltaAngle(s.headingDegrees, (RunwayX - t.position.x) * 0.5f) * 0.04f, -0.5f, 0.5f);
                else cmd.yaw = 0f;
                cmd.pitch = s.airspeed > 72f && s.pitchDegrees < 10f ? 0.5f : s.pitchDegrees > 14f ? -0.2f : 0f;
            }, () => !flight.State.onGround && flight.State.altitude > 10f);

            string where = $"from z={startZ:0} to x={t.position.x:0}, z={t.position.z:0}, {flight.State.airspeed:0} m/s";
            TestContext.WriteLine("Take-off " + where);
            Debug.Log("[Airport] Test take-off " + where);
            Assert.That(airborne, "takes off, " + where);
            Assert.That(t.position.z, Is.LessThan(RunwayLength), "airborne before the runway ends");
            Assert.That(Mathf.Abs(t.position.x - RunwayX), Is.LessThan(22.5f), "stays over the runway");
            Assert.That(damage.AnyDamage || damage.Crashed, Is.False, "no damage");
        }
    }
}
