using System;
using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Audio;
using AeroSimVR.Avionics;
using AeroSimVR.Combat;
using AeroSimVR.Config;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>The aircraft this tool can build. Everything that differs between them is a field of AircraftSpec.</summary>
    public static partial class FA18InspiredImport
    {
        public sealed class AircraftSpec
        {
            public string name, displayName, notes;
            public Color glass;
            public Vector3 centreOfMass;
            /// <summary>Left thrust point in Blender coordinates (mirrored for the right engine).</summary>
            public Vector3 enginePoint;
            public float radarY = -8.4f, capsuleRadius, capsuleLength, capsuleCentreZ, partMassScale = 1f, partStrengthScale = 1f;
            public bool weaponBay;
            public string cockpitFbx = CockpitFbx;
            /// <summary>All-display cockpit: no gauges, no flap lever, GlassDisplay screens.</summary>
            public bool glassCockpit, mainsFoldOutboard, brakesWithSurfaces;
            public bool leaningHud;   // combiner leans back and has a shaped outline (F-22A)
            /// <summary>HUD layout in degrees from the nose: row of the boxes, their distance to each side, line of the heading scale, middle of the seeker circle.</summary>
            public (float boxes, float side, float heading, float seeker) hud = (0.3f, 6.3f, 5.6f, 0f);
            public float flapDegrees = 45f;
            /// <summary>Nose axle (Blender y, z) and left main axle (Blender x, y, z).</summary>
            public Vector2 noseAxle = new(-6.026f, -1.447f);
            public Vector3 mainAxle = new(1.685f, 2.15f, -1.339f);
            public Action<Transform, List<AeroSurface>> aero;
            public Action<AircraftConfig> tuning;
            public Vector3 gunMuzzle, wingTip;
            public Vector3[] missileMounts;
            public float plumeRadius, plumeLength;
            /// <summary>Lights, aircraft space, right side (mirrored): navigation light, tail light, flashers, formation strips.</summary>
            public Vector3 navTip, tailLight, beaconTop, beaconBelly;
            public string formationNose = "";
            public Vector2 formNoseZ, formNoseY, formFinZ, formFinY;

            public string Art => ProjectSetup.Root + "/Art/Aircraft/" + name;
            public string Fbx => Art + "/" + name + ".fbx";
            public string BaseTex => Art + "/Textures/" + name + "_BaseColor.png";
            public string NormalTex => Art + "/Textures/" + name + "_Normal.png";
            public string MaterialDir => Art + "/Materials";
            public string PrefabPath => ProjectSetup.Root + "/Prefabs/Aircraft/" + name + ".prefab";
            public string ConfigPath => ProjectSetup.Root + "/Configurations/Aircraft/" + name + ".asset";
        }

        public static readonly AircraftSpec Hornet = new()
        {
            name = "FA18Inspired", displayName = "F/A-18-inspired", glass = new Color(0.04f, 0.06f, 0.07f, 0.35f),
            centreOfMass = CentreOfMass, enginePoint = new Vector3(0.60f, 8.15f, -0.19f),
            capsuleRadius = 0.81f, capsuleLength = 17.45f, capsuleCentreZ = 0.675f,
            noseAxle = new Vector2(-4.15f, 0.302f - GearHeight), mainAxle = new Vector3(1.685f, 2.22f, 0.41f - GearHeight),
            aero = HornetAero, tuning = ApplyFlightTuning, notes = HornetNotes,
            gunMuzzle = new Vector3(0f, 0.46f, 7.0f), wingTip = U(-6.36f, 3.9f, -0.2f),
            missileMounts = new[] { U(4.78f, 1.6f, -0.55f), U(-4.78f, 1.6f, -0.55f), U(3.5f, 1.0f, -0.45f), U(-3.5f, 1.0f, -0.45f) },
            plumeRadius = 0.42f, plumeLength = 5.5f,
            navTip = new Vector3(6.36f, -0.09f, -1.60f), tailLight = new Vector3(1.86f, 2.66f, -7.06f), beaconTop = new Vector3(0f, 0.85f, -0.30f), beaconBelly = new Vector3(0f, -0.94f, -3.90f),
            formationNose = "Jet_Nose", formNoseZ = new Vector2(6.65f, 7.50f), formNoseY = new Vector2(-0.10f, -0.17f), formFinZ = new Vector2(-6.30f, -5.60f), formFinY = new Vector2(1.95f, 1.95f),
        };

        /// <summary>Second aircraft (user request, 2026-12-22): F-22A Raptor. Public dimensions and performance figures, own
        /// airframe (build_f22.py), own all-display cockpit (build_cockpit_f22.py), internal bays, thrust vectoring and
        /// controlled post-stall flight. Asset names keep the earlier "F22Inspired" so GUIDs and scenes stay valid.</summary>
        public static readonly AircraftSpec Raptor = new()
        {
            name = "F22Inspired", displayName = "F-22A Raptor", glass = new Color(0.16f, 0.11f, 0.03f, 0.34f),
            centreOfMass = new Vector3(0f, -0.06f, -2.81f), enginePoint = new Vector3(0.715f, 8.27f, -0.11f),
            capsuleRadius = 0.80f, capsuleLength = 16.5f, capsuleCentreZ = 0.10f, radarY = -7.45f, partMassScale = 1.25f, partStrengthScale = 1.40f,
            cockpitFbx = ProjectSetup.Root + "/Art/Aircraft/F22Inspired/Cockpit/F22_Cockpit.fbx", glassCockpit = true, leaningHud = true, hud = (-3.0f, 4.6f, 2.3f, -1.5f), mainsFoldOutboard = true, brakesWithSurfaces = true, flapDegrees = 35f,
            noseAxle = new Vector2(-2.45f, -1.868f), mainAxle = new Vector3(1.615f, 3.57f, -1.760f),
            weaponBay = true, aero = RaptorAero, tuning = RaptorTuning,
            notes = "F-22A Raptor: 18.92 m long, 13.56 m span, 5.08 m high. Pitch thrust vectoring (±20°) and controlled post-stall flight to 60° AoA. " +
                    "Visual: F22Inspired.fbx, built by script in Blender (Aircraft_C_F22/build_f22.py, stations measured from a three-view drawing). Mass, thrust, fuel and limits follow " +
                    "public figures; aerodynamic coefficients are our own tuning, not validated aircraft data.",
            gunMuzzle = new Vector3(1.55f, 0.46f, 0.25f), wingTip = U(-6.7f, 5.3f, -0.14f),
            missileMounts = new[] { U(0.44f, 0.75f, -1.08f), U(-0.44f, 0.75f, -1.08f) },
            plumeRadius = 0.40f, plumeLength = 6.5f,
            navTip = new Vector3(6.80f, -0.15f, -4.60f), tailLight = new Vector3(2.76f, 2.70f, -7.42f), beaconTop = new Vector3(0f, 0.60f, -1.20f), beaconBelly = new Vector3(0f, -0.94f, 1.60f),
            formationNose = "Jet_Nose", formNoseZ = new Vector2(6.50f, 7.25f), formNoseY = new Vector2(0.09f, 0.03f), formFinZ = new Vector2(-6.45f, -5.65f), formFinY = new Vector2(1.95f, 1.95f),
        };

        public static readonly AircraftSpec[] Aircraft = { Hornet, Raptor };
        static AircraftSpec spec = Hornet;

        [MenuItem("AeroSim VR/Setup/Import F-22A Raptor")]
        public static void ImportRaptor() => Import(Raptor);

        const string HornetNotes =
            "Conventional twin-engine jet. Numerical defaults are provisional tuning inputs, not validated aircraft data. " +
                "Visual: FA18Inspired.fbx, airframe v2 built by script in Blender (build_airframe_v2.py) to F/A-18E/F-class " +
                "proportions (13.6 m span, 18.3 m length, 4.9 m height): wing root trailing edge 13.55 m from the nose, raked " +
                "intakes under the LEX, nozzles inside the stabilator tips. Uses the existing paint atlas (2K ASTC on Quest); " +
                "hinge pivots on ailerons, flaps, stabilators, rudders and canopy driven by ControlSurfaceRig. Model origin is the " +
                "fuselage datum; wheels touch down 2.10 m below it.";

        static AircraftConfig LoadConfig()
        {
            var c = AssetDatabase.LoadAssetAtPath<AircraftConfig>(spec.ConfigPath);
            if (c != null) return c;
            // a new aircraft starts from the first one's configuration; its tuning then overwrites what differs
            if (!AssetDatabase.CopyAsset(ConfigPath, spec.ConfigPath)) throw new InvalidOperationException("Missing " + ConfigPath);
            c = AssetDatabase.LoadAssetAtPath<AircraftConfig>(spec.ConfigPath);
            c.aircraftId = spec.name; c.displayName = spec.displayName;
            EditorUtility.SetDirty(c);
            return c;
        }

        static void HornetAero(Transform aero, List<AeroSurface> list)
        {
            float cant = 20f * Mathf.Deg2Rad;
            foreach (var (side, sx) in new[] { ("L", 1f), ("R", -1f) })   // Blender +X is the pilot's left
            {
                // stall 26/24° (was 20/18): LEX vortex lift keeps the wing working to higher AoA on this layout; the
                // outer panel stalls just above where the 26° limiter (2.5° fade) holds the jet, so a full pull doesn't porpoise
                // Flap effectiveness 0.2 (was 0.5, 2026-11-25f): full flap (45° rig) = +9° effective incidence on the
                // inboard panel (ΔCL ≈ 0.7 there), not +22.5°; with more flap drag the jet no longer "floats up".
                var inboard = Aero(aero, "Wing_Inboard_" + side, U(2.9f * sx, 1.16f, 0.07f), Vector3.up, 11.8f, 4.6f, 26f, 0.008f, 0.12f, "Flap_" + side, 0.2f);
                inboard.controlDrag = 0.12f;
                list.Add(inboard);
                list.Add(Aero(aero, "Wing_Outboard_" + side, U(5.30f * sx, 2.02f, -0.12f), Vector3.up, 5.2f, 4.2f, 24f, 0.008f, 0.14f, "Aileron_" + side, 0.55f));
                list.Add(Aero(aero, "Stabilator_" + side, U(2.45f * sx, 6.42f, -0.16f), Vector3.up, 5.2f, 3.8f, 16f, 0.008f, 0.12f, "Stabilator_" + side, 1f));
                // Canted fin: lift normal is perpendicular to the fin plane, pointing towards the aircraft's right.
                var finNormal = new Vector3(Mathf.Cos(cant), sx * Mathf.Sin(cant), 0f);
                list.Add(Aero(aero, "Fin_" + side, U(1.39f * sx, 5.06f, 1.42f), finNormal, 5.4f, 3.2f, 18f, 0.008f, 0.14f, "Rudder_" + side, 0.55f));
            }
            // Body/LEX lift in two halves (2026-12-10b): same total as the old single 14 m² section, but the half on the side
            // of a lost wing loses the lift the wing carried over onto the body (AddDamage linkedSurfaces).
            foreach (var (side, sx) in new[] { ("L", 1f), ("R", -1f) })
                list.Add(Aero(aero, "Body_LEX_" + side, U(0.70f * sx, -1.25f, 0.27f), Vector3.up, 7f, 2.4f, 35f, 0.025f, 0.16f, "", 0f));   // CD0 includes fuselage parasite drag
            // Fuselage side force (2026-12-10b): the forebody ahead of the centre of mass is directionally unstable, as on
            // any real fuselage, so the fins are what keeps the nose into the wind. With both fins gone the jet now yaws
            // away (it used to fly on unchanged); with one fin it stays (weakly) stable. Vertical "wing", lift normal +X.
            var bodySide = Aero(aero, "Body_Side", U(0f, -4.0f, 0.0f), Vector3.right, 4f, 2.0f, 30f, 0f, 0.05f, "", 0f);
            bodySide.damageDrag = 0f;
            list.Add(bodySide);
        }

        /// <summary>Sections from Aircraft_C_F22/airframe_layout.json (areas and quarter-chord points of each panel).
        /// The wing stalls late and the blended body keeps lifting: with thrust vectoring the jet can be held at high AoA.</summary>
        static void RaptorAero(Transform aero, List<AeroSurface> list)
        {
            float cant = 28f * Mathf.Deg2Rad;
            foreach (var (side, sx) in new[] { ("L", 1f), ("R", -1f) })
            {
                var inboard = Aero(aero, "Wing_Inboard_" + side, U(3.15f * sx, 2.44f, 0.06f), Vector3.up, 12.71f, 3.9f, 38f, 0.006f, 0.14f, "Flap_" + side, 0.2f);
                inboard.controlDrag = 0.12f;
                list.Add(inboard);
                list.Add(Aero(aero, "Wing_Outboard_" + side, U(5.31f * sx, 3.72f, -0.065f), Vector3.up, 7.53f, 3.7f, 36.5f, 0.006f, 0.16f, "Aileron_" + side, 0.45f));
                list.Add(Aero(aero, "Stabilator_" + side, U(3.06f * sx, 8.28f, -0.02f), Vector3.up, 5.90f, 3.4f, 26f, 0.006f, 0.14f, "Stabilator_" + side, 1f));
                var finNormal = new Vector3(Mathf.Cos(cant), sx * Mathf.Sin(cant), 0f);
                list.Add(Aero(aero, "Fin_" + side, U(2.07f * sx, 5.84f, 1.43f), finNormal, 7.99f, 2.9f, 30f, 0.006f, 0.14f, "Rudder_" + side, 0.45f));
            }
            foreach (var (side, sx) in new[] { ("L", 1f), ("R", -1f) })
                list.Add(Aero(aero, "Body_LEX_" + side, U(0.6f * sx, 1.45f, 0.15f), Vector3.up, 14f, 2.6f, 45f, 0.016f, 0.16f, "", 0f));
            var bodySide = Aero(aero, "Body_Side", U(0f, -2.75f, 0.15f), Vector3.right, 5f, 2.0f, 30f, 0f, 0.05f, "", 0f);
            bodySide.damageDrag = 0f;
            list.Add(bodySide);
        }

        static void RaptorTuning(AircraftConfig c)
        {
            ApplyFlightTuning(c);
            // clean with a 6 t fuel load (2026-12-25c, was full internal fuel, 8.2 t): full afterburner now gives about 1.3 times the weight
            c.massKg = 27100f; c.fuelKg = 6000f; c.inertiaKgM2 = new Vector3(415000f, 485000f, 72000f);
            c.postStallAoaDegrees = 60f; c.postStallStick = 0.92f; c.postStallRotationRate = 65f; c.postStallMomentPerPa = new Vector2(60f, 190f);
            c.thrustVectorRollDegrees = 12f; c.automaticFlaps = true;
            c.wingAreaSquareMetres = 78f;
            c.maxThrustPerEngineNewtons = 126000f; c.afterburnerThrustFactor = 1.38f;        // 174 kN with afterburner: the top of the public estimates
            c.thrustAtMachOne = 1.0f;
            c.spoolUpSeconds = 1.0f;
            c.maxPitchRateDegPerSec = 45f; c.maxRollRateDegPerSec = 200f; c.pitchRateKp = 0.07f;
            c.aoaLimitDegrees = 33f; c.aoaFadeDegrees = 4f; c.negativeAoaLimitDegrees = 12f;
            c.fcsGLimit = 9f; c.positiveGLimit = 12f; c.negativeGLimit = 6.5f; c.gLimiterGain = 0.30f;      // 2026-12-28: a hard pull with pedal reached 12.9 g and wore it out
            c.transonicDragAreaM2 = 1.3f; c.speedBrakeDragAreaM2 = 10f; c.groundSpoilerAreaM2 = 18f;
            c.thrustVectorDegrees = 20f; c.thrustVectorRate = 100f; c.sideslipFeedback = 0.07f; c.yawDamping = 0.05f; c.designConfirmed = true;
            c.maxBrakeTorqueNm = 38000f;
        }

        static AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectSetup.Root + "/Audio/" + name + ".wav");

        /// <summary>The team's cockpit and engine sound set, the same on every aircraft.</summary>
        static void AddAudio(GameObject root)
        {
            var a = root.AddComponent<AircraftAudio>();
            a.apuLoop = Clip("apu_run_loop"); a.engineStart = Clip("jet-start-and-idle"); a.engineStartMaxSeconds = 22f; a.engineIdleLoop = Clip("engine_idle_loop");
            a.afterburnerLoop = Clip("fx_afterburner_loop");
            var c = root.AddComponent<CockpitControlAudio>();
            c.switchOn = Clip("switch_toggle_on"); c.switchOff = Clip("switch_toggle_off"); c.guardOpen = Clip("guard_open"); c.guardClose = Clip("guard_close");
            c.buttonPress = Clip("button_press"); c.rockerClick = Clip("rocker_click");
            root.AddComponent<AirflowAudio>().airflowLoop = Clip("airflow_cockpit_loop");
            var w = root.AddComponent<WarningAudio>();
            w.stallLoop = Clip("stall_warning_loop"); w.masterCautionLoop = Clip("master_caution_loop"); w.crashImpact = Clip("crash_impact");
            var e = root.AddComponent<EnvironmentAudio>();
            e.ambienceLoop = Clip("airport_ambience_loop"); e.towerRadio = new[] { Clip("tower_radio") }.Where(x => x != null).ToArray();
            root.AddComponent<PressurizationAudio>().hissLoop = Clip("pressurization_hiss_loop");
        }

        /// <summary>The six displays of the glass cockpit: a drawing mesh, a title line and a text block just in front of each
        /// screen quad. Weapon and damage references are filled in by AddCombat.</summary>
        static void AddGlassDisplays(GameObject root, Transform ct, FlightModel flight, AircraftSystems systems)
        {
            var rt = root.transform;
            foreach (var (screen, page, alternate) in !spec.glassCockpit ? new[]
            {
                ("MFD_Left_Screen", GlassDisplay.Page.Map, GlassDisplay.Page.Stores), ("MFD_Right_Screen", GlassDisplay.Page.Systems, GlassDisplay.Page.Damage),
            } : new[]
            {
                ("PMFD_Screen", GlassDisplay.Page.Map, GlassDisplay.Page.Map), ("SMFD_L_Screen", GlassDisplay.Page.Engines, GlassDisplay.Page.Defence), ("SMFD_R_Screen", GlassDisplay.Page.Terrain, GlassDisplay.Page.Stores),
                ("SMFD_C_Screen", GlassDisplay.Page.Systems, GlassDisplay.Page.Damage), ("UFD_L_Screen", GlassDisplay.Page.Cautions, GlassDisplay.Page.Cautions), ("UFD_R_Screen", GlassDisplay.Page.Standby, GlassDisplay.Page.Standby),
                ("Readout_Screen", GlassDisplay.Page.Readout, GlassDisplay.Page.Readout),
            })
            {
                var sc = Find(ct, screen); var n = FaceNormal(sc, rt, Vector3.back); var f = new PanelFrame(n);
                var vs = sc.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => rt.InverseTransformPoint(sc.TransformPoint(v))).ToArray();
                Vector2 half = new((vs.Max(v => Vector3.Dot(v, f.U)) - vs.Min(v => Vector3.Dot(v, f.U))) * 0.5f, (vs.Max(v => Vector3.Dot(v, f.V)) - vs.Min(v => Vector3.Dot(v, f.V))) * 0.5f);
                var go = Child(ct, screen.Replace("_Screen", "_Display"), rt.InverseTransformPoint(PartCentre(sc)) + n * 0.0012f, OnFace(n, f.V)).gameObject;
                go.AddComponent<MeshFilter>(); var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = GameContent.DisplayMaterial();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                var g = go.AddComponent<GlassDisplay>(); g.page = page; g.alternate = alternate; g.flight = flight; g.systems = systems; g.aircraftFrame = rt; g.halfSize = half * 0.97f; g.pressRadius = half.y * 0.75f;
                bool readout = page == GlassDisplay.Page.Readout, small = screen.StartsWith("UFD") || readout; bool big = page == GlassDisplay.Page.Map && spec.glassCockpit;
                var green = new Color(0.62f, 1f, 0.68f);
                float line = half.y * (small ? 0.24f : big ? 0.10f : 0.12f);
                g.title = Text(go.transform, "Title", new Vector3(0f, half.y * (small ? 0.84f : 0.92f), -0.0012f), Quaternion.identity, line * 9f, TMPro.TextAlignmentOptions.Center, new Color(0.9f, 0.95f, 1f), new Vector2(half.x * 1.9f, line));
                bool top = page is GlassDisplay.Page.Readout or GlassDisplay.Page.Stores or GlassDisplay.Page.Systems or GlassDisplay.Page.Cautions;
                var box = new Vector2(half.x * 1.84f, half.y * (readout ? 1.96f : small ? 1.35f : 1.78f));
                var b = Text(go.transform, "Body", new Vector3(0f, half.y * (readout ? 0f : !small ? -0.06f : top ? -0.02f : -0.18f), -0.0012f), Quaternion.identity, line * 8f, top ? TMPro.TextAlignmentOptions.TopLeft : TMPro.TextAlignmentOptions.BottomLeft, green, box);
                b.enableAutoSizing = true; b.fontSizeMax = line * 8.5f; b.fontSizeMin = b.fontSizeMax * 0.45f; b.overflowMode = TMPro.TextOverflowModes.Truncate;
                if (readout) { b.enableAutoSizing = false; b.fontSize = half.y * 0.33f * 8.5f; b.verticalAlignment = TMPro.VerticalAlignmentOptions.Middle; b.lineSpacing = 0f; g.pressRadius = 0.001f; }
                g.body = b;
            }
        }

        /// <summary>Weapons, target identity, combat HUD, tactical page, bay doors, vectoring nozzles and exhaust effects.</summary>
        static void AddCombat(GameObject root)
        {
            var rt = root.transform;
            var flight = root.GetComponent<FlightModel>(); var systems = root.GetComponent<AircraftSystems>();
            var self = root.AddComponent<CombatTarget>();
            self.displayName = "PLAYER"; self.team = Team.Friendly; self.maxHealth = 160f; self.hitRadius = 5f; self.explosionSize = 30f;
            var w = root.AddComponent<WeaponSystem>();
            w.gunMuzzle = spec.gunMuzzle; w.missileMounts = spec.missileMounts;
            w.missileVisual = GameContent.MissilePrefab(); w.missileTrail = GameContent.TrailMaterial();
            w.gunLoop = Clip("fx_gun_loop"); w.lockTone = Clip("fx_lock_loop"); w.seekTone = Clip("fx_seek_loop"); w.launchWarning = Clip("fx_missile_warning_loop"); w.flareClip = Clip("fx_flare");
            root.AddComponent<ContextControls>().weapons = w;
            root.AddComponent<ControlHints>().textMaterial = HudTextMaterial();

            Transform Part(string n) => rt.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
            if (spec.weaponBay)
            {
                var bay = root.AddComponent<WeaponBayAnimator>(); bay.weapons = w;
                bay.doors = new[] { "BayDoor_LO", "BayDoor_LI", "BayDoor_RO", "BayDoor_RI", "SideBayDoor_L", "SideBayDoor_R" }.Select(n => Find(rt, n)).Select(d =>
                {
                    var axis = new[] { Vector3.right, Vector3.up, Vector3.forward }.OrderByDescending(l => Mathf.Abs(Vector3.Dot(d.TransformDirection(l), rt.forward))).First();
                    return new WeaponBayAnimator.Door { door = d, localAxis = axis * SwingSign(d, rt, rt.InverseTransformDirection(d.TransformDirection(axis)), d.name.StartsWith("Side") ? Mathf.Sign(rt.InverseTransformPoint(PartCentre(d)).x) * Vector3.right : Vector3.down), openDegrees = d.name.StartsWith("Side") ? 80f : 92f };
                }).ToArray();
            }
            var nozzles = new[] { Part("Nozzle_L"), Part("Nozzle_R") }.Where(t => t != null).ToArray();
            if (spec.weaponBay) flight.nozzleVisuals = nozzles;

            var hud = root.GetComponentInChildren<HudRenderer>(true);
            var ch = root.AddComponent<CombatHud>(); ch.weapons = w; ch.hud = hud;
            AddStations(root, w); AddArmPanel(root, w);
            var helmet = root.AddComponent<HelmetDisplay>(); helmet.flight = flight; helmet.systems = systems; helmet.weapons = w; helmet.hud = hud; helmet.combatHud = ch;
            helmet.lineMaterial = GameContent.VisorMaterial(); helmet.textMaterial = HudTextMaterial();
            root.AddComponent<OutsideView>().flight = flight;
            var session = root.AddComponent<AeroSimVR.Mission.SessionControls>(); session.boardMaterial = GameContent.BoardMaterial(); session.textMaterial = HudTextMaterial(); session.click = Clip("ui_click");

            foreach (var g in root.GetComponentsInChildren<GlassDisplay>(true)) { g.weapons = w; g.combatHud = ch; g.damage = root.GetComponent<AircraftDamage>(); }

            var fx = root.AddComponent<JetEffects>(); fx.flight = flight;
            var holder = Child(rt, "Effects", Vector3.zero, Quaternion.identity);
            fx.plumes = GameContent.AddPlumes(holder, spec);
            for (int i = 0; i < fx.plumes.Length && i < flight.nozzleVisuals.Length; i++)      // the flame swings with its nozzle
                if (flight.nozzleVisuals[i] != null) fx.plumes[i].SetParent(flight.nozzleVisuals[i], true);
            (fx.tipTrails, fx.contrails) = GameContent.AddTrails(holder, spec);
        }
    }
}
