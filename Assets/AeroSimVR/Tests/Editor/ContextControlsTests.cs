using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>The buttons follow what the hand holds (2026-12-24).</summary>
    public sealed class ContextControlsTests
    {
        const float Dt = 0.02f;
        SimulationMode previous; GameObject jet; FlightModel flight; AircraftCommandBuffer cmd; AircraftSystems systems; ContextControls controls;

        [SetUp] public void SetUp() { previous = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; }
        [TearDown] public void TearDown() { if (jet != null) Object.DestroyImmediate(jet); Physics.simulationMode = previous; }

        void Spawn(string name, bool air)
        {
            jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"), new Vector3(0, air ? 3000f : 1.76f, 0), Quaternion.identity);
            systems = jet.GetComponent<AircraftSystems>(); systems.hotStart = true; flight = jet.GetComponent<FlightModel>(); flight.Initialise();
            cmd = jet.GetComponent<AircraftCommandBuffer>(); controls = jet.GetComponent<ContextControls>();
            if (air) flight.Body.linearVelocity = new Vector3(0, 0, 200f);
            else { var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); ground.transform.localScale = new Vector3(200, 1, 200); ground.transform.position = new Vector3(0, -0.5f, 0); ground.transform.SetParent(jet.transform.parent); floor = ground; }
            Physics.SyncTransforms();
            for (int i = 0; i < 10; i++) { flight.Step(Dt); Physics.Simulate(Dt); }
            Assert.That(flight.State.onGround, Is.EqualTo(!air));
        }
        GameObject floor;
        [TearDown] public void RemoveFloor() { if (floor != null) Object.DestroyImmediate(floor); floor = null; }

        void Frame(Hand hand, ControlContext context, HandButtons b) { controls.Begin(); controls.Apply(hand, context, b, Dt); controls.Finish(); }

        [Test]
        public void StickClickClearsTheTrimInEitherHand()
        {
            Spawn("FA18Inspired", true);
            foreach (var hand in new[] { Hand.Right, Hand.Left })
            {
                cmd.pitchTrim = 0.4f; Frame(hand, ControlContext.Stick, new HandButtons { click = true }); Assert.That(cmd.pitchTrim, Is.Zero);
            }
        }

        [Test]
        public void ThrottleTriggerIsASpeedBrakeInTheAir()
        {
            Spawn("FA18Inspired", true); Frame(Hand.Left, ControlContext.Throttle, default);
            Frame(Hand.Left, ControlContext.Throttle, new HandButtons { trigger = 0.5f });
            Assert.That(cmd.speedBrake, Is.EqualTo(0.5f).Within(0.01f), "as far as it is squeezed"); Assert.That(cmd.brake, Is.Zero);
            Frame(Hand.Left, ControlContext.Throttle, default); Assert.That(cmd.speedBrake, Is.Zero, "springs back");
            Frame(Hand.Left, ControlContext.Throttle, new HandButtons { click = true }); Frame(Hand.Left, ControlContext.Throttle, default);
            Assert.That(cmd.speedBrake, Is.EqualTo(1f), "the click latches it");
        }

        [Test]
        public void ThrottleTriggerIsAWheelBrakeOnTheGround()
        {
            Spawn("FA18Inspired", false); Frame(Hand.Left, ControlContext.Throttle, default);
            Frame(Hand.Left, ControlContext.Throttle, new HandButtons { trigger = 1f });
            Assert.That(cmd.brake, Is.EqualTo(1f)); Assert.That(cmd.speedBrake, Is.Zero, "not while standing or taxiing");
            int nws = systems.Get(SwitchFunction.NoseWheelSteering); Frame(Hand.Left, ControlContext.Throttle, new HandButtons { primary = true });
            Assert.That(systems.Get(SwitchFunction.NoseWheelSteering), Is.Not.EqualTo(nws));
        }

        [Test]
        public void ThrottleSecondButtonIsFlapsOnBothJets()
        {
            Spawn("FA18Inspired", true); int flaps = systems.Get(SwitchFunction.Flaps); Frame(Hand.Left, ControlContext.Throttle, new HandButtons { secondary = true });
            Assert.That(systems.Get(SwitchFunction.Flaps), Is.Not.EqualTo(flaps)); Object.DestroyImmediate(jet);
            Spawn("F22Inspired", true); flaps = systems.Get(SwitchFunction.Flaps); Frame(Hand.Left, ControlContext.Throttle, new HandButtons { secondary = true });
            Assert.That(systems.Get(SwitchFunction.Flaps), Is.Not.EqualTo(flaps), "the lever works on both jets"); Assert.That(systems.Get(SwitchFunction.BayDoors), Is.EqualTo(0));
        }

        [Test]
        public void HintsNameWhatTheButtonsDo()
        {
            StringAssert.Contains("TWIST", ControlHints.Describe(ControlContext.Stick, Hand.Right, false));
            StringAssert.Contains("TRIGGER  speed brake", ControlHints.Describe(ControlContext.Throttle, Hand.Left, false));
            StringAssert.Contains("TRIGGER  wheel brakes", ControlHints.Describe(ControlContext.Throttle, Hand.Left, true));
            StringAssert.Contains("Y  flaps", ControlHints.Describe(ControlContext.Throttle, Hand.Left, false));
            foreach (var name in new[] { "FA18Inspired", "F22Inspired" })
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab");
                Assert.That(p.GetComponent<ControlHints>().textMaterial, Is.Not.Null);
                foreach (var c in p.GetComponentsInChildren<CockpitPokeControl>(true)) Assert.That(ControlHints.Name(c, null), Is.Not.Null.And.Not.Empty, name + " " + c.name);
            }
        }
    }
}
