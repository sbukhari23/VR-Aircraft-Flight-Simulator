using AeroSimVR.EditorTools;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>
    /// End-to-end sortie through the cockpit systems: cold-and-dark start, taxi out, take-off, gear and flaps up,
    /// climb, level off, a 60°-bank 180° turn, return to the runway heading, configure (gear down, full flaps,
    /// approach mode), descend on a glide path, flare, touchdown and braking to a stop. A simple "pilot" flies it
    /// through the same command buffer as the stick and throttle.
    /// </summary>
    public class FullFlightTests
    {
        const float Dt = 0.02f;

        [Test]
        public void ColdStartTakeOffCircuitAndLanding()
        {
            var prev = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var scene = EditorSceneManager.NewPreviewScene();
            var physics = scene.GetPhysicsScene();
            GameObject jet = null;
            var log = new System.Text.StringBuilder();
            try
            {
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(ground, scene);
                ground.transform.position = new Vector3(0, -0.5f, 0);
                ground.transform.localScale = new Vector3(60000, 1, 60000);
                jet = (GameObject)PrefabUtility.InstantiatePrefab(AeroSimJetTools.FindJetPrefab(), scene);
                foreach (var i in jet.GetComponentsInChildren<ControllerFlightInput>()) i.enabled = false;
                jet.transform.position = new Vector3(0, AeroSimJetTools.WheelClearance(jet), -20000);
                var sys = jet.GetComponent<AircraftSystems>();
                var f = jet.GetComponent<FlightModel>();
                var cmd = jet.GetComponent<AircraftCommandBuffer>();
                var dmg = jet.GetComponent<AircraftDamage>();
                f.Initialise();
                Physics.SyncTransforms();

                float time = 0f, maxG = 1f, minG = 1f;
                void Run(float seconds, System.Action each = null)
                {
                    for (float t = 0; t < seconds; t += Dt)
                    {
                        each?.Invoke();
                        sys.Step(Dt); f.Step(Dt); physics.Simulate(Dt); dmg.Step(Dt); time += Dt;
                        if (!f.State.onGround) { maxG = Mathf.Max(maxG, f.State.loadFactor); minG = Mathf.Min(minG, f.State.loadFactor); }
                    }
                }
                string S()
                {
                    var s = f.State;
                    return $"t={time:0} alt={s.altitude:0} V={s.airspeed:0} vs={s.verticalSpeed:0.0} pitch={s.pitchDegrees:0.0} " +
                           $"roll={s.rollDegrees:0} hdg={s.headingDegrees:0} aoa={s.angleOfAttack:0.0} gnd={s.onGround} " +
                           $"gear={sys.GearPosition:0.0} flaps={s.flaps:0.00} x={jet.transform.position.x:0} z={jet.transform.position.z:0}";
                }
                float AltHold(float target) =>
                    Mathf.Clamp(((target - f.State.altitude) * 0.05f - f.State.verticalSpeed) * 0.05f, -0.5f, 0.5f);
                float RollTo(float bank) => Mathf.Clamp((bank - f.State.rollDegrees) * 0.03f, -1f, 1f);
                float HeadingBank(float heading, float maxBank) =>
                    Mathf.Clamp(Mathf.DeltaAngle(f.State.headingDegrees, heading) * 1.5f, -maxBank, maxBank);

                // 1. Cold start.
                Assert.That(f.engines[0].State, Is.EqualTo(EngineState.Off), "cold and dark");
                sys.SetSwitch(SwitchFunction.Battery, 1);
                sys.SetSwitch(SwitchFunction.APU, 1);
                Run(10f);
                Assert.That(sys.SetSwitch(SwitchFunction.Engine1, 1) && sys.SetSwitch(SwitchFunction.Engine2, 1), "engine switches accepted on APU bleed");
                Run(20f);
                sys.SetSwitch(SwitchFunction.APU, 0);
                Run(6f);
                Assert.That(f.engines[0].State == EngineState.Running && f.engines[1].State == EngineState.Running, "both engines running");
                Assert.That(sys.Apu, Is.EqualTo(ApuState.Off));

                // 2. Take-off: brake off, NWS, half flaps, 90 % power, rotate at 72 m/s; gear up at 30 m, flaps up at 150 m.
                sys.SetSwitch(SwitchFunction.ParkingBrake, 0);
                sys.SetSwitch(SwitchFunction.NoseWheelSteering, 1);
                sys.SetSwitch(SwitchFunction.Flaps, 1);
                cmd.Throttle = 0.9f; cmd.brake = 0f;
                float z0 = jet.transform.position.z, liftoff = -1f;
                Run(40f, () =>
                {
                    var s = f.State;
                    cmd.pitch = s.airspeed > 72f && s.pitchDegrees < 10f ? 0.5f : s.pitchDegrees > 14f ? -0.2f : 0f;
                    if (liftoff < 0f && !s.onGround && s.altitude > 3f) liftoff = jet.transform.position.z - z0;
                    if (!s.onGround && s.altitude > 30f && sys.GearDown) sys.SetSwitch(SwitchFunction.Gear, 0);
                    if (s.altitude > 150f && sys.Get(SwitchFunction.Flaps) != 0) sys.SetSwitch(SwitchFunction.Flaps, 0);
                });
                log.AppendLine($"lift-off {liftoff:0} m; " + S());
                Assert.That(liftoff, Is.InRange(1f, 2500f), "lifts off within the runway");
                Assert.That(sys.GearPosition, Is.EqualTo(0f), "gear retracted");
                Assert.That(f.State.flaps, Is.LessThan(0.05f), "flaps up");

                // 3. Level off at 1,000 m, 200 m/s.
                Run(40f, () =>
                {
                    cmd.pitch = AltHold(1000f); cmd.roll = RollTo(HeadingBank(0f, 20f));
                    cmd.Throttle = Mathf.Clamp(0.6f + (200f - f.State.airspeed) * 0.02f, 0.2f, 0.95f);
                });
                log.AppendLine("level " + S());
                Assert.That(f.State.altitude, Is.InRange(900f, 1100f), "holds 1,000 m");

                // 4. 180° turn left at 60° bank.
                float turned = 0f, lastHeading = f.State.headingDegrees;
                Run(60f, () =>
                {
                    var s = f.State;
                    turned += Mathf.DeltaAngle(lastHeading, s.headingDegrees); lastHeading = s.headingDegrees;
                    float bank = turned > -170f ? -60f : HeadingBank(180f, 30f);
                    cmd.roll = RollTo(bank);
                    cmd.pitch = Mathf.Clamp(AltHold(1000f) + (Mathf.Abs(s.rollDegrees) > 30f ? 0.3f : 0f), -0.5f, 0.8f);
                    cmd.Throttle = Mathf.Clamp(0.75f + (200f - s.airspeed) * 0.03f, 0.2f, 1f);
                });
                log.AppendLine($"turned {turned:0}; " + S());
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(f.State.headingDegrees, 180f)), Is.LessThan(15f), "completes the 180° turn");
                Assert.That(maxG, Is.InRange(1.6f, 8f), "the turn pulls g inside the FCS limit");

                // 5. Turn back onto the runway heading, slowing to 150 m/s at 600 m.
                Run(70f, () =>
                {
                    var s = f.State;
                    cmd.roll = RollTo(HeadingBank(0f, 60f));
                    cmd.pitch = Mathf.Clamp(AltHold(600f) + (Mathf.Abs(s.rollDegrees) > 30f ? 0.3f : 0f), -0.5f, 0.8f);
                    cmd.Throttle = Mathf.Clamp(0.45f + (150f - s.airspeed) * 0.03f, 0.05f, 1f);
                });
                log.AppendLine("inbound " + S());
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(f.State.headingDegrees, 0f)), Is.LessThan(10f), "back on the runway heading");

                // 6. Configure: gear down, full flaps below 125 m/s (approach mode), 600 m.
                sys.SetSwitch(SwitchFunction.Gear, 1);
                // No speed brake: at idle with the gear down it takes about a minute to slow from 160 to 125 m/s.
                Run(90f, () =>
                {
                    var s = f.State;
                    cmd.Throttle = Mathf.Clamp(0.3f + (85f - s.airspeed) * 0.03f, 0f, 1f);
                    cmd.pitch = AltHold(600f); cmd.roll = RollTo(HeadingBank(0f, 20f));
                    if (s.airspeed < 125f && sys.Get(SwitchFunction.Flaps) < 2) sys.SetSwitch(SwitchFunction.Flaps, 2);
                });
                log.AppendLine("configured " + S());
                Assert.That(sys.GearDownAndLocked, "gear down and locked");
                log.AppendLine("flap switch " + sys.Get(SwitchFunction.Flaps));
                Assert.That(f.State.flaps, Is.GreaterThan(0.95f), "full flaps");

                // 7. Approach in approach mode (stick = AoA around 8°): stick flies a 4 m/s descent, throttle holds 78 m/s;
                //    flare to 1 m/s below 10 m, idle at 2 m; touchdown, brakes below 80 m/s.
                bool touched = false; float sink = 0f, touchSpeed = 0f, thr = cmd.Throttle, lastVs = 0f;
                Run(300f, () =>
                {
                    var s = f.State;
                    if (s.onGround && !touched) { touched = true; sink = lastVs; touchSpeed = s.airspeed; log.AppendLine("touchdown " + S()); }
                    lastVs = s.verticalSpeed;
                    if (touched) { cmd.Throttle = 0f; cmd.pitch = 0f; cmd.roll = 0f; cmd.brake = s.airspeed < 80f ? 1f : 0f; return; }
                    float targetVs = s.altitude > 10f ? -4f : -1.0f;
                    cmd.pitch = Mathf.Clamp((targetVs - s.verticalSpeed) * 0.1f, -0.6f, 0.6f);
                    thr = Mathf.Clamp(thr + (78f - s.airspeed) * 0.05f * Dt, 0f, 0.9f);
                    cmd.Throttle = s.altitude < 2f ? 0f : Mathf.Clamp(thr + (78f - s.airspeed) * 0.03f, 0f, 0.9f);
                    cmd.roll = RollTo(HeadingBank(0f, 15f));
                });
                log.AppendLine("stopped " + S());
                log.AppendLine($"maxG {maxG:0.0} minG {minG:0.0} touchdown sink {sink:0.0} m/s at {touchSpeed:0} m/s; damage '{dmg.DamageSummary()}'");
                TestContext.WriteLine(log.ToString());
                Assert.That(touched, "touched down");
                Assert.That(sink, Is.GreaterThan(-3.5f), "touchdown sink rate within gear limits");
                Assert.That(touchSpeed, Is.InRange(60f, 95f), "touches down at approach speed");
                Assert.That(f.State.airspeed, Is.LessThan(1f), "brakes to a stop");
                Assert.That(dmg.Crashed, Is.False, "no crash");
                Assert.That(dmg.AnyDamage, Is.False, "no structural damage over the whole sortie");
                Assert.That(Vector3.Angle(jet.transform.up, Vector3.up), Is.LessThan(10f), "upright on its wheels");
            }
            finally
            {
                if (log.Length > 0) Debug.Log("[AeroSim] Full flight\n" + log);
                if (jet != null) Object.DestroyImmediate(jet);
                EditorSceneManager.ClosePreviewScene(scene);
                Physics.simulationMode = prev;
            }
        }
    }
}
