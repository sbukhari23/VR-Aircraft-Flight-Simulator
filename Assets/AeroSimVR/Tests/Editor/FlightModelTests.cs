using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>
    /// Behavioural flight tests. The real prefab is stepped with Physics.Simulate in script mode; FlightModel.Step is
    /// called manually because FixedUpdate does not run in EditMode. Pass criteria are AeroSim acceptance targets,
    /// not real-aircraft data.
    /// </summary>
    public sealed class FlightModelTests
    {
        const string PrefabPath = "Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab";
        const float Dt = 0.02f;
        SimulationMode previousMode;
        GameObject ground, aircraft;
        FlightModel flight;
        AircraftCommandBuffer cmd;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
        }

        [TearDown]
        public void TearDown()
        {
            if (aircraft != null) Object.DestroyImmediate(aircraft);
            if (ground != null) Object.DestroyImmediate(ground);
            Physics.simulationMode = previousMode;
        }

        void Spawn(Vector3 position, Vector3 velocity, bool withGround)
        {
            if (withGround)
            {
                ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.position = new Vector3(0, -0.5f, 2500);
                ground.transform.localScale = new Vector3(400, 1, 8000);
            }
            aircraft = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), position, Quaternion.identity);
            foreach (var input in aircraft.GetComponentsInChildren<ControllerFlightInput>()) input.enabled = false;
            var systems = aircraft.GetComponent<AircraftSystems>();
            if (systems != null) systems.hotStart = true;   // flight tests start with engines running
            flight = aircraft.GetComponent<FlightModel>();
            cmd = aircraft.GetComponent<AircraftCommandBuffer>();
            flight.Initialise();
            flight.Body.linearVelocity = velocity;
            Physics.SyncTransforms();
        }

        void Run(float seconds, System.Action<float> each = null)
        {
            for (float t = 0; t < seconds; t += Dt)
            {
                each?.Invoke(t);
                flight.Step(Dt);
                Physics.Simulate(Dt);
            }
        }

        [Test]
        public void CyclingTheGearInFlightKeepsTheSpeed()
        {
            // 2026-11-25f: re-enabling the WheelColliders when the gear locked down reset the body velocity to ~0.
            Spawn(new Vector3(0, 3000, 0), new Vector3(0, 0, 150), false);
            var systems = aircraft.GetComponent<AircraftSystems>();
            cmd.Throttle = 0.6f;
            void Hold(float t) { systems.Step(Dt); cmd.pitch = Mathf.Clamp(-flight.Body.linearVelocity.y * 0.02f, -0.3f, 0.3f); }
            systems.SetSwitch(SwitchFunction.Gear, 0);
            Run(systems.gearTransitSeconds + 1f, Hold);
            Assert.That(systems.GearPosition, Is.Zero, "gear up");
            float before = flight.Body.linearVelocity.magnitude;
            float minSpeed = before;
            systems.SetSwitch(SwitchFunction.Gear, 1);
            Run(systems.gearTransitSeconds + 2f, t => { Hold(t); minSpeed = Mathf.Min(minSpeed, flight.Body.linearVelocity.magnitude); });
            Assert.That(systems.GearDownAndLocked, Is.True);
            Assert.That(minSpeed, Is.GreaterThan(before - 15f), "lowering the gear adds drag, it does not stop the jet");
            Assert.That(flight.State.onGround, Is.False, "an airborne jet with the gear down is not on the ground");
        }

        [TestCase(0.5f, 0f)]
        [TestCase(1f, 0f)]
        [TestCase(0.5f, 0.07f)]
        [TestCase(1f, 0.07f)]
        public void FlapsAtIdleDoNotFloatTheJetUp(float flaps, float stick)
        {
            // 2026-12-10 (user: "full flaps on no thrust starts going up completely", both settings): flaps down puts
            // the FCS in approach mode — the stick commands AoA around the on-speed 8°, so at idle the jet glides down
            // at a steady speed. A small steady stick offset (VR stick held) must not pitch the nose up without end.
            Spawn(new Vector3(0, 1500, 0), new Vector3(0, 0, 110), false);
            cmd.Throttle = 0f; cmd.pitch = 0f;
            aircraft.transform.rotation = Quaternion.Euler(-8f, 0, 0);
            flight.Body.rotation = aircraft.transform.rotation;
            Physics.SyncTransforms();
            Run(3f);
            float alt0 = flight.State.altitude, maxClimb = 0f, maxPitch = -90f;
            cmd.flaps = flaps; cmd.pitch = stick;
            Run(30f, t => { maxClimb = Mathf.Max(maxClimb, flight.State.altitude - alt0); maxPitch = Mathf.Max(maxPitch, flight.State.pitchDegrees); });
            Assert.That(flight.ApproachMode, Is.True, "flaps down: approach (AoA-command) mode");
            Assert.That(maxClimb, Is.LessThan(50f), "at most a short balloon, no floating up");
            Assert.That(maxPitch, Is.LessThan(20f), "nose does not run away upward");
            Assert.That(flight.State.verticalSpeed, Is.LessThan(0f), "idle thrust: gliding down");
            float target = aircraft.GetComponent<FlightModel>().config.approachAoaDegrees;
            Assert.That(flight.State.angleOfAttack, Is.InRange(target - 1.5f, target + 3f), "holds about the approach AoA");
        }

        [Test]
        public void FlapsBlowBackAboveTheLimitSpeed()
        {
            Spawn(new Vector3(0, 1500, 0), new Vector3(0, 0, 150), false);
            cmd.Throttle = 0f; cmd.flaps = 1f;
            Run(0.5f);
            Assert.That(flight.EffectiveFlaps, Is.Zero, "150 m/s is above the flap limit + blow-back band: flaps stay up");
            Assert.That(flight.ApproachMode, Is.False);
            float alt0 = flight.State.altitude, maxClimb = 0f;
            Run(40f, t => maxClimb = Mathf.Max(maxClimb, flight.State.altitude - alt0));
            Assert.That(maxClimb, Is.LessThan(120f), "selecting full flaps fast does not zoom the jet up");
            Assert.That(flight.EffectiveFlaps, Is.GreaterThan(0.9f), "flaps come back once slowed below the limit");
        }

        [Test]
        public void AeroCurvesAtmosphereAndEngineBehave()
        {
            float stall = 18f * Mathf.Deg2Rad;
            Assert.That(AeroSurface.LiftCoefficient(5f * Mathf.Deg2Rad, 4.5f, stall, 0f), Is.EqualTo(4.5f * 5f * Mathf.Deg2Rad).Within(1e-4f));
            float peak = AeroSurface.LiftCoefficient(stall, 4.5f, stall, 0f);
            Assert.That(AeroSurface.LiftCoefficient(30f * Mathf.Deg2Rad, 4.5f, stall, 0f), Is.LessThan(peak * 0.8f), "lift breaks after stall");
            Assert.That(AeroSurface.LiftCoefficient(-5f * Mathf.Deg2Rad, 4.5f, stall, 0f), Is.LessThan(0f));
            Assert.That(AeroSurface.DragCoefficient(0.5f, 1f, 0.01f, 0.1f), Is.GreaterThan(AeroSurface.DragCoefficient(0.05f, 0.2f, 0.01f, 0.1f)));
            Assert.That(Atmosphere.Density(0), Is.EqualTo(1.225f).Within(1e-3f));
            Assert.That(Atmosphere.Density(5000), Is.EqualTo(0.736f).Within(0.01f), "ISA 5 km");
            Assert.That(Atmosphere.SpeedOfSound(0), Is.EqualTo(340.3f).Within(0.5f));

            var e = new EngineModel(); e.SetRunning(0.12f);
            float t0 = 0f; float half = -1f;
            for (int i = 0; i < 500; i++)
            {
                float thrust = e.Step(0.02f, 1f, 50000f, 1.225f, 0f, 0.12f, 2.2f, 1.6f, 1.6f, 0.92f, 0.85f);
                t0 += 0.02f;
                if (half < 0f && thrust > 25000f) half = t0;
            }
            Assert.That(half, Is.InRange(0.5f, 4f), "spool-up takes time, not instant");
            Assert.That(e.Afterburner, Is.True);
            Assert.That(e.ThrustNewtons, Is.EqualTo(80000f).Within(1500f), "full afterburner = 1.6 x dry");
            e.Fail();
            for (int i = 0; i < 400; i++) e.Step(0.02f, 1f, 50000f, 1.225f, 0f, 0.12f, 2.2f, 1.6f, 1.6f, 0.92f, 0.85f);
            Assert.That(e.ThrustNewtons, Is.Zero, "failed engine produces no thrust");
        }

        /// <summary>
        /// Level start at 3 km and 270 m/s (above corner speed), roll to ~78° bank, then full aft stick for 8 s. Returns peak/settled g,
        /// mean turn rate and speed lost. Throttle 0.9 = full military power; 1 = full afterburner.
        /// </summary>
        (float peakG, float settledG, float turnRate, float speedLost) MaxGTurn(float throttle)
        {
            Spawn(new Vector3(0, 3000f, 0), new Vector3(0, 0, 270f), false);
            cmd.Throttle = throttle;
            Run(6f, t => { cmd.pitch = 0f; cmd.roll = 0f; });                 // let the engines spool up
            float v0 = flight.State.airspeed, h0 = flight.State.headingDegrees;
            float peak = 0f, settledSum = 0f; int settledN = 0;
            Run(8f, t =>
            {
                cmd.roll = Mathf.Clamp((78f - flight.State.rollDegrees) * 0.04f, -1f, 1f);
                cmd.pitch = t > 1.0f ? 1f : 0f;
                if (t > 1.5f) peak = Mathf.Max(peak, flight.State.loadFactor);
                if (t > 3f) { settledSum += flight.State.loadFactor; settledN++; }
            });
            float turned = Mathf.Abs(Mathf.DeltaAngle(h0, flight.State.headingDegrees));
            return (peak, settledSum / Mathf.Max(1, settledN), turned / 7f, v0 - flight.State.airspeed);
        }

        [Test]
        public void FullAftStickTurnIsGLimitedAndBleedsSpeed()
        {
            var mil = MaxGTurn(0.9f);
            TestContext.WriteLine($"MIL: peak {mil.peakG:F2} g, settled {mil.settledG:F2} g, turn {mil.turnRate:F1} deg/s, lost {mil.speedLost:F1} m/s");
            Assert.That(mil.peakG, Is.InRange(6.8f, 8.3f), "full aft stick pulls to the 7.5 g FCS limit, not through it");
            Assert.That(mil.settledG, Is.InRange(3.5f, 7.6f), "g falls off as the turn bleeds speed (AoA-limited)");
            Assert.That(mil.turnRate, Is.GreaterThan(12f), "a hard turn, deg/s");
            Assert.That(mil.speedLost, Is.GreaterThan(30f), "a max-g turn at military power bleeds energy");
            Object.DestroyImmediate(aircraft);
            var ab = MaxGTurn(1f);
            TestContext.WriteLine($"AB:  peak {ab.peakG:F2} g, settled {ab.settledG:F2} g, turn {ab.turnRate:F1} deg/s, lost {ab.speedLost:F1} m/s");
            Assert.That(ab.speedLost, Is.LessThan(mil.speedLost - 10f), "afterburner pays for part of the turn");
        }

        [Test]
        public void WingsLevelPullAtHighSpeedStaysInsideGLimit()
        {
            Spawn(new Vector3(0, 2000f, 0), new Vector3(0, 0, 300f), false);
            cmd.Throttle = 0.9f;
            float peak = 0f;
            Run(3f, t => { cmd.pitch = 1f; if (t > 0.3f) peak = Mathf.Max(peak, flight.State.loadFactor); });
            TestContext.WriteLine($"300 m/s pull: peak {peak:F2} g");
            Assert.That(peak, Is.InRange(6f, 8.3f), "reaches but does not blow through the limit at high q");
            Assert.That(flight.State.structureHealth, Is.EqualTo(1f).Within(0.01f), "no structural over-G inside the FCS limit");
        }

        [Test]
        public void TransonicDragRisesNearMachOne()
        {
            Assert.That(FlightModel.WaveDragFraction(0.8f), Is.Zero);
            Assert.That(FlightModel.WaveDragFraction(0.95f), Is.InRange(0.3f, 0.7f));
            Assert.That(FlightModel.WaveDragFraction(1.05f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(FlightModel.WaveDragFraction(1.6f), Is.EqualTo(0.7f).Within(1e-4f));
        }

        [Test]
        public void StickFollowsHandTravelLikeARealStick()
        {
            Assert.That(VirtualFlightStick.MapTravel(new Vector3(0, 0, -0.07f), 0.07f).x, Is.EqualTo(1f).Within(1e-4f), "hand pulled back 7 cm = full nose up");
            Assert.That(VirtualFlightStick.MapTravel(new Vector3(0.035f, 0, 0), 0.07f).y, Is.EqualTo(0.5f).Within(1e-4f), "hand 3.5 cm right = half roll right");
            Assert.That(VirtualFlightStick.MapTravel(new Vector3(0, 0.2f, 0), 0.07f), Is.EqualTo(Vector2.zero), "vertical hand motion does nothing");
        }

        [Test]
        public void StickTwistCommandsYaw()
        {
            Assert.That(VirtualFlightStick.MapTwist(Quaternion.AngleAxis(25f, Vector3.up), 30f, 0.18f), Is.GreaterThan(0.6f), "twist right = nose right");
            Assert.That(VirtualFlightStick.MapTwist(Quaternion.AngleAxis(-25f, Vector3.up), 30f, 0.18f), Is.LessThan(-0.6f));
            Assert.That(VirtualFlightStick.MapTwist(Quaternion.AngleAxis(4f, Vector3.up), 30f, 0.18f), Is.Zero, "small twist inside dead zone");
        }

        [Test]
        public void TwistingAControllerHeldAtAnyLeanGivesYawAndNoRoll()
        {
            // Quest controllers lean 30-60 degrees in the hand; twist used to be read in the controller's own axes, so it came out as roll.
            foreach (float lean in new[] { 0f, 30f, 45f, 60f }) foreach (float side in new[] { -15f, 0f, 15f }) foreach (float twist in new[] { -20f, 20f })
            {
                var grip = Quaternion.Euler(lean, side, side);
                var turn = Quaternion.AngleAxis(twist, Vector3.up);
                var turned = VirtualFlightStick.Turned(grip, turn * grip);
                string at = $"lean {lean} side {side} twist {twist}";
                Assert.That(VirtualFlightStick.MapTwist(turned, 22f, 0.15f) * Mathf.Sign(twist), Is.GreaterThan(0.8f), at);
                Assert.That(VirtualFlightStick.MapRotation(turned, 18f, 0.06f, 0.3f).magnitude, Is.LessThan(1e-3f), at);
                // turning about the wrist swings the palm sideways: still no roll
                float palm = (turn * new Vector3(0f, 0f, 0.08f)).x;
                Assert.That(VirtualFlightStick.WithoutWristSwing(palm, twist, 0.08f), Is.Zero.Within(1e-4f), at);
                // leaning the same grip still rolls and pitches, without yaw
                var right = VirtualFlightStick.Turned(grip, Quaternion.AngleAxis(-15f, Vector3.forward) * grip);
                Assert.That(VirtualFlightStick.MapRotation(right, 18f, 0.06f, 0.3f).y, Is.GreaterThan(0.6f), at);
                Assert.That(VirtualFlightStick.MapTwist(right, 22f, 0.15f), Is.Zero, at);
                var back = VirtualFlightStick.Turned(grip, Quaternion.AngleAxis(-15f, Vector3.right) * grip);
                Assert.That(VirtualFlightStick.MapRotation(back, 18f, 0.06f, 0.3f).x, Is.GreaterThan(0.6f), at);
            }
            Assert.That(VirtualFlightStick.WithoutWristSwing(0.06f, 0f, 0.08f), Is.EqualTo(0.06f), "without twist the whole travel counts");
            Assert.That(VirtualFlightStick.WithoutWristSwing(-0.05f, 20f, 0.08f), Is.EqualTo(-0.05f), "travel against the swing counts in full");
        }

        [Test]
        public void GrabMappingsHaveCorrectSignsAndRebase()
        {
            var pulledBack = Quaternion.AngleAxis(-15f, Vector3.right); // hand tilted back (top towards pilot)
            var rolledRight = Quaternion.AngleAxis(-15f, Vector3.forward);
            Assert.That(VirtualFlightStick.MapRotation(pulledBack, 22f, 0.06f, 0f).x, Is.GreaterThan(0.5f), "pull back = nose up");
            Assert.That(VirtualFlightStick.MapRotation(rolledRight, 22f, 0.06f, 0f).y, Is.GreaterThan(0.5f), "roll right");
            Assert.That(VirtualFlightStick.MapRotation(Quaternion.identity, 22f, 0.06f, 0.3f), Is.EqualTo(Vector2.zero), "no jump at grab");
            Assert.That(VirtualThrottle.MapRail(0.3f, Vector3.zero, new Vector3(0.2f, 0.1f, 0.07f), 0.14f), Is.EqualTo(0.8f).Within(1e-4f),
                "only motion along the rail counts");
            Assert.That(VirtualThrottle.MapRail(0.9f, Vector3.zero, new Vector3(0, 0, 1f), 0.14f), Is.EqualTo(1f));
        }

        [Test]
        public void CockpitStickAndThrottleVisualsMoveInAircraftAxes()
        {
            Spawn(new Vector3(0, 100f, 0), Vector3.zero, false);
            aircraft.transform.rotation = Quaternion.Euler(0, 37f, 25f);   // arbitrary attitude: motion must follow the airframe
            var stick = aircraft.GetComponentInChildren<VirtualFlightStick>();
            var thr = aircraft.GetComponentInChildren<VirtualThrottle>();
            Vector3 Local(Transform t) => aircraft.transform.InverseTransformPoint(t.position);
            Vector3 grip0 = Local(stick.grabPoint);
            Assert.That(grip0.x, Is.InRange(0.32f, 0.46f), "side-stick grip on the right console (cockpit at 0.85 scale)");
            Assert.That(grip0.y - Local(aircraft.GetComponent<SeatAdjuster>().eyeAnchor).y, Is.InRange(-0.55f, -0.25f), "grip at seated hand height below the eye");
            float eyeZ = Local(aircraft.GetComponent<SeatAdjuster>().eyeAnchor).z;   // airframe v2 moved the eye aft; stay relative to it
            Assert.That(grip0.z - eyeZ, Is.InRange(0.12f, 0.42f), "grip ahead of the pilot's hips");
            stick.SetDeflection(0f, -1f);            // push forward
            Assert.That(Local(stick.grabPoint).z - grip0.z, Is.GreaterThan(0.01f), "pushed side stick tilts forward (8° travel)");
            stick.SetDeflection(1f, 0f);             // right
            Assert.That(Local(stick.grabPoint).x - grip0.x, Is.GreaterThan(0.01f), "right stick tilts right");
            Vector3 lever0 = Local(thr.grabPoint);
            thr.SetValue(0f); lever0 = Local(thr.grabPoint);
            thr.SetValue(1f);
            Vector3 d = Local(thr.grabPoint) - lever0;
            Assert.That(d.z, Is.EqualTo(thr.travelMetres).Within(0.005f), "full throttle slides forward by the rail travel");
            Assert.That(Mathf.Abs(d.x) + Mathf.Abs(d.y), Is.LessThan(0.005f));
        }

        [Test]
        public void HoldsPositionOnBrakesAtIdle()
        {
            Spawn(new Vector3(0, 2.12f, 0), Vector3.zero, true);
            cmd.Throttle = 0f; cmd.brake = 1f;
            Run(8f);
            Assert.That(flight.State.onGround, Is.True);
            Assert.That(flight.Body.linearVelocity.magnitude, Is.LessThan(1f));
            Assert.That(aircraft.transform.position.y, Is.InRange(1.7f, 2.40f), "sits on its gear");
            Assert.That(Vector3.Angle(aircraft.transform.up, Vector3.up), Is.LessThan(4f), "level on the ground");
        }

        [Test]
        public void FullPushAtLowSpeedStaysInsideTheNegativeAoaLimitWithoutDeparting()
        {
            // 2026-11-25b: without a negative AoA limit a full push at ~130 m/s reached -22.7° AoA (past the wing's
            // negative stall) and the jet rolled off to inverted on its own.
            Spawn(new Vector3(0, 4000f, 0), new Vector3(0, 0, 130f), false);
            cmd.Throttle = 0.85f;
            float minAlpha = 0f, maxRoll = 0f;
            Run(6f, t =>   // 5 s of full push: an outside half-loop starts, but the nose stays short of vertical
            {
                cmd.pitch = t > 1f ? -1f : 0f;
                minAlpha = Mathf.Min(minAlpha, flight.State.angleOfAttack);
                if (flight.State.pitchDegrees > -80f) maxRoll = Mathf.Max(maxRoll, Mathf.Abs(flight.State.rollDegrees));
            });
            Assert.That(minAlpha, Is.GreaterThan(-(flight.config.negativeAoaLimitDegrees + 3f)), "negative AoA held near the limit");
            Assert.That(maxRoll, Is.LessThan(20f), "no uncommanded roll-off while pushing");
            Assert.That(flight.State.structureHealth, Is.EqualTo(1f), "a full push does not overstress the airframe");
        }

        [Test]
        public void SpeedBrakeSlowsTheJetInTheAirAndOnTheGround()
        {
            // In the air: 160 m/s level at idle with the gear up, 10 s with and without the speed brake.
            float Decel(bool speedBrake)
            {
                Spawn(new Vector3(0, 1000f, 0), new Vector3(0, 0, 160f), false);
                cmd.Throttle = 0f; cmd.speedBrake = speedBrake ? 1f : 0f;
                float v0 = flight.State.airspeed;
                Run(10f, t => cmd.pitch = Mathf.Clamp(-flight.Body.linearVelocity.y * 0.05f, -0.5f, 0.5f));
                float dv = v0 - flight.State.airspeed;
                Object.DestroyImmediate(aircraft);
                return dv / 10f;
            }
            float clean = Decel(false), braked = Decel(true);
            TestContext.WriteLine($"idle deceleration at 160 m/s: clean {clean:0.00} m/s², speed brake {braked:0.00} m/s²");
            Assert.That(braked, Is.GreaterThan(clean + 0.8f), "speed brake adds a clear deceleration in the air");

            // On the ground: from 70 m/s at idle, no wheel brakes; distance to slow to 30 m/s.
            float Rollout(bool speedBrake)
            {
                Spawn(new Vector3(0, 2.12f, 0), new Vector3(0, 0, 70f), true);
                cmd.Throttle = 0f; cmd.brake = 0f; cmd.speedBrake = speedBrake ? 1f : 0f;
                float z0 = aircraft.transform.position.z;
                for (int i = 0; i < 6000 && flight.Body.linearVelocity.magnitude > 30f; i++) Run(Dt);
                float d = aircraft.transform.position.z - z0;
                Object.DestroyImmediate(aircraft); Object.DestroyImmediate(ground);
                return d;
            }
            float rollClean = Rollout(false), rollBraked = Rollout(true);
            TestContext.WriteLine($"70→30 m/s on the ground: clean {rollClean:0} m, speed brake {rollBraked:0} m");
            Assert.That(rollBraked, Is.LessThan(rollClean * 0.9f), "speed brake shortens the ground roll");
        }

        [Test]
        public void TakesOffWithinTheRunwayAtFullPower()
        {
            Spawn(new Vector3(0, 2.12f, 0), Vector3.zero, true);
            cmd.Throttle = 1f; cmd.brake = 0f; cmd.flaps = 0.5f;
            float liftoffDistance = -1f;
            Run(70f, t =>
            {
                // Rotate at 72 m/s to a 12° climb attitude, then centre the stick (rate command holds attitude).
                cmd.pitch = flight.State.airspeed > 72f && flight.State.pitchDegrees < 12f ? 0.6f : 0f;
                if (liftoffDistance < 0f && !flight.State.onGround && aircraft.transform.position.y > 3f)
                    liftoffDistance = aircraft.transform.position.z;
            });
            Assert.That(liftoffDistance, Is.GreaterThan(0f), "aircraft left the ground");
            Assert.That(liftoffDistance, Is.LessThan(3000f), "within a 3 km runway");
            Assert.That(aircraft.transform.position.y, Is.GreaterThan(100f), "climbing after takeoff");
            Assert.That(Vector3.Angle(aircraft.transform.up, Vector3.up), Is.LessThan(40f), "stable climb, wings roughly level");
            Assert.That(flight.State.pitchDegrees, Is.InRange(0f, 30f), "holds a sensible climb attitude hands-off");
            TestContext.WriteLine($"liftoff at {liftoffDistance:0} m, final alt {aircraft.transform.position.y:0} m, " +
                                  $"speed {flight.State.airspeed:0} m/s, pitch {flight.State.pitchDegrees:0.0}, roll {flight.State.rollDegrees:0.0}");
        }

        [Test]
        public void RespondsToPitchRollAndYawWithCorrectSigns()
        {
            Spawn(new Vector3(0, 2000f, 0), new Vector3(0, 0, 180f), false);
            cmd.Throttle = 0.7f;
            Run(1.5f);
            float pitch0 = flight.State.pitchDegrees;
            Run(1.5f, _ => cmd.pitch = 1f);
            Assert.That(flight.State.pitchDegrees, Is.GreaterThan(pitch0 + 8f), "stick back raises the nose");
            cmd.pitch = 0f;
            Object.DestroyImmediate(aircraft);

            Spawn(new Vector3(0, 2000f, 0), new Vector3(0, 0, 180f), false);
            cmd.Throttle = 0.7f;
            Run(1.0f, _ => cmd.roll = 1f);
            Assert.That(flight.State.rollDegrees, Is.GreaterThan(30f), "stick right rolls right");
            Object.DestroyImmediate(aircraft);

            Spawn(new Vector3(0, 2000f, 0), new Vector3(0, 0, 180f), false);
            cmd.Throttle = 0.7f;
            float hdg0 = flight.State.headingDegrees;
            Run(2.0f, _ => cmd.yaw = 1f);
            float dh = Mathf.DeltaAngle(hdg0, flight.State.headingDegrees);
            Assert.That(dh, Is.GreaterThan(1f), "right rudder yaws the nose right");
        }

        [Test]
        public void AngleOfAttackLimiterPreventsDeepStallInAssistedMode()
        {
            Spawn(new Vector3(0, 3000f, 0), new Vector3(0, 0, 110f), false);
            cmd.Throttle = 0.3f;
            float maxAoa = 0f;
            Run(10f, _ => { cmd.pitch = 1f; maxAoa = Mathf.Max(maxAoa, flight.State.angleOfAttack); });
            Assert.That(maxAoa, Is.GreaterThan(8f), "full aft stick reaches high AoA");
            Assert.That(maxAoa, Is.LessThan(flight.config.aoaLimitDegrees + 10f), "limiter holds AoA near its onset");
        }
    }
}
