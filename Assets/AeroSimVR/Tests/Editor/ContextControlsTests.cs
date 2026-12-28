using System.Linq;
using AeroSimVR.Combat;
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
        SimulationMode previous; GameObject jet; FlightModel flight; AircraftCommandBuffer cmd; AircraftSystems systems; WeaponSystem weapons; ContextControls controls;

        [SetUp] public void SetUp() { previous = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; }
        [TearDown] public void TearDown() { if (jet != null) Object.DestroyImmediate(jet); Physics.simulationMode = previous; }

        void Spawn(string name, bool air)
        {
            jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"), new Vector3(0, air ? 3000f : 1.76f, 0), Quaternion.identity);
            systems = jet.GetComponent<AircraftSystems>(); systems.hotStart = true; flight = jet.GetComponent<FlightModel>(); flight.Initialise();
            cmd = jet.GetComponent<AircraftCommandBuffer>(); weapons = jet.GetComponent<WeaponSystem>(); weapons.Initialise(); weapons.Self.Initialise(); controls = jet.GetComponent<ContextControls>();
            systems.SetSwitch(SwitchFunction.MasterArm, 1);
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
        public void OnlyTheHandOnTheStickCanFire()
        {
            Spawn("F22Inspired", true); weapons.Select(Weapon.Gun);
            foreach (var c in new[] { ControlContext.Free, ControlContext.Throttle })
            {
                Frame(Hand.Right, c, default); Frame(Hand.Right, c, new HandButtons { trigger = 1f });
                Assert.That(weapons.Firing, Is.False, c.ToString());
            }
            // the trigger is still down while the hand closes on the stick: nothing happens until it has been let go
            Frame(Hand.Right, ControlContext.Stick, new HandButtons { trigger = 1f }); Assert.That(weapons.Firing, Is.False, "held over from before the grab");
            Frame(Hand.Right, ControlContext.Stick, default);
            Frame(Hand.Right, ControlContext.Stick, new HandButtons { trigger = 1f }); Assert.That(weapons.Firing, Is.True);
            Frame(Hand.Right, ControlContext.Free, new HandButtons { trigger = 1f }); Assert.That(weapons.Firing, Is.False, "letting go of the stick stops the gun");
        }

        /// <summary>User, 2026-12-28: a tap of the grip keeps hold until the next press; squeezing and keeping it works as before.</summary>
        [TestCase(true), TestCase(false)]
        public void ATapOfTheGripKeepsHoldUntilTheNextPress(bool stick)
        {
            Spawn("F22Inspired", true); var go = new GameObject("hand");
            var enable = typeof(CockpitGrabControl).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var disable = typeof(CockpitGrabControl).GetMethod("OnDisable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            CockpitGrabControl c = stick ? jet.GetComponentInChildren<VirtualFlightStick>() : jet.GetComponentInChildren<VirtualThrottle>();
            if (!CockpitGrabControl.All.Contains(c)) enable.Invoke(c, null);
            try
            {
                var hand = go.AddComponent<CockpitHand>(); hand.hand = stick ? Hand.Right : Hand.Left; go.transform.SetPositionAndRotation(c.GrabCentre, jet.transform.rotation);
                hand.Squeeze(1f, 10f); Assert.That(hand.Held, Is.SameAs(c)); hand.Squeeze(1f, 12f); hand.Squeeze(0f, 12f);
                Assert.That(hand.Held, Is.Null, "a long squeeze ends when the hand opens"); Assert.That(c.IsHeld || hand.Latched, Is.False);

                hand.Squeeze(1f, 20f); hand.Squeeze(0f, 20.15f); Assert.That(hand.Latched && hand.Held == c && c.IsHeld, Is.True, "a tap keeps hold");
                hand.Squeeze(0f, 60f); Assert.That(hand.Held, Is.SameAs(c), "for as long as it takes");
                Assert.That(hand.Context, Is.EqualTo(stick ? ControlContext.Stick : ControlContext.Throttle), "and its buttons work");
                float before = stick ? cmd.pitch : cmd.Throttle; go.transform.position += jet.transform.forward * (stick ? -0.04f : before > 0.5f ? -0.04f : 0.04f); c.HoldUpdate(hand, Dt);
                Assert.That(Mathf.Abs((stick ? cmd.pitch : cmd.Throttle) - before), Is.GreaterThan(0.1f), "the open hand still flies");
                hand.Squeeze(1f, 61f); Assert.That(hand.Held, Is.Null, "the next press lets go"); hand.Squeeze(0f, 61.1f); Assert.That(hand.Held == null && !hand.Latched, Is.True, "and does not take it again");

                hand.Squeeze(1f, 70f); hand.Squeeze(0f, 70.1f); Assert.That(hand.Latched, Is.True);
                hand.UpdateTracking(false, 0.2f); hand.UpdateTracking(false, 0.4f); Assert.That(hand.Held == null && !hand.Latched, Is.True, "a lost controller lets go");
                go.transform.position += Vector3.up * 3f; hand.UpdateTracking(true, Dt); hand.Squeeze(1f, 80f); hand.Squeeze(0f, 80.1f); Assert.That(hand.Latched, Is.False, "nothing in reach, nothing held");
            }
            finally { disable.Invoke(c, null); Object.DestroyImmediate(go); }
        }

        [Test]
        public void MasterArmOnSafeKeepsEverythingOnTheJet()
        {
            Spawn("FA18Inspired", true); systems.SetSwitch(SwitchFunction.MasterArm, 0); weapons.Select(Weapon.Gun); int rounds = weapons.gunRounds;
            Frame(Hand.Right, ControlContext.Stick, default); Frame(Hand.Right, ControlContext.Stick, new HandButtons { trigger = 1f }); for (int i = 0; i < 20; i++) weapons.Step(Dt);
            Assert.That(weapons.gunRounds, Is.EqualTo(rounds)); Assert.That(weapons.Ready, Is.True); Assert.That(weapons.Armed, Is.False);
            weapons.Select(Weapon.Bomb); weapons.bombs = 2; Assert.That(weapons.FireMissile(), Is.False);
            systems.SetSwitch(SwitchFunction.MasterArm, 1); Assert.That(weapons.Armed, Is.True); Assert.That(weapons.FireMissile(), Is.True);
        }

        [Test]
        public void HoldingTheWeaponButtonChangesTheMode()
        {
            Spawn("FA18Inspired", true); Assert.That(weapons.Mode, Is.EqualTo(MasterMode.Air));
            void Hold(float s) { Frame(Hand.Right, ControlContext.Stick, new HandButtons { primary = true, primaryHeld = true }); for (float t = 0; t < s; t += Dt) Frame(Hand.Right, ControlContext.Stick, new HandButtons { primaryHeld = true }); Frame(Hand.Right, ControlContext.Stick, default); }
            Frame(Hand.Right, ControlContext.Stick, default); Hold(0.7f); Assert.That(weapons.Mode, Is.EqualTo(MasterMode.Ground)); Assert.That(weapons.Selected, Is.EqualTo(Weapon.Strike));
            Hold(0.7f); Assert.That(weapons.Mode, Is.EqualTo(MasterMode.Air)); var before = weapons.Selected; Hold(0.1f); Assert.That(weapons.Mode, Is.EqualTo(MasterMode.Air)); Assert.That(weapons.Selected, Is.Not.EqualTo(before));
            // the two keys beside the arm switch do the same
            foreach (var k in jet.GetComponentsInChildren<MasterModeKey>()) { k.Press(null); Assert.That(weapons.Mode, Is.EqualTo(k.mode)); k.Release(null); }
            Assert.That(jet.GetComponentsInChildren<MasterModeKey>().Length, Is.EqualTo(2)); Assert.That(System.Linq.Enumerable.Count(jet.GetComponentsInChildren<CockpitToggleSwitch>(), s => s.function == SwitchFunction.MasterArm), Is.EqualTo(1));
        }

        [Test]
        public void StickButtonsChooseWeaponAndClearTrimInEitherHand()
        {
            Spawn("FA18Inspired", true);
            foreach (var hand in new[] { Hand.Right, Hand.Left })
            {
                var before = weapons.Selected; Frame(hand, ControlContext.Stick, new HandButtons { primary = true }); Assert.That(weapons.Selected, Is.Not.EqualTo(before));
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
            Assert.That(systems.Get(SwitchFunction.NoseWheelSteering), Is.Not.EqualTo(nws)); Assert.That(weapons.flareCount, Is.EqualTo(60), "no flares on the apron");
        }

        [Test]
        public void ThrottleSecondButtonIsFlapsOnBothJets()
        {
            Spawn("FA18Inspired", true); int flaps = systems.Get(SwitchFunction.Flaps); Frame(Hand.Left, ControlContext.Throttle, new HandButtons { secondary = true });
            Assert.That(systems.Get(SwitchFunction.Flaps), Is.Not.EqualTo(flaps)); Object.DestroyImmediate(jet);
            Spawn("F22Inspired", true); flaps = systems.Get(SwitchFunction.Flaps); Frame(Hand.Left, ControlContext.Throttle, new HandButtons { secondary = true });
            Assert.That(systems.Get(SwitchFunction.Flaps), Is.Not.EqualTo(flaps), "the lever works on both jets"); Assert.That(systems.Get(SwitchFunction.WeaponBay), Is.EqualTo(0));
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void AnEmptyHandWorksNothing(string name)
        {
            Spawn(name, true); int seen = 0; systems.SwitchChanged += (_, _) => seen++; int flares = weapons.flareCount; float throttle = cmd.Throttle; var target = weapons.Target;
            foreach (var hand in new[] { Hand.Left, Hand.Right })
            {
                foreach (var b in new[] { new HandButtons { primary = true, primaryHeld = true }, new HandButtons { secondary = true }, new HandButtons { click = true }, new HandButtons { trigger = 1f } })
                    for (int i = 0; i < 40; i++) { Frame(hand, ControlContext.Free, b); Assert.That(cmd.brake, Is.Zero); Assert.That(cmd.speedBrake, Is.Zero); }
            }
            Assert.That(seen, Is.Zero, "no switch moved"); Assert.That(weapons.flareCount, Is.EqualTo(flares)); Assert.That(cmd.Throttle, Is.EqualTo(throttle)); Assert.That(weapons.Target, Is.EqualTo(target));
            // what lost its button can still be reached: canopy and flaps have a control in the cockpit
            foreach (var f in new[] { SwitchFunction.Canopy, SwitchFunction.Flaps, SwitchFunction.NoseWheelSteering })
                Assert.That(jet.GetComponentsInChildren<CockpitToggleSwitch>(true).Any(t => t.function == f) || jet.GetComponentsInChildren<CockpitPushButton>(true).Any(t => t.function == f), Is.True, name + " " + f);
        }

        [Test]
        public void HintsNameWhatTheButtonsDo()
        {
            StringAssert.Contains("TRIGGER  fire", ControlHints.Describe(ControlContext.Stick, Hand.Right, false, true));
            StringAssert.Contains("TRIGGER  speed brake", ControlHints.Describe(ControlContext.Throttle, Hand.Left, false, true));
            StringAssert.Contains("X  flares", ControlHints.Describe(ControlContext.Throttle, Hand.Left, false, true));
            StringAssert.Contains("TRIGGER  wheel brakes", ControlHints.Describe(ControlContext.Throttle, Hand.Left, true, true));
            StringAssert.Contains("Y  flaps", ControlHints.Describe(ControlContext.Throttle, Hand.Left, false, true));
            foreach (var name in new[] { "FA18Inspired", "F22Inspired" })
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab");
                Assert.That(p.GetComponent<ControlHints>().textMaterial, Is.Not.Null);
                foreach (var c in p.GetComponentsInChildren<CockpitPokeControl>(true)) Assert.That(ControlHints.Name(c, null), Is.Not.Null.And.Not.Empty, name + " " + c.name);
            }
        }
    }
}
