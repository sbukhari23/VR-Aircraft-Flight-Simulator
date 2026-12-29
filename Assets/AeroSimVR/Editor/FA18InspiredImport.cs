using System;
using System.IO;
using System.Linq;
using AeroSimVR.Config;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit;
using Object = UnityEngine.Object;

namespace AeroSimVR.Editor
{
    /// <summary>
    /// Imports the Lab 08 Blender aircraft (real scale, hinge pivots baked in Blender) as the FA18Inspired visual,
    /// sets Quest-friendly import settings, builds URP materials, a prefab with a ControlSurfaceRig, and a review scene.
    /// </summary>
    public static partial class FA18InspiredImport
    {
        public const string Art = ProjectSetup.Root + "/Art/Aircraft/FA18Inspired";
        public const string Fbx = Art + "/FA18Inspired.fbx";
        public const string BaseTex = Art + "/Textures/FA18Inspired_BaseColor.png";
        /// <summary>Flight-test view distance (camera far clip ≈ this, linear fog FogStart → this). Was 2.2 km / 9 km fog.</summary>
        public const float ViewDistance = 40000f, FogStart = 15000f;   // 2026-12-10c: was 25 km / 6 km ("longer render")
        public static readonly Color SkyColour = new Color(0.58f, 0.70f, 0.80f);
        public const string NormalTex = Art + "/Textures/FA18Inspired_Normal.png";
        public const string MaterialDir = Art + "/Materials";
        public const string PrefabPath = ProjectSetup.Root + "/Prefabs/Aircraft/FA18Inspired.prefab";
        public const string ConfigPath = ProjectSetup.Root + "/Configurations/Aircraft/FA18Inspired.asset";
        public const string ReviewScene = ProjectSetup.Root + "/Scenes/AircraftReview_FA18Inspired.unity";
        public const string ValidationDir = ProjectSetup.Root + "/Validation";
        /// <summary>Distance from the model origin (fuselage datum) down to the wheel contact patch.</summary>
        public const float GearHeight = 2.10f;   // wheels touch down this far below the datum

        enum Kind { Aileron, Flap, Stabilator, Rudder, Canopy }

        [MenuItem("AeroSim VR/Setup/Import FA18-Inspired Aircraft")]
        public static void ImportAll() => Import(Hornet);

        /// <summary>Imports one aircraft (see FA18InspiredImport.Specs.cs) and writes its prefab and configuration.</summary>
        public static void Import(AircraftSpec aircraft)
        {
            spec = aircraft;
            ProjectSetup.Folder(spec.MaterialDir);
            ProjectSetup.Folder(ProjectSetup.Root + "/Prefabs/Aircraft");
            ConfigureTextures();
            var paint = PaintMaterial();
            var glass = GlassMaterial();
            ConfigureModel(paint, glass);
            ConfigureCockpitModel();
            var prefab = BuildPrefab();
            AssignConfig(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log("[AeroSim] " + spec.name + " aircraft imported: " + spec.PrefabPath);
        }

        [MenuItem("AeroSim VR/Setup/Build FA18-Inspired Review Scene")]
        public static void BuildReviewSceneMenu() => BuildReviewScene(false);

        /// <summary>Batch-mode entry point: -executeMethod AeroSimVR.Editor.FA18InspiredImport.RunFromCommandLine</summary>
        public static void RunFromCommandLine()
        {
            try
            {
                ImportAll();
                BuildReviewScene(true);
                BuildFlightTestScene();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static void ConfigureTextures()
        {
            Texture(spec.BaseTex, false);
            Texture(spec.NormalTex, true);
        }

        static void Texture(string path, bool normal)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path)
                     ?? throw new InvalidOperationException("Missing texture " + path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            ti.maxTextureSize = 4096;
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 2048;          // Quest memory budget; desktop keeps 4K
            android.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }

        static Material LitMaterial(string name)
        {
            string path = spec.MaterialDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? throw new InvalidOperationException("URP Lit shader is unavailable.");
            m = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material PaintMaterial()
        {
            var m = LitMaterial(spec.name + "_Paint");
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(spec.BaseTex);
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(spec.NormalTex);
            m.SetTexture("_BaseMap", baseMap);
            m.mainTexture = baseMap;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_Metallic", 0.08f);
            m.SetFloat("_Smoothness", 0.30f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material GlassMaterial()
        {
            var m = LitMaterial(spec.name + "_Glass");
            m.SetColor("_BaseColor", spec.glass);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_Surface", 1f);   // transparent
            m.SetFloat("_Blend", 0f);     // alpha
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void ConfigureCockpitModel()
        {
            if (!(AssetImporter.GetAtPath(spec.cockpitFbx) is ModelImporter mi)) return;
            mi.globalScale = 1f; mi.useFileScale = true; mi.preserveHierarchy = true;
            mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false;
            mi.animationType = ModelImporterAnimationType.None; mi.importAnimation = false;
            mi.importNormals = ModelImporterNormals.Import; mi.isReadable = false; mi.generateSecondaryUV = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.SaveAndReimport();
        }

        static void ConfigureModel(Material paint, Material glass)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(spec.Fbx)
                     ?? throw new InvalidOperationException("Missing model " + spec.Fbx);
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.preserveHierarchy = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = false;
            mi.importBlendShapes = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk; // matches Blender's MikkTSpace bake
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.isReadable = false;
            mi.generateSecondaryUV = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Jet_Paint"), paint);
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Jet_Glass"), glass);
            mi.SaveAndReimport();
        }

        static Transform Find(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)
            ?? throw new InvalidOperationException("Model is missing part " + name);

        /// <summary>Local-space centre of a part's mesh, in world space.</summary>
        public static Vector3 PartCentre(Transform part)
        {
            var mf = part.GetComponent<MeshFilter>();
            return mf != null && mf.sharedMesh != null ? part.TransformPoint(mf.sharedMesh.bounds.center) : part.position;
        }

        /// <summary>
        /// Picks the part's local axis that lies along the hinge (pivots were aligned to the hinge in Blender),
        /// then signs it so a positive angle moves the surface in the wanted direction.
        /// </summary>
        static Vector3 HingeAxis(Transform part, Transform root, Vector3 hingeDirRoot, Func<Vector3, float> wanted)
        {
            var hingeWorld = root.TransformDirection(hingeDirRoot);
            var axis = new[] { Vector3.right, Vector3.up, Vector3.forward }
                .OrderByDescending(l => Mathf.Abs(Vector3.Dot(part.TransformDirection(l), hingeWorld))).First();
            var p = PartCentre(part) - part.position;
            var moved = Quaternion.AngleAxis(5f, part.TransformDirection(axis)) * p - p;
            return wanted(root.InverseTransformDirection(moved)) >= 0 ? axis : -axis;
        }

        static GameObject BuildPrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(spec.Fbx);
            var root = new GameObject(spec.name);
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "Model";
                var rig = root.AddComponent<ControlSurfaceRig>();
                rig.pilotEye = Find(root.transform, "PilotEye");
                var parts = new (string name, Kind kind)[]
                {
                    ("Aileron_L", Kind.Aileron), ("Aileron_R", Kind.Aileron),
                    ("Flap_L", Kind.Flap), ("Flap_R", Kind.Flap),
                    ("Stabilator_L", Kind.Stabilator), ("Stabilator_R", Kind.Stabilator),
                    ("Rudder_L", Kind.Rudder), ("Rudder_R", Kind.Rudder),
                    ("Jet_Canopy", Kind.Canopy),
                };
                rig.surfaces = parts.Select(x => Surface(root.transform, Find(root.transform, x.name), x.kind)).ToArray();
                var commands = root.AddComponent<AircraftCommandBuffer>();
                var input = root.AddComponent<ControllerFlightInput>();
                input.rig = rig;
                input.commands = commands;
                AddFlightPhysics(root, rig, commands);
                AddCockpit(root, commands);
                AddDamage(root);
                AddCombat(root);
                AddLights(root);
                AddGroundDetail(root);
                AddAudio(root);
                return PrefabUtility.SaveAsPrefabAsset(root, spec.PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        public const string CockpitFbx = Art + "/Cockpit/FA18Inspired_Cockpit.fbx";

        /// <summary>Blender aircraft coordinates (nose -Y, up +Z, pilot's left +X) to Unity aircraft-local.</summary>
        static Vector3 U(float bx, float by, float bz) => new(-bx, bz, -by);

        static Transform Child(Transform parent, string name, Vector3 localPos, Quaternion localRot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = localRot;
            return t;
        }

        static AeroSurface Aero(Transform parent, string name, Vector3 pos, Vector3 liftNormal, float area, float slope,
                                float stallDeg, float cd0, float k, string control, float tau)
        {
            var t = Child(parent, name, pos, Quaternion.LookRotation(Vector3.forward, liftNormal));
            var s = t.gameObject.AddComponent<AeroSurface>();
            s.areaSquareMetres = area; s.liftSlope = slope; s.stallAngleDegrees = stallDeg;
            s.zeroLiftDrag = cd0; s.inducedDragFactor = k; s.controlLabel = control; s.controlEffectiveness = tau;
            return s;
        }

        /// <summary>OFF tilt of every 2-position toggle mesh (build_cockpit_v5.py TOGGLE_REST); ON is the mirror image.</summary>
        public const float ToggleRestDegrees = 25f;

        /// <summary>
        /// Cockpit scale baked into the cockpit FBX about the pilot eye (build_cockpit_v5.py COCKPIT_SCALE): label
        /// offsets, font sizes, lever travel and HUD size authored at full size are multiplied by it. 1.0 since the
        /// real-dimension cockpit (0.50 m seat, 25 cm consoles, 1.09 m between walls); it was 0.85 for one build.
        /// </summary>
        public const float CockpitScale = 1.0f;
        /// <summary>Compact MFDs (build_cockpit_v5.py mfd(): bezel 0.22 m, screen 0.16 m).</summary>
        const float MfdScale = 0.74f;   // = mfd() k in build_cockpit_v5.py (0.86 before the 3/4-width cockpit, 2026-11-25b)
        static float K(float metres) => metres * CockpitScale;

        /// <summary>Scale of the Lab 08 gear legs (kept from the earlier resize); wheel radii and GearHeight use it.</summary>
        public const float AirframeScale = 1.08f;

        /// <summary>
        /// Centre of mass in Unity aircraft space for airframe v2: 0.8 m ahead of the neutral point of the aero sections
        /// (≈2.12 m aft of the datum in Blender y). The earlier 1.6 m margin left the stabilators unable to reach the
        /// 7.5 g FCS limit; 0.8 m keeps positive static stability, ~10 % of the weight on the nose wheel.
        /// </summary>
        // 2026-12-25: -1.35 with the airframe drawn after the three-view (neutral point ≈1.90 m aft of the datum, same 0.55 m margin).
        // 2026-11-25b: -1.32 -> -1.57 (static margin ≈0.8 -> ≈0.55 m). With 0.8 m the tail ran out of authority at
        // 22-23° AoA and a full pull porpoised back to 17°; now it settles at the 26° limiter (≈25°) without overshoot.
        public static Vector3 CentreOfMass => new(0f, 0f, -1.35f);

        /// <summary>
        /// Rigidbody, aerodynamic sections, engines, wheels and simple colliders for airframe v2
        /// (Aircraft_B_Fighter/build_airframe_v2.py; points are Blender coordinates from its airframe_layout.json and
        /// planform functions, converted with U()). Quarter-chord points of the mean chord of each panel are the
        /// aerodynamic centres. Coefficients and areas are unchanged first-pass tuning values (wing panels ≈ 34 m² plus
        /// LEX; see Documentation/ARCHITECTURE.md).
        /// </summary>
        static void AddFlightPhysics(GameObject root, ControlSurfaceRig rig, AircraftCommandBuffer commands)
        {
            var config = LoadConfig();
            var body = root.AddComponent<Rigidbody>();
            body.mass = config != null ? config.massKg : 15000f;
            var flight = root.AddComponent<FlightModel>();
            flight.config = config;
            flight.commands = commands;
            flight.rig = rig;
            var aero = Child(root.transform, "Aerodynamics", Vector3.zero, Quaternion.identity);
            var list = new System.Collections.Generic.List<AeroSurface>();
            spec.aero(aero, list);
            flight.surfaces = list.ToArray();

            var engines = Child(root.transform, "Engines", Vector3.zero, Quaternion.identity);
            flight.engines = new[]
            {
                new EngineModel { name = "Engine_L", nozzle = Child(engines, "Thrust_L", U(spec.enginePoint.x, spec.enginePoint.y, spec.enginePoint.z), Quaternion.identity) },
                new EngineModel { name = "Engine_R", nozzle = Child(engines, "Thrust_R", U(-spec.enginePoint.x, spec.enginePoint.y, spec.enginePoint.z), Quaternion.identity) },
            };

            var wheels = Child(root.transform, "Wheels", Vector3.zero, Quaternion.identity);
            WheelCollider Wheel(string name, Vector3 axle, float radius, float spring, float damper)
            {
                const float travel = 0.25f;
                var t = Child(wheels, name, axle + Vector3.up * travel * 0.5f, Quaternion.identity);
                var wc = t.gameObject.AddComponent<WheelCollider>();
                wc.radius = radius; wc.suspensionDistance = travel; wc.mass = 60f; wc.wheelDampingRate = 0.05f;
                wc.suspensionSpring = new JointSpring { spring = spring, damper = damper, targetPosition = 0.5f };
                var fwd = wc.forwardFriction; fwd.stiffness = 1.6f; wc.forwardFriction = fwd;
                var sideF = wc.sidewaysFriction; sideF.stiffness = 1.2f; wc.sidewaysFriction = sideF;
                return wc;
            }
            // Axles: the Lab 08 legs moved with the v2 airframe (nose +0.40 m aft, mains +0.80 m aft).
            flight.noseWheel = Wheel("Wheel_Nose", U(0f, spec.noseAxle.x, spec.noseAxle.y), 0.28f * AirframeScale, 250000f, 30000f);
            flight.mainWheels = new[]
            {
                Wheel("Wheel_Main_L", U(spec.mainAxle.x, spec.mainAxle.y, spec.mainAxle.z), 0.38f * AirframeScale, 650000f, 70000f),
                Wheel("Wheel_Main_R", U(-spec.mainAxle.x, spec.mainAxle.y, spec.mainAxle.z), 0.38f * AirframeScale, 650000f, 70000f),
            };

            // Fuselage capsule only; wings, stabilators and fins get their own colliders on the breakable parts
            // (AddDamage), so an impact can be traced to a part and the collider leaves with it when it separates.
            var colliders = Child(root.transform, "Colliders", Vector3.zero, Quaternion.identity);
            var fus = colliders.gameObject.AddComponent<CapsuleCollider>();       // nose y -9.40 to nozzles y 8.05
            fus.direction = 2; fus.radius = spec.capsuleRadius; fus.height = spec.capsuleLength; fus.center = new Vector3(0f, 0f, spec.capsuleCentreZ);
        }

        /// <summary>
        /// Breakable structure (2026-12-10): inner wings Jet_Wing_L/R (carrying the flap, the folding outer wing with its
        /// aileron and tip rail, and the inboard aero section), outer wings WingFold_L/R, stabilators and fins
        /// Jet_Fin_L/R (carrying the rudder and the fin aero section). split_breakables.py splits the wing and fin
        /// panels out of the fuselage mesh in Blender. Each part gets a box collider fitted to its mesh.
        /// </summary>
        static void AddDamage(GameObject root)
        {
            SplitParts(root);
            var rt = root.transform;
            var all = rt.GetComponentsInChildren<Transform>(true);
            Transform MeshPart(string n) => all.FirstOrDefault(t => t.name == n && t.GetComponent<MeshFilter>() != null)
                                            ?? throw new InvalidOperationException("Model is missing mesh part " + n);
            AeroSurface AeroPart(string n) => rt.GetComponentsInChildren<AeroSurface>(true).FirstOrDefault(a => a.name == n)
                                              ?? throw new InvalidOperationException("Missing aero section " + n);
            BreakablePart Make(Transform t, string display, float mass, float ultimateG, float maxQ, float impact, float stub, params AeroSurface[] aero)
            {
                var mf = t.GetComponent<MeshFilter>();
                var box = t.gameObject.AddComponent<BoxCollider>();
                box.center = mf.sharedMesh.bounds.center; box.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.08f);
                var p = t.gameObject.AddComponent<BreakablePart>();
                p.massKg = mass; p.ultimateLoadFactor = ultimateG; p.maxDynamicPressure = maxQ * Mathf.Sqrt(spec.partStrengthScale); p.impactBreakSpeed = impact;
                p.surfaces = aero; p.displayName = display; p.stubDragArea = stub;
                return p;
            }
            // Control surface: weakens / jams with damage; when lost, its host section loses its control and area share.
            BreakablePart Control(string mesh, string display, float mass, float maxQ, float share, AeroSurface host)
            {
                var p = Make(MeshPart(mesh), display, mass, 0f, maxQ, 5.5f, 0.04f);
                p.controlLabel = mesh; p.linkedSurfaces = new[] { host }; p.linkedAreaShare = share;
                return p;
            }
            float m = spec.partMassScale, g = spec.partStrengthScale;
            // Covers, slats and tips (2026-12-24). Their mass comes out of the panel they are cut from. Covers are triggers: the
            // body behind them takes the contact; rounds and blast use their boxes all the same.
            BreakablePart Small(string mesh, string display, float mass, float maxQ, float impact, float stub, float fragility, bool cover = true)
            {
                var p = Make(MeshPart(mesh), display, mass, 0f, maxQ, impact, stub);
                p.fragility = fragility; p.GetComponent<BoxCollider>().isTrigger = cover; return p;
            }
            BreakablePart Link(BreakablePart p, AeroSurface to, float area, float stall) { p.linkedSurfaces = new[] { to }; p.linkedAreaShare = area; p.linkedStallLoss = stall; return p; }
            var parts = new System.Collections.Generic.List<BreakablePart>();
            foreach (var tag in new[] { "L", "R" })
            {
                var wing = MeshPart("Jet_Wing_" + tag);
                var fold = MeshPart("WingFold_" + tag);
                var fin = MeshPart("Jet_Fin_" + tag);
                // Re-parent so a separated inner wing takes everything mounted on it (identity local transforms: the
                // Blender parts all sit at the aircraft origin, so rest poses and hinge axes are unchanged).
                MeshPart("Flap_" + tag).SetParent(wing, true);
                fold.SetParent(wing, true);
                foreach (var t in all.Where(t => t.name == $"Store_Rad{tag}2" || t.name.StartsWith("Store_Agm" + tag))) t.SetParent(wing, true);
                var inboard = AeroPart("Wing_Inboard_" + tag); inboard.transform.SetParent(wing, true);
                MeshPart("Rudder_" + tag).SetParent(fin, true);
                var finAero = AeroPart("Fin_" + tag); finAero.transform.SetParent(fin, true);
                // The stabilator aero section stays put: it must not rotate with the all-moving surface (its control
                // angle is already applied through controlEffectiveness); it is switched off when the stabilator goes.
                // 2026-12-10b: flaps, ailerons and rudders are parts of their own (masses moved out of their panels;
                // totals unchanged). Flutter limits: control surfaces 112-120 kPa, tail 110, wing 125-130.
                var outboard = AeroPart("Wing_Outboard_" + tag);
                var aileron = Control("Aileron_" + tag, tag + " AILERON", 60f * m, 118000f, 0.18f, outboard);
                var flap = Control("Flap_" + tag, tag + " FLAP", 110f * m, 120000f, 0.2f, inboard);
                var rudder = Control("Rudder_" + tag, tag + " RUDDER", 45f * m, 112000f, 0.25f, finAero);
                var slat = Link(Small("Slat_" + tag, tag + " SLAT", 45f * m, 126000f, 6f, 0.06f, 1.6f), inboard, 0.05f, 0.25f);
                var slatOuter = Link(Small("SlatOuter_" + tag, tag + " OUTER SLAT", 30f * m, 123000f, 6f, 0.05f, 1.7f), outboard, 0.06f, 0.25f);
                var wingTip = Link(Small("WingTip_" + tag, tag + " WING TIP", 25f * m, 0f, 6f, 0.05f, 1.5f, false), outboard, 0.08f, 0.05f);
                var outer = Make(fold, tag + " OUTER WING", 235f * m, 16f * g, 125000f, 6.5f, 0.35f, outboard);
                outer.children = new[] { aileron, slatOuter, wingTip };
                var inner = Make(wing, tag + " WING", 745f * m, 13.5f * g, 130000f, 8f, 1.4f, inboard);
                inner.children = new[] { outer, flap, slat };
                // the wing's lift carried over onto the body goes with it
                inner.linkedSurfaces = new[] { AeroPart("Body_LEX_" + tag) }; inner.linkedAreaShare = 0.4f;
                var finTip = Link(Small("FinTip_" + tag, tag + " FIN TIP", 30f * m, 114000f, 6f, 0.05f, 1.5f, false), finAero, 0.15f, 0.05f);
                var finPart = Make(fin, tag + " FIN", 145f * m, 0f, 110000f, 6f, 0.3f, finAero);
                finPart.children = new[] { rudder, finTip };
                var stabAero = AeroPart("Stabilator_" + tag);
                var stabTip = Link(Small("StabTip_" + tag, tag + " STAB TIP", 45f * m, 0f, 6f, 0.05f, 1.5f, false), stabAero, 0.2f, 0.05f);
                var stab = Make(MeshPart("Stabilator_" + tag), tag + " STAB", 205f * m, 0f, 110000f, 6f, 0.25f, stabAero);
                stab.children = new[] { stabTip };
                parts.Add(inner); parts.Add(outer); parts.Add(flap); parts.Add(aileron); parts.Add(slat); parts.Add(slatOuter); parts.Add(wingTip);
                parts.Add(stab); parts.Add(stabTip); parts.Add(finPart); parts.Add(rudder); parts.Add(finTip);
                // body, one side: intake lip and nozzle cost thrust, the LEX (chine shoulder) carries lift
                int engine = tag == "L" ? 0 : 1;
                var intake = Small("Intake_" + tag, tag + " INTAKE", 120f * m, 0f, 9f, 0.25f, 0.9f); intake.engineIndex = engine; intake.engineLoss = 0.3f; parts.Add(intake);
                var nozzle = Small("Nozzle_" + tag, tag + " NOZZLE", 160f * m, 0f, 9f, 0.15f, 0.9f); nozzle.engineIndex = engine; nozzle.engineLoss = 0.45f; parts.Add(nozzle);
                parts.Add(Link(Small("Lex_" + tag, tag + (spec.glassCockpit ? " SHOULDER" : " LEX"), 70f * m, 0f, 8f, 0.15f, 1.2f), AeroPart("Body_LEX_" + tag), 0.3f, 0.2f));
                var deck = Small("EngineDeck_" + tag, tag + " ENG COVER", 55f * m, 0f, 8f, 0.12f, 1.4f); deck.coversSystems = true; parts.Add(deck);
            }
            var damage = root.AddComponent<AircraftDamage>();
            damage.parts = parts.ToArray();
            damage.fuselageColliders = rt.Find("Colliders").GetComponents<Collider>();
            // Bare metal on tarmac: low friction, so a belly landing slides for several hundred metres.
            const string skinPath = "Assets/AeroSimVR/Materials/JetSkin.physicMaterial";
            var skin = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(skinPath);
            if (skin == null) { skin = new PhysicsMaterial("JetSkin"); AssetDatabase.CreateAsset(skin, skinPath); }
            skin.dynamicFriction = 0.28f; skin.staticFriction = 0.4f; skin.bounciness = 0f; skin.frictionCombine = PhysicsMaterialCombine.Minimum; EditorUtility.SetDirty(skin);
            // Nose and tail sections that can break off (aircraft with split sections)
            BreakablePart nose = null, tail = null;
            var radome = Small("Jet_Radome", "RADOME", 90f, 0f, 11f, 0.35f, 1.3f, false); parts.Add(radome);
            var spine = Small("Jet_Spine", "SPINE", 85f * m, 0f, 9f, 0.15f, 1.3f); spine.coversSystems = true; parts.Add(spine);
            var belly = Small("BellyPanel", "BELLY PANEL", 60f * m, 0f, 7f, 0.12f, 1.4f); belly.coversSystems = belly.belly = true; parts.Add(belly);
            var canopy = Small("Jet_Canopy", "CANOPY", 95f, 0f, 9f, 0.28f, 1.2f); canopy.isCanopy = true; canopy.maxOpenPressure = 3400f; parts.Add(canopy);   // open above 75 m/s: gone
            // hangs lowest: a landing with the gear up tears it off and the jet slides on its belly
            if (all.Any(t => t.name == "Drop_Tank")) parts.Add(Small("Drop_Tank", "DROP TANK", 190f, 0f, 3.5f, 0.05f, 1.3f, false));
            foreach (var (door, label) in new[] { ("BayDoor_LO", "L BAY DOOR A"), ("BayDoor_LI", "L BAY DOOR B"), ("BayDoor_RI", "R BAY DOOR B"), ("BayDoor_RO", "R BAY DOOR A"), ("SideBayDoor_L", "L SIDE DOOR"), ("SideBayDoor_R", "R SIDE DOOR") })
                if (all.Any(t => t.name == door)) { var d = Small(door, label, 35f, 0f, 7f, 0.05f, 1.6f); d.maxOpenPressure = 95000f; parts.Add(d); }
            if (all.Any(t => t.name == "Jet_Nose")) { nose = Make(MeshPart("Jet_Nose"), "NOSE", 560f, 0f, 0f, 9f, 0.5f); nose.bodySection = true; nose.children = new[] { radome }; parts.Add(nose); }
            if (all.Any(t => t.name == "Jet_Tail"))
            {
                var t = MeshPart("Jet_Tail");
                foreach (var n in new[] { "Jet_Fin_L", "Jet_Fin_R", "Stabilator_L", "Stabilator_R", "Nozzle_L", "Nozzle_R" }) all.First(x => x.name == n).SetParent(t, true);
                tail = Make(t, "TAIL", spec.glassCockpit ? 3660f : 2900f, 0f, 0f, 10f, 0.9f); tail.carriesEngines = tail.bodySection = true;
                tail.children = parts.Where(p => p.name.StartsWith("Jet_Fin_") || p.name.StartsWith("Stabilator_") || p.name.StartsWith("Nozzle_") || p.name.StartsWith("EngineDeck_")).ToArray();
                parts.Add(tail);
            }
            damage.parts = parts.ToArray();
            // what the break looks like: every part whose border it shares with its host gets a torn edge (not the canopy: it sits on a sill)
            foreach (var p in parts.Where(p => !p.IsControlSurface && !p.isCanopy))
            {
                var host = p.transform.parent != null ? p.transform.parent.GetComponentInParent<MeshFilter>() : null;
                if (host == null || !TornEdges(rt, p.GetComponent<MeshFilter>(), host, out var onPart, out var onHost)) continue;
                p.tornPart = onPart; p.tornHole = onHost; p.tornHost = host.transform; p.tornMaterial = GameContent.PropMaterial();
            }
            var inside = root.AddComponent<AircraftInternals>();
            inside.bodyNose = new Vector3(0f, 0f, spec.capsuleCentreZ + spec.capsuleLength * 0.5f - 1f); inside.bodyTail = new Vector3(0f, 0f, spec.capsuleCentreZ - spec.capsuleLength * 0.5f + 0.5f);
            inside.bodyRadius = spec.glassCockpit ? 1.25f : 1.05f; inside.tail = tail;
            BreakablePart P(string n) => parts.First(p => p.name == n);
            var list = new System.Collections.Generic.List<AircraftInternals.Component>();
            void Inside(string name, AircraftInternals.Kind kind, int index, Vector3 a, Vector3 b, float r, float hit, BreakablePart part = null) =>
                list.Add(new AircraftInternals.Component { displayName = name, kind = kind, index = index, a = a, b = b, radius = r, hitDamage = hit, inside = part });
            float ex = spec.enginePoint.x, ez = spec.enginePoint.z, ey = spec.enginePoint.y, k = spec.glassCockpit ? 1f : 0.82f;
            Inside("ENG 1", AircraftInternals.Kind.Engine, 0, U(ex, ey - 5.2f, ez), U(ex, ey - 0.6f, ez), 0.50f, 0.16f);
            Inside("ENG 2", AircraftInternals.Kind.Engine, 1, U(-ex, ey - 5.2f, ez), U(-ex, ey - 0.6f, ez), 0.50f, 0.16f);
            Inside("FWD TANK", AircraftInternals.Kind.FuelTank, 0, U(0f, -2.4f, 0.25f), U(0f, -0.9f, 0.25f), 0.55f, 0.11f);
            Inside("AFT TANK", AircraftInternals.Kind.FuelTank, 0, U(0f, 0.4f, 0.25f), U(0f, 2.8f, 0.2f), 0.60f, 0.11f);
            foreach (var (tag, sx) in new[] { ("L", 1f), ("R", -1f) })
                Inside(tag + " TANK", AircraftInternals.Kind.FuelTank, 0, U(2.5f * sx * k, spec.glassCockpit ? 2.4f : 0.6f, 0.05f), U(4.0f * sx * k, spec.glassCockpit ? 3.5f : 2.0f, 0f), 0.60f, 0.12f, P("Jet_Wing_" + tag));
            Inside("HYD A", AircraftInternals.Kind.Hydraulics, 0, U(0.85f, 3.0f, 0.1f), U(1.1f, 6.5f, 0f), 0.22f, 0.30f);
            Inside("HYD B", AircraftInternals.Kind.Hydraulics, 1, U(-0.85f, 3.0f, 0.1f), U(-1.1f, 6.5f, 0f), 0.22f, 0.30f);
            Inside("FLCS", AircraftInternals.Kind.FlightComputer, 0, U(0.25f, -5.7f, -0.2f), U(-0.25f, -5.7f, -0.2f), 0.24f, 0.28f);
            Inside("GEN", AircraftInternals.Kind.Generator, 0, U(0.4f, 3.3f, -0.4f), U(-0.4f, 3.3f, -0.4f), 0.24f, 0.32f);
            Inside("RADAR", AircraftInternals.Kind.Radar, 0, U(0f, spec.radarY, spec.glassCockpit ? -0.12f : -0.28f), U(0f, spec.radarY + 1.1f, spec.glassCockpit ? -0.05f : -0.20f), 0.34f, 0.30f, radome);
            Vector3 gun = spec.gunMuzzle; Inside("GUN", AircraftInternals.Kind.Gun, 0, gun, gun - Vector3.forward * 1.9f, 0.20f, 0.35f);
            Vector3 n0 = U(0f, spec.noseAxle.x, -0.45f), m0 = U(spec.mainAxle.x, spec.mainAxle.y, -0.42f), m1 = U(-spec.mainAxle.x, spec.mainAxle.y, -0.42f);
            Inside("NOSE GEAR", AircraftInternals.Kind.GearLeg, 0, n0, n0 + Vector3.forward * 0.8f, 0.16f, 0.30f);
            Inside("L GEAR", AircraftInternals.Kind.GearLeg, 1, m0, m0 + Vector3.up * 0.3f, 0.18f, 0.30f);
            Inside("R GEAR", AircraftInternals.Kind.GearLeg, 2, m1, m1 + Vector3.up * 0.3f, 0.18f, 0.30f);
            inside.components = list.ToArray();
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) if (c is not WheelCollider && !c.isTrigger) c.sharedMaterial = skin;
        }

        public const string HudGlassMaterialPath = ProjectSetup.Root + "/Materials/HUD_GlassTint.mat";

        static Material UnlitMaterial(string path, Color c)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            m.SetColor("_BaseColor", c);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        public const string HudOverlayMaterialPath = ProjectSetup.Root + "/Materials/HUD_SymbologyOverlay.mat";
        public const string HudTextMaterialPath = ProjectSetup.Root + "/Materials/HUD_TextOverlay.mat";

        /// <summary>HUD line material: AeroSim/HudOverlay (unlit, ZTest Always, overlay queue) for the collimated HUD.</summary>
        static Material HudOverlayMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(HudOverlayMaterialPath);
            if (m == null)
            {
                m = new Material(Shader.Find("AeroSim/HudOverlay") ?? throw new InvalidOperationException("AeroSim/HudOverlay shader missing")) { name = "HUD_SymbologyOverlay" };
                AssetDatabase.CreateAsset(m, HudOverlayMaterialPath);
            }
            m.SetColor("_BaseColor", new Color(0.35f, 1f, 0.45f, 1f));
            m.renderQueue = 4000;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>HUD text: a copy of the default TMP font material on TMP's overlay SDF shader (ZTest Always), drawn
        /// after the HUD lines. 2026-12-10: the default font material uses "TextMeshPro/Mobile/Distance Field", which has
        /// no _ZTestMode property, so the far (40 m) HUD text was depth-tested and every label below the horizon
        /// (G / Mach / AoA, gear and flap status, warnings) was hidden behind the jet's own nose.</summary>
        static Material HudTextMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(HudTextMaterialPath);
            if (m == null)
            {
                m = new Material(TMPro.TMP_Settings.defaultFontAsset.material) { name = "HUD_TextOverlay" };
                AssetDatabase.CreateAsset(m, HudTextMaterialPath);
            }
            var overlay = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay") ?? Shader.Find("TextMeshPro/Distance Field Overlay");
            if (overlay != null && m.shader != overlay) m.shader = overlay;
            if (m.HasProperty("_ZTestMode")) m.SetFloat("_ZTestMode", (float)CompareFunction.Always);
            m.renderQueue = 4001;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The same letters for the HUD itself, cut at the edge of the combiner glass (2026-12-27). Everything else that is
        /// drawn on top (visor, boards, radio) keeps <see cref="HudTextMaterial"/>, which knows no glass.</summary>
        static Material HudGlassTextMaterial()
        {
            const string path = ProjectSetup.Root + "/Materials/HUD_TextGlass.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path); var shader = Shader.Find("AeroSim/HudText") ?? throw new InvalidOperationException("AeroSim/HudText shader missing");
            if (m == null) { m = new Material(TMPro.TMP_Settings.defaultFontAsset.material) { name = "HUD_TextGlass" }; AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.renderQueue = 4001; EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Half size of a mesh's vertices in another transform's local XY (the HUD glass in the HUD frame).</summary>
        static Vector2 MeasureHalfExtents(Transform part, Transform frame, Vector2 fallback)
        {
            var mf = part != null ? part.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3) return fallback;
            Vector2 h = Vector2.zero;
            Vector3 c = frame.InverseTransformPoint(part.GetComponent<Renderer>().bounds.center);
            foreach (var v in mf.sharedMesh.vertices)
            {
                Vector3 l = frame.InverseTransformPoint(part.TransformPoint(v)) - c;
                h = Vector2.Max(h, new Vector2(Mathf.Abs(l.x), Mathf.Abs(l.y)));
            }
            return h.x > 0.01f && h.y > 0.01f ? h : fallback;
        }

        /// <summary>
        /// A combiner that leans back (F-22A, about 27 degrees): the symbols are laid out on an upright plane, so circles stay
        /// round, and are clipped by the outline of the real glass in its own plane.
        /// </summary>
        static void FitLeaningGlass(AeroSimVR.Avionics.HudRenderer hud, Transform glass, Transform rt, Transform ct, Transform seatEye, Vector3 glassN)
        {
            var verts = glass.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => rt.InverseTransformPoint(glass.TransformPoint(v))).ToArray();
            Vector3 centre = (verts.Aggregate(Vector3.Min) + verts.Aggregate(Vector3.Max)) * 0.5f, eye = rt.InverseTransformPoint(seatEye.position);
            var frame = Child(ct, "HUD_Window", centre, Quaternion.LookRotation(glassN, Vector3.ProjectOnPlane(Vector3.up, glassN)));
            hud.windowFrame = frame;
            hud.windowOutline = verts.Select(v => frame.InverseTransformPoint(rt.TransformPoint(v))).Where(p => p.x > -1e-4f).OrderBy(p => p.y).Select(p => new Vector2(p.x, p.y > 0f ? p.y * 0.925f : p.y)).ToArray();      // the crown of the frame covers the top centimetre of the glass
            hud.windowOutline = Simplify(hud.windowOutline, 16);   // the clip shader takes 16 points; dropping some only clips a hair earlier
            // the glass as the seated pilot sees it, on the upright plane through its centre
            var seen = verts.Select(v => eye + (v - eye) * ((centre.z - eye.z) / (v.z - eye.z))).ToArray();
            Vector3 lo = seen.Aggregate(Vector3.Min), hi = seen.Aggregate(Vector3.Max);
            hud.transform.SetPositionAndRotation(rt.TransformPoint((lo + hi) * 0.5f), rt.rotation);
            hud.windowHalfExtents = new Vector2(hi.x - lo.x, hi.y - lo.y) * 0.5f;
        }

        /// <summary>Drops the points that change a convex outline least until only <paramref name="max"/> are left.</summary>
        static Vector2[] Simplify(Vector2[] outline, int max)
        {
            var o = outline.ToList();
            while (o.Count > max)
            {
                int best = 1; float least = float.MaxValue;
                for (int i = 1; i + 1 < o.Count; i++)
                {
                    Vector2 a = o[i] - o[i - 1], b = o[i + 1] - o[i - 1]; float area = Mathf.Abs(a.x * b.y - a.y * b.x);
                    if (area < least) { least = area; best = i; }
                }
                o.RemoveAt(best);
            }
            return o.ToArray();
        }

        /// <summary>Slight green tint of the leaning combiner seen from the seat; no reflections, so it stays clear.</summary>
        static Material LeaningGlassMaterial()
        {
            const string path = ProjectSetup.Root + "/Materials/HUD_GlassGreen.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(GlassTintMaterial()) { name = "HUD_GlassGreen" }; AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", new Color(0.12f, 0.75f, 0.42f, 0.10f)); m.SetFloat("_Smoothness", 0f);
            m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(m); return m;
        }

        /// <summary>Green reflection of the combiner's coating, seen from the nose side only.</summary>
        static Material GlassCoatingMaterial()
        {
            const string path = ProjectSetup.Root + "/Materials/HUD_GlassCoating.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(GlassTintMaterial()) { name = "HUD_GlassCoating" }; AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", new Color(0.05f, 0.75f, 0.28f, 0.5f)); m.SetFloat("_Cull", 2f); m.doubleSidedGI = false; m.SetFloat("_Smoothness", 0.95f);
            EditorUtility.SetDirty(m); return m;
        }

        static Material GlassTintMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(HudGlassMaterialPath);
            if (m != null)
            {
                // 2026-12-10: a faint green-blue combiner tint that is visible against the sky (it was alpha 0.12 and read
                // as two bare posts).
                m.SetColor("_BaseColor", new Color(0.32f, 0.55f, 0.5f, 0.2f));
                // 2026-12-10b: the glass quad faces the nose, so with back-face culling the pilot never saw the tint at
                // all; render both sides.
                m.SetFloat("_Cull", 0f); m.doubleSidedGI = true;
                EditorUtility.SetDirty(m);
                return m;
            }
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "HUD_GlassTint" };
            m.SetColor("_BaseColor", new Color(0.32f, 0.55f, 0.5f, 0.2f));
            m.SetFloat("_Cull", 0f); m.doubleSidedGI = true;
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            AssetDatabase.CreateAsset(m, HudGlassMaterialPath);
            return m;
        }

        static TMPro.TextMeshPro Text(Transform parent, string name, Vector3 localPos, Quaternion localRot, float size,
                                      TMPro.TextAlignmentOptions align, Color colour, Vector2 box, string initial = "")
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TMPro.TextMeshPro));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            ((RectTransform)go.transform).sizeDelta = box;
            var t = go.GetComponent<TMPro.TextMeshPro>();
            t.font = TMPro.TMP_Settings.defaultFontAsset;
            t.fontSize = size; t.textWrappingMode = TMPro.TextWrappingModes.NoWrap; t.alignment = align; t.color = colour; t.text = initial;
            t.richText = true;
            return t;
        }

        /// <summary>Orientation of a cockpit panel, read from its exported face quad (Face_*), in Unity aircraft space.</summary>
        readonly struct PanelFrame
        {
            public readonly Vector3 U, V, N;   // U = panel right as the pilot sees it, V = panel up, N = toward the pilot
            public PanelFrame(Vector3 n) : this(n, Vector3.up) { }
            public PanelFrame(Vector3 n, Vector3 up)
            {
                N = n.normalized;
                V = Vector3.ProjectOnPlane(up, N).normalized;
                U = Vector3.Cross(N, V).normalized;
            }
        }

        static PanelFrame Panel(Transform cockpit, Transform root, string face, Vector3 hint, Vector3? up = null)
        {
            var t = Find(cockpit, face);
            var r = t.GetComponent<Renderer>();
            if (r != null) r.enabled = false;             // the quad only carries orientation; the panel body is visible
            // A flat (console) face has no "up" edge: pass the panel-up direction explicitly (forward on a console).
            return new PanelFrame(FaceNormal(t, root, hint), up ?? FaceUp(t, root));
        }

        /// <summary>The face quad's own "up" edge in root space: of the quad's edge directions, the one closest to world
        /// up. Projecting world up onto the panel (the old way) is off by ~9° on the side faces since 2026-11-25c — they
        /// are the main panel folded about its tilted edge, so their slots are not in a vertical plane.</summary>
        static Vector3 FaceUp(Transform part, Transform root)
        {
            var mf = part.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3) return Vector3.up;
            var vs = mf.sharedMesh.vertices.Select(v => root.InverseTransformPoint(part.TransformPoint(v))).ToArray();
            // the three vectors from vertex 0 of the quad are two sides and the diagonal (the longest); drop the diagonal
            var sides = vs.Skip(1).Select(v => v - vs[0]).Where(e => e.sqrMagnitude > 1e-8f).OrderBy(e => e.sqrMagnitude).Take(2);
            var best = Vector3.up; float bestDot = -1f;
            foreach (var s in sides)
            {
                var e = s.normalized;
                if (Vector3.Dot(e, Vector3.up) < 0f) e = -e;
                if (Vector3.Dot(e, Vector3.up) > bestDot) { bestDot = Vector3.Dot(e, Vector3.up); best = e; }
            }
            return best;
        }

        /// <summary>Sign (±1) so that rotating the part's mesh centre by a positive angle about axisRoot moves it toward wantRoot.</summary>
        static float SwingSign(Transform part, Transform root, Vector3 axisRoot, Vector3 wantRoot)
        {
            var c = root.InverseTransformPoint(PartCentre(part)) - root.InverseTransformPoint(part.position);
            var moved = Quaternion.AngleAxis(10f, axisRoot) * c - c;
            return Vector3.Dot(moved, wantRoot) >= 0f ? 1f : -1f;
        }

        /// <summary>Face normal of a flat mesh (first vertex normal) in root space, flipped toward hint.</summary>
        static Vector3 FaceNormal(Transform part, Transform root, Vector3 hint)
        {
            var mf = part.GetComponent<MeshFilter>();
            var n = mf != null && mf.sharedMesh != null && mf.sharedMesh.normals.Length > 0
                ? root.InverseTransformDirection(part.TransformDirection(mf.sharedMesh.normals[0])).normalized : hint;
            return Vector3.Dot(n, hint) >= 0f ? n : -n;
        }

        /// <summary>Rotation for a TMP label lying on a face with normal n (toward the reader) and up direction v.</summary>
        static Quaternion OnFace(Vector3 n, Vector3 v) => Quaternion.LookRotation(-n, Vector3.ProjectOnPlane(v, n));

        /// <summary>Root-space grab point near the top of a handle mesh (where the palm closes).</summary>
        /// <summary>Lays both hands on the grips with the poses fitted to their shapes (HandFits.cs, written by fit_hand.py).</summary>
        static void AddHandPoses(Transform rt, VirtualFlightStick stick, Transform grip, VirtualThrottle throttle, Transform lever)
        {
            void Pose(CockpitGrabControl g, Transform on)
            {
                Transform At(HandFits.Fit f)
                {
                    var t = new GameObject("Hand_" + f.hand).transform;
                    t.SetPositionAndRotation(g.grabPoint.position + rt.TransformDirection(f.offset), rt.rotation * f.rotation); t.SetParent(on, true); return t;
                }
                HandFits.Fit r = HandFits.Get(spec.glassCockpit, g is VirtualThrottle, Hand.Right), l = HandFits.Get(spec.glassCockpit, g is VirtualThrottle, Hand.Left);
                g.rightHandPose = At(r); g.leftHandPose = At(l); g.rightHandFingers = r.fingers; g.leftHandFingers = l.fingers;
            }
            Pose(stick, grip); Pose(throttle, lever);
        }

        static Vector3 GrabPoint(Transform part, Transform root, float belowTop)
        {
            var r = part.GetComponent<Renderer>();
            var b = r != null ? r.bounds : new Bounds(part.position, Vector3.zero);
            var c = root.InverseTransformPoint(b.center);
            var top = root.InverseTransformPoint(b.center + Vector3.up * b.extents.y);
            return new Vector3(c.x, top.y - belowTop, c.z);
        }

        /// <summary>
        /// Original cockpit v5 (Cockpit_Components/build_cockpit_v5.py): compact left wing panel (FLAPS, LDG GEAR); left MFD;
        /// centre stack (up-front panel with HUD / MFD power, standby airspeed and altimeter below it, attitude); right MFD;
        /// compact right wing panel (RPM 1 / 2, ENG 1 / ENG 2 under slotted covers, BATT, uncovered APU, APU RPM); CANOPY on the right side wall; short centre pedestal (HSI, SEAT rockers);
        /// throttle quadrant (left console); NWS, BRAKE LOCK and WING FOLD ahead of the side stick (right console); topless
        /// HUD on the glare shield. Panel orientations come from the exported Face_* quads. Also adds the gear animator.
        /// </summary>
        static void AddCockpit(GameObject root, AircraftCommandBuffer commands)
        {
            var oldInterior = root.transform.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Jet_Cockpit");
            if (oldInterior != null) oldInterior.gameObject.SetActive(false);   // superseded placeholder interior
            var cockpitModel = AssetDatabase.LoadAssetAtPath<GameObject>(spec.cockpitFbx);
            if (cockpitModel == null) throw new InvalidOperationException("Cockpit FBX missing: " + spec.cockpitFbx);
            var cockpit = (GameObject)PrefabUtility.InstantiatePrefab(cockpitModel, root.transform);
            cockpit.name = "Cockpit";
            cockpit.transform.localPosition = Vector3.zero;
            cockpit.transform.localRotation = Quaternion.identity;
            var ct = cockpit.transform;
            var rt = root.transform;
            var flight = root.GetComponent<FlightModel>();

            // Systems (cold and dark by default) and the gear animation.
            var systems = root.AddComponent<AircraftSystems>();
            systems.flight = flight; systems.commands = commands; systems.hotStart = false;
            var input = root.GetComponent<ControllerFlightInput>();
            if (input != null) input.systems = systems;
            var gearAnim = root.AddComponent<GearAnimator>();
            gearAnim.systems = systems;
            var legs = new System.Collections.Generic.List<GearAnimator.Leg>();
            foreach (var (name, axisRoot, want) in new[]
            {
                ("Gear_Nose", Vector3.right, Vector3.forward),        // nose leg swings forward
                ("Gear_Main_L", spec.mainsFoldOutboard ? Vector3.forward : Vector3.right, spec.mainsFoldOutboard ? Vector3.left : Vector3.back),      // F/A-18: aft
                ("Gear_Main_R", spec.mainsFoldOutboard ? Vector3.forward : Vector3.right, spec.mainsFoldOutboard ? Vector3.right : Vector3.back),
            })
            {
                var leg = rt.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
                if (leg == null) continue;
                float sign = SwingSign(leg, rt, axisRoot, want);
                legs.Add(new GearAnimator.Leg
                {
                    leg = leg, retractDegrees = 90f,
                    localAxis = leg.InverseTransformDirection(rt.TransformDirection(axisRoot * sign)).normalized,
                });
            }
            gearAnim.legs = legs.ToArray();

            // Wing fold: outer panels (WingFold_L/R, origin on the upper-surface hinge) carry the aileron, tip rail and
            // outboard aero section. Restructuring needs the model instance unpacked; the tool regenerates the prefab.
            var modelRoot = rt.Find("Model");
            if (modelRoot != null && PrefabUtility.IsPartOfPrefabInstance(modelRoot.gameObject))
                PrefabUtility.UnpackPrefabInstance(modelRoot.gameObject, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            var fold = spec.weaponBay ? null : root.AddComponent<WingFoldAnimator>();
            if (fold != null) fold.systems = systems;
            var foldPanels = new System.Collections.Generic.List<WingFoldAnimator.Panel>();
            foreach (var tag in new[] { "L", "R" })
            {
                var wp = rt.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "WingFold_" + tag);
                if (wp == null) continue;
                foreach (var n in new[] { "Aileron_" + tag, "WingtipRail_" + tag, "Wing_Outboard_" + tag, "Store_Tip" + tag, $"Store_Rad{tag}1" })
                {
                    var c = rt.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
                    if (c != null) c.SetParent(wp, true);
                }
                var axis = new[] { Vector3.right, Vector3.up, Vector3.forward }   // hinge runs along the chord
                    .OrderByDescending(l => Mathf.Abs(Vector3.Dot(wp.TransformDirection(l), rt.forward))).First();
                float sign = SwingSign(wp, rt, rt.InverseTransformDirection(wp.TransformDirection(axis)), Vector3.up);
                foldPanels.Add(new WingFoldAnimator.Panel { panel = wp, localAxis = axis * sign, foldDegrees = 105f });
            }
            if (fold != null) fold.panels = foldPanels.ToArray();

            // Panel frames (toward-the-pilot hints: aft, and up for the up-front panel and pedestal).
            var main = Panel(ct, rt, "Face_Main", Vector3.back);
            var wingL = Panel(ct, rt, "Face_LeftWing", Vector3.back);
            var wingR = Panel(ct, rt, "Face_RightWing", Vector3.back);
            var ufc = Panel(ct, rt, "Face_Upfront", (Vector3.back + Vector3.up).normalized);
            var ped = Panel(ct, rt, "Face_Pedestal", Vector3.back);

            // Side stick (force-stick feel: small visual travel).
            var grip = Find(ct, "Stick_Grip");
            var stickGrab = Child(grip, "Stick_GrabPoint", grip.InverseTransformPoint(rt.TransformPoint(GrabPoint(grip, rt, K(0.04f)))), Quaternion.identity);
            var stick = Child(ct, "StickControl", grip.localPosition, Quaternion.identity).gameObject.AddComponent<VirtualFlightStick>();
            stick.commands = commands; stick.stickVisual = grip; stick.grabPoint = stickGrab; stick.aircraftFrame = rt;
            stick.grabRadius = 0.22f;   /* 0.15 -> 0.22 (2026-11-25b): Quest controller pose sits off the palm */ stick.maxHandAngleDegrees = 18f; stick.maxVisualAngleDegrees = 8f;
            stick.highlightRenderers = grip.GetComponentsInChildren<Renderer>();   // grab cue: tint + buzz when in reach

            // Throttle (rail along aircraft forward, idle aft).
            var lever = Find(ct, "Throttle_Lever");
            var thrGrab = Child(lever, "Throttle_GrabPoint", lever.InverseTransformPoint(rt.TransformPoint(GrabPoint(lever, rt, K(0.05f)))), Quaternion.identity);
            var throttle = Child(ct, "ThrottleControl", lever.localPosition, Quaternion.identity).gameObject.AddComponent<VirtualThrottle>();
            throttle.commands = commands; throttle.leverVisual = lever; throttle.grabPoint = thrGrab; throttle.aircraftFrame = rt;
            throttle.grabRadius = 0.22f; throttle.travelMetres = K(ThrottleTravel); ShortenRail(ct, lever);
            throttle.highlightRenderers = lever.GetComponentsInChildren<Renderer>();

            AddHandPoses(rt, stick, grip, throttle, lever);

            var labelColour = new Color(0.95f, 0.95f, 0.9f);
            var cautionColour = new Color(1f, 0.8f, 0.2f);
            Vector3 Local(Transform t) => rt.InverseTransformPoint(t.position);
            void Label(string name, Vector3 pos, PanelFrame f, string text, float size = 0.075f, Color? colour = null, float width = 0.07f) =>
                Text(ct, name, pos + f.N * 0.0035f, OnFace(f.N, f.V), K(size), TMPro.TextAlignmentOptions.Center, colour ?? labelColour, new Vector2(K(width), K(0.014f)), text);

            CockpitToggleSwitch Toggle(string mesh, SwitchFunction fn, float[] values, CockpitToggleSwitch.Motion motion, Vector3 axis)
            {
                var t = Find(ct, mesh);
                var press = Child(t, mesh + "_Press", t.InverseTransformPoint(PartCentre(t)), Quaternion.identity);
                var sw = t.gameObject.AddComponent<CockpitToggleSwitch>();
                sw.function = fn; sw.lever = t; sw.positionValues = values; sw.motion = motion; sw.axis = axis;
                sw.pressPoint = press; sw.pressRadius = 0.03f; sw.aircraftFrame = rt; sw.systems = systems;
                return sw;
            }
            // Bat toggle hinged about axis. The mesh is modelled in its OFF pose, tilted 25° away from `on`
            // (build_cockpit_v5.py TOGGLE_REST), so it reads "<"; index 1 (ON) swings 50° to lean 25° toward `on`.
            CockpitToggleSwitch Bat(string mesh, SwitchFunction fn, Vector3 axis, Vector3 on)
            {
                float s = SwingSign(Find(ct, mesh), rt, axis, on);
                return Toggle(mesh, fn, new[] { 0f, 2f * ToggleRestDegrees * s }, CockpitToggleSwitch.Motion.Rotate, axis);
            }
            CockpitGuard Guard(string mesh, PanelFrame f, SwitchFunction fn, CockpitGuard.CloseAction close)
            {
                var t = Find(ct, mesh);
                var press = Child(t, mesh + "_Press", t.InverseTransformPoint(PartCentre(t)), Quaternion.identity);
                var g = t.gameObject.AddComponent<CockpitGuard>();
                g.lid = t; g.axis = f.U; g.openDegrees = 110f * SwingSign(t, rt, f.U, f.N);
                g.pressPoint = press; g.pressRadius = 0.026f; g.aircraftFrame = rt; g.systems = systems;
                g.function = fn; g.closeAction = close;
                return g;
            }

            // Right wing panel (compact): RPM ENG 1 / ENG 2; ENG 1 / ENG 2 under slotted covers (close over a running
            // switch, VTOL-style wedge covers); MAIN BATT; APU (uncovered); APU RPM.
            foreach (var (mesh, fn, label, close) in new[]
            {
                ("Eng1", SwitchFunction.Engine1, "ENG 1", CockpitGuard.CloseAction.LeaveSwitch),
                ("Eng2", SwitchFunction.Engine2, "ENG 2", CockpitGuard.CloseAction.LeaveSwitch),
                ("APU", SwitchFunction.APU, "APU", CockpitGuard.CloseAction.ForceOff),
            })
            {
                var sw = Bat("SW_" + mesh, fn, wingR.U, wingR.V);
                sw.pressRadius = 0.026f;
                if (fn != SwitchFunction.APU) sw.guard = Guard("GRD_" + mesh, wingR, fn, close);   // APU is uncovered
                Label("Label_SW_" + mesh, Local(sw.transform) - wingR.V * K(fn == SwitchFunction.APU ? 0.031f : 0.046f), wingR, label, 0.045f, null, 0.04f);   // engine labels clear the flap
            }
            var battery = Bat("SW_Battery", SwitchFunction.Battery, wingR.U, wingR.V);
            battery.pressRadius = 0.026f;
            Label("Label_SW_Battery", Local(battery.transform) - wingR.V * K(0.031f), wingR, "BATT", 0.045f, cautionColour, 0.04f);

            // Right side wall, below the sill: CANOPY (vertical panel; lever flips up = open).
            var side = Panel(ct, rt, "Face_RightSide", Vector3.left);
            var canopy = Bat("SW_Canopy", SwitchFunction.Canopy, side.U, side.V);
            Label("Label_SW_Canopy", Local(canopy.transform) + side.U * K(0.045f), side, "CANOPY", 0.045f, cautionColour, 0.05f);

            // Left wing panel (compact): FLAPS (UP / 1/2 / FULL) and LDG GEAR (UP / DN) slide in vertical slots.
            bool glassPit = spec.glassCockpit;
            Toggle("LVR_Flaps", SwitchFunction.Flaps, new[] { 0f, K(-0.05f), K(-0.10f) }, CockpitToggleSwitch.Motion.Slide, wingL.V);
            Toggle("LVR_Gear", SwitchFunction.Gear, new[] { K(0.12f), 0f }, CockpitToggleSwitch.Motion.Slide, wingL.V);
            Vector3 flapUp = Local(Find(ct, "LVR_Flaps")), gearDn = Local(Find(ct, "LVR_Gear"));
            // 2026-11-25c side faces are ~10 cm wide: flap column outboard, gear column inboard; position labels sit
            // between the two columns (the gear slot ends below FULL), FLAPS above its slot, GEAR below its slot.
            // The F-22 slots are level with each other, so there the gear labels stand on the inboard side (2026-12-25).
            float gearSide = glassPit ? 1f : -1f, between = K(glassPit ? 0.026f : 0.03f);
            Label("Label_Flaps", flapUp + wingL.V * K(glassPit ? 0.030f : 0.045f), wingL, "FLAPS", 0.05f, null, 0.05f);
            Label("Label_FlapUp", flapUp + wingL.U * between, wingL, "UP", 0.04f, null, 0.022f);
            Label("Label_FlapHalf", flapUp + wingL.U * between - wingL.V * K(0.05f), wingL, "1/2", 0.04f, null, 0.022f);
            Label("Label_FlapFull", flapUp + wingL.U * between - wingL.V * K(0.10f), wingL, "FULL", 0.04f, null, 0.022f);
            Label("Label_Gear", gearDn - wingL.V * K(0.032f), wingL, "GEAR", 0.05f, null, 0.05f);
            Label("Label_GearUp", gearDn + wingL.U * gearSide * between + wingL.V * K(0.12f), wingL, "UP", 0.04f, null, 0.022f);
            Label("Label_GearDn", gearDn + wingL.U * gearSide * between, wingL, "DN", 0.04f, null, 0.022f);

            // Up-front panel: HUD and MFD power.
            foreach (var (mesh, fn, label) in new[] { ("SW_HudPower", SwitchFunction.HudPower, "HUD"), ("SW_MfdPower", SwitchFunction.MfdPower, "MFD") })
            {
                var sw = Bat(mesh, fn, ufc.U, ufc.V);
                Label("Label_" + mesh, Local(sw.transform) - ufc.V * K(0.033f), ufc, label, 0.055f, null, 0.04f);
            }

            // Right console: NWS, BRAKE LOCK and WING FOLD ahead of the stick. Flat labels just aft of each item.
            var flat = Quaternion.LookRotation(-Vector3.up, Vector3.forward);   // lies on a console, readable from above
            void FlatLabel(string name, Transform t, string text, Color? colour = null, float aft = 0.03f) =>
                Text(ct, name, Local(t) + new Vector3(0f, 0.004f, -K(aft)), flat, K(0.06f), TMPro.TextAlignmentOptions.Center, colour ?? labelColour, new Vector2(K(0.06f), K(0.012f)), text);
            var brake = glassPit ? Bat("SW_BrakeLock", SwitchFunction.ParkingBrake, wingL.U, wingL.V) : Bat("SW_BrakeLock", SwitchFunction.ParkingBrake, Vector3.right, Vector3.forward);
            if (glassPit) Label("Label_SW_BrakeLock", Local(brake.transform) - wingL.V * 0.031f, wingL, "PARK BRK", 0.04f, cautionColour, 0.045f);
            else FlatLabel("Label_SW_BrakeLock", brake.transform, "BRK LOCK", cautionColour);
            // Aircraft without folding wings use this switch for the weapon-bay doors.
            var wings = Bat("SW_Wings", spec.weaponBay ? SwitchFunction.WeaponBay : SwitchFunction.WingFold, Vector3.right, Vector3.forward);
            FlatLabel("Label_SW_Wings", wings.transform, spec.weaponBay ? "WPN BAY" : "WING FOLD");

            var nws = Find(ct, "BTN_NWS");
            var btn = nws.gameObject.AddComponent<CockpitPushButton>();
            btn.function = SwitchFunction.NoseWheelSteering; btn.cap = nws; btn.aircraftFrame = rt; btn.systems = systems; btn.pressRadius = 0.03f;
            if (glassPit) { btn.pressRadius = 0.026f; Label("Label_NWS", Local(nws) - wingL.V * 0.026f, wingL, "NWS", 0.04f, null, 0.04f); }
            else FlatLabel("Label_NWS", nws, "NWS", null, 0.032f);

            // Lights: exterior, landing, and cockpit (OFF / DIM / BRT) on the left console ahead of the throttle.
            var lightPanel = Panel(ct, rt, "Face_LightPanel", Vector3.up, Vector3.forward);
            foreach (var (mesh, fn, label) in new[] { ("SW_ExtLights", SwitchFunction.ExteriorLights, "EXT LT"), ("SW_LandingLight", SwitchFunction.LandingLight, "LDG LT"), ("SW_CockpitLights", SwitchFunction.CockpitLights, "CKPT LT") })
            {
                var sw = Bat(mesh, fn, Vector3.right, Vector3.forward); sw.pressRadius = 0.019f;
                if (fn == SwitchFunction.CockpitLights) sw.positionValues = new[] { 0f, sw.positionValues[1] * 0.5f, sw.positionValues[1] };
                Label("Label_" + mesh, Local(sw.transform) - lightPanel.V * K(0.027f), lightPanel, label, glassPit ? 0.045f : 0.055f, null, glassPit ? 0.036f : 0.046f);
            }

            // Seat: pedestal rockers move the seat mesh, XR origin and recenter anchor together.
            var eye = Find(rt, "PilotEye");
            var seatEye = Child(rt, "SeatEyeAnchor", rt.InverseTransformPoint(eye.position), Quaternion.identity);
            var seat = root.AddComponent<SeatAdjuster>();
            seat.aircraftFrame = rt; seat.eyeAnchor = seatEye; seat.seatVisual = Find(ct, "Cockpit_Seat");
            root.AddComponent<CockpitPilotRig>().gloveMaterial = GameContent.PropMaterial();   // drag-and-drop: seats a pilot when no scene rig is wired in
            // Seat rockers: flat panel on the left console aft of the throttle (moved off the centre pedestal 2026-11-25d);
            // forward half of a rocker = seat up / forward. Labels aft of each rocker, SEAT ahead of the pair.
            var seatPanel = Panel(ct, rt, "Face_SeatPanel", Vector3.up, Vector3.forward);
            foreach (var (mesh, vertical, label) in new[] { ("RKR_SeatV", true, "UP/DN"), ("RKR_SeatH", false, "FWD/AFT") })
            {
                var t = Find(ct, mesh);
                var rk = t.gameObject.AddComponent<CockpitRocker>();
                rk.seat = seat; rk.vertical = vertical; rk.rockerVisual = t; rk.aircraftFrame = rt; rk.systems = systems; rk.pressRadius = 0.028f;
                rk.pressAxis = seatPanel.V;
                Label("Label_" + mesh, Local(t) - seatPanel.V * K(0.036f), seatPanel, label, 0.04f, null, 0.04f);
            }
            Label("Label_Seat", (Local(Find(ct, "RKR_SeatV")) + Local(Find(ct, "RKR_SeatH"))) * 0.5f + seatPanel.V * K(0.045f), seatPanel, "SEAT", 0.045f);
            // PAUSE and outside camera behind them (2026-12-25)
            foreach (var (mesh, action, label) in new[] { ("BTN_Pause", CockpitSessionButton.Action.Pause, "PAUSE"), ("BTN_View", CockpitSessionButton.Action.View, "VIEW") })
            {
                var t = Find(ct, mesh); var b = t.gameObject.AddComponent<CockpitSessionButton>();
                b.action = action; b.cap = t; b.aircraftFrame = rt; b.systems = systems; b.pressRadius = 0.026f;
                Label("Label_" + mesh, Local(t) - seatPanel.V * K(0.027f), seatPanel, label, 0.045f, null, 0.05f);
            }

            // Gauges: RPM on the right wing panel, standby airspeed and altimeter on the main panel.
            foreach (var (mesh, src, scale, sweep, f, label, below, left) in new[]
            {
                ("NDL_Eng1", AeroSimVR.Avionics.GaugeNeedle.Source.Engine1Rpm, 110f, 300f, wingR, "RPM 1", 0.036f, 0f),
                ("NDL_Eng2", AeroSimVR.Avionics.GaugeNeedle.Source.Engine2Rpm, 110f, 300f, wingR, "RPM 2", 0.036f, 0f),
                ("NDL_APU", AeroSimVR.Avionics.GaugeNeedle.Source.ApuRpm, 110f, 300f, wingR, "APU RPM", 0f, 0.058f),
                ("NDL_Speed", AeroSimVR.Avionics.GaugeNeedle.Source.AirspeedKnots, 800f, 320f, main, "KNOTS", 0.056f, 0f),
                ("NDL_Alt", AeroSimVR.Avionics.GaugeNeedle.Source.AltitudeFeet, 1000f, 360f, main, "ALT", 0.056f, 0f),
            }.Where(_ => !glassPit))      // no round instruments in the glass cockpit
            {
                var t = Find(ct, mesh);
                var c = rt.InverseTransformPoint(PartCentre(t)) - Local(t);
                var moved = Quaternion.AngleAxis(10f, f.N) * c - c;
                float cw = Vector3.Dot(Vector3.Cross(c, moved), f.N) > 0f ? 1f : -1f;   // positive sweep = clockwise to the pilot
                var g = t.gameObject.AddComponent<AeroSimVR.Avionics.GaugeNeedle>();
                g.source = src; g.needle = t; g.aircraftFrame = rt; g.flight = flight; g.systems = systems;
                g.axis = f.N * cw; g.fullScale = scale; g.sweepDegrees = sweep;
                Label("Label_" + mesh, Local(t) - f.V * K(below) - f.U * K(left), f, label, 0.042f, null, 0.05f);
            }

            // Indicator lamps next to the switches and the three gear lights (2026-11-25f): IND_* meshes, lit from the
            // systems state by swapping shared unlit materials (off / green / amber).
            var lampOff = UnlitMaterial(ProjectSetup.Root + "/Materials/Cockpit_LampOff.mat", new Color(0.07f, 0.08f, 0.07f));
            var lampGreen = UnlitMaterial(ProjectSetup.Root + "/Materials/Cockpit_LampGreen.mat", new Color(0.3f, 1f, 0.4f));
            var lampAmber = UnlitMaterial(ProjectSetup.Root + "/Materials/Cockpit_LampAmber.mat", new Color(1f, 0.68f, 0.1f));
            foreach (var (mesh, src) in new[]
            {
                ("IND_Battery", AeroSimVR.Avionics.IndicatorLight.Source.Battery), ("IND_APU", AeroSimVR.Avionics.IndicatorLight.Source.Apu),
                ("IND_Eng1", AeroSimVR.Avionics.IndicatorLight.Source.Engine1), ("IND_Eng2", AeroSimVR.Avionics.IndicatorLight.Source.Engine2),
                ("IND_HudPower", AeroSimVR.Avionics.IndicatorLight.Source.HudPower), ("IND_MfdPower", AeroSimVR.Avionics.IndicatorLight.Source.MfdPower),
                ("IND_Canopy", AeroSimVR.Avionics.IndicatorLight.Source.Canopy), ("IND_BrakeLock", AeroSimVR.Avionics.IndicatorLight.Source.ParkingBrake),
                ("IND_NWS", AeroSimVR.Avionics.IndicatorLight.Source.NoseWheelSteering), ("IND_Wings", spec.weaponBay ? AeroSimVR.Avionics.IndicatorLight.Source.WeaponBay : AeroSimVR.Avionics.IndicatorLight.Source.WingFold),
                ("IND_GearNose", AeroSimVR.Avionics.IndicatorLight.Source.GearNose), ("IND_GearLeft", AeroSimVR.Avionics.IndicatorLight.Source.GearLeft),
                ("IND_GearRight", AeroSimVR.Avionics.IndicatorLight.Source.GearRight),
            })
            {
                var t = Find(ct, mesh);
                var lamp = t.gameObject.AddComponent<AeroSimVR.Avionics.IndicatorLight>();
                lamp.systems = systems; lamp.source = src;
                lamp.offMaterial = lampOff; lamp.greenMaterial = lampGreen; lamp.amberMaterial = lampAmber;
                t.GetComponent<Renderer>().sharedMaterial = lampOff;
            }

            // Topless HUD: symbology plane on the combiner glass, facing forward.
            var glass = Find(ct, "HUD_Glass");
            var glassRenderer = glass.GetComponent<Renderer>();
            if (glassRenderer != null) glassRenderer.sharedMaterial = spec.leaningHud ? LeaningGlassMaterial() : GlassTintMaterial();
            var coating = ct.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "HUD_Coating");
            if (coating != null) coating.GetComponent<Renderer>().sharedMaterial = GlassCoatingMaterial();
            var glassN = FaceNormal(glass, rt, Vector3.forward);
            var hudGo = Child(ct, "HUD", rt.InverseTransformPoint(PartCentre(glass)) - glassN * 0.002f,
                              Quaternion.LookRotation(glassN, Vector3.ProjectOnPlane(Vector3.up, glassN))).gameObject;
            hudGo.AddComponent<MeshFilter>();
            var hudRenderer = hudGo.AddComponent<MeshRenderer>();
            hudRenderer.sharedMaterial = HudOverlayMaterial();   // collimated HUD: far symbology drawn on top
            hudRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; hudRenderer.receiveShadows = false;
            var hud = hudGo.AddComponent<AeroSimVR.Avionics.HudRenderer>();
            hud.flight = flight; hud.systems = systems; hud.eyeFallback = seatEye;
            // 2026-12-10: the window is the measured glass (0.25 x 0.19 m); the glass-fixed layout sits inside it. The old
            // 0.22 x 0.21 m layout was taller than the glass, so the heading tape and its labels stood above the frame.
            // Horizontally the layout stays within the part of the glass both eyes see (each eye's view of the far
            // symbology is shifted by half the eye separation, ≈3.2 cm), so the speed/altitude boxes are not cut in one eye.
            hud.windowHalfExtents = MeasureHalfExtents(glass, hudGo.transform, new Vector2(K(0.125f), K(0.095f)));
            if (spec.leaningHud) FitLeaningGlass(hud, glass, rt, ct, seatEye, glassN);
            hud.halfExtents = new Vector2(hud.windowHalfExtents.x * 0.80f, hud.windowHalfExtents.y * 0.88f);
            var green = new Color(0.35f, 1f, 0.45f);
            float hk = hud.symbolScale = 1.25f;      // 2026-12-25: wider glass on both jets, larger symbols and text
            // 2026-12-25e (user: "hud font size too small"): text 1.7 x larger, letters about 0.65 degrees high = some 14 pixels on a Quest 3.
            float ht = hk * (hud.textScale = 1.7f);
            LayOutHud(hud, rt, seatEye, green, hk, ht);
            var hudText = HudGlassTextMaterial();
            foreach (var t in hudGo.GetComponentsInChildren<TMPro.TMP_Text>(true)) t.fontSharedMaterial = hudText;

            // All screens are GlassDisplay pages on both jets since 2026-12-25 (the first jet had two text pages before).
            AddGlassDisplays(root, ct, flight, systems);
        }

        /// <summary>Puts the numbers of the HUD in their places on the glass.</summary>
        static void LayOutHud(AeroSimVR.Avionics.HudRenderer hud, Transform rt, Transform seatEye, Color green, float hk, float ht)
        {
            const float z = -0.0006f; Transform on = hud.transform;
            // 2026-12-28: places in degrees from the nose as the seat's eye point sees them, after the scale drawing of an F/A-18 style HUD in
            // NASA TM-4665, figure 10. The picture never follows the head, so the numbers stand further in than the glass is wide: both eyes
            // keep all of them while the head moves 2-3 cm, one eye for much longer.
            Vector2 Aim(float az, float el)
            {
                Vector3 d = rt.TransformDirection(new Vector3(Mathf.Tan(az * Mathf.Deg2Rad), Mathf.Tan(el * Mathf.Deg2Rad), 1f)), n = on.forward;
                return on.InverseTransformPoint(seatEye.position + d * (Vector3.Dot(on.position - seatEye.position, n) / Vector3.Dot(d, n)));
            }
            var g = spec.hud; Vector3 On(float az, float el) { var p = Aim(az, el); return new Vector3(p.x, p.y, z); }
            hud.headingRow = Aim(0f, g.heading).y; hud.seekerDrop = Aim(0f, g.seeker).y - Aim(0f, 0f).y;
            Vector3 left = On(-g.side, g.boxes), right = On(g.side, g.boxes), lists = new(0f, Aim(0f, g.boxes - 1.2f).y - ht * K(0.015f), 0f), list = new(ht * K(0.0225f), 0f, 0f);
            var centred = TMPro.TextAlignmentOptions.Center; Quaternion flat = Quaternion.identity;
            hud.speedText = Text(on, "HUD_Speed", left, flat, ht * K(0.06f), centred, green, new Vector2(ht * K(0.03f), ht * K(0.01f)));
            hud.altitudeText = Text(on, "HUD_Altitude", right, flat, ht * K(0.06f), centred, green, new Vector2(ht * K(0.034f), ht * K(0.01f)));
            hud.headingText = Text(on, "HUD_Heading", new Vector3(0f, hud.headingRow + ht * K(0.0031f), z), flat, ht * K(0.055f), centred, green, new Vector2(ht * K(0.03f), ht * K(0.01f)));
            hud.infoText = Text(on, "HUD_Info", new Vector3(left.x - hud.speedBox.x + list.x, lists.y, z), flat, ht * K(0.05f), TMPro.TextAlignmentOptions.TopLeft, green, new Vector2(ht * K(0.045f), ht * K(0.03f)));
            hud.configText = Text(on, "HUD_Config", new Vector3(right.x + hud.altitudeBox.x - list.x, lists.y, z), flat, ht * K(0.05f), TMPro.TextAlignmentOptions.TopRight, green, new Vector2(ht * K(0.045f), ht * K(0.03f)));
            hud.warningText = Text(on, "HUD_Warning", On(0f, g.boxes - 4.7f), flat, ht * K(0.07f), centred, green, new Vector2(ht * K(0.05f), ht * K(0.012f)));
            hud.cueText = Text(on, "HUD_Cue", On(0f, g.boxes - 5.9f), flat, ht * K(0.05f), centred, green, new Vector2(ht * K(0.09f), ht * K(0.01f)));
            hud.weaponText = Text(on, "HUD_Weapon", On(0f, g.boxes - 6.8f), flat, ht * K(0.05f), centred, green, new Vector2(ht * K(0.07f), ht * K(0.01f)));
            hud.ladderLabels = Enumerable.Range(0, 16).Select(i => (TMPro.TMP_Text)Text(on, "HUD_Ladder" + i, new Vector3(0, 0, z), flat, ht * K(0.04f), centred, green, new Vector2(ht * K(0.012f), ht * K(0.006f)))).ToArray();
            hud.headingLabels = Enumerable.Range(0, 5).Select(i => (TMPro.TMP_Text)Text(on, "HUD_Hdg" + i, new Vector3(0, 0, z), flat, ht * K(0.04f), TMPro.TextAlignmentOptions.Bottom, green, new Vector2(ht * K(0.012f), ht * K(0.006f)))).ToArray();
        }

        /// <summary>1 when the aircraft brakes with its control surfaces (no speed-brake panel), else 0.</summary>
        static float Brakes => spec.brakesWithSurfaces ? 1f : 0f;
        static float SwingY(Transform root, Transform part, Vector3 axis) => -1f;   // ailerons go up while the flaps go down

        static ControlSurfaceRig.Surface Surface(Transform root, Transform part, Kind kind)
        {
            bool right = root.InverseTransformPoint(PartCentre(part)).x > 0;
            float side = right ? 1f : -1f;
            var s = new ControlSurfaceRig.Surface { label = part.name, target = part };
            switch (kind)
            {
                case Kind.Aileron:   // roll right: right trailing edge up, left down
                    s.localAxis = HingeAxis(part, root, Vector3.right, d => d.y);
                    s.speedBrakeDegrees = -28f * Brakes * SwingY(root, part, s.localAxis); s.rollGain = 25f * side; s.minDegrees = -25; s.maxDegrees = 25;
                    break;
                case Kind.Flap:
                    s.localAxis = HingeAxis(part, root, Vector3.right, d => d.y);
                    s.speedBrakeDegrees = -30f * Brakes; s.flapGain = -spec.flapDegrees; s.minDegrees = -45; s.maxDegrees = 0;
                    break;
                case Kind.Stabilator: // stick back: trailing edge up; differential tail adds roll authority
                    s.localAxis = HingeAxis(part, root, Vector3.right, d => d.y);
                    s.pitchGain = 20f; s.rollGain = 8f * side; s.minDegrees = -24; s.maxDegrees = 24;
                    break;
                case Kind.Rudder:     // right pedal: trailing edges swing right
                    s.localAxis = HingeAxis(part, root, Vector3.up, d => d.x);
                    s.speedBrakeDegrees = 28f * side * Brakes; s.yawGain = 30f; s.minDegrees = -30; s.maxDegrees = 30;
                    break;
                case Kind.Canopy:     // hinge at the rear: front lifts
                    s.localAxis = HingeAxis(part, root, Vector3.right, d => d.y);
                    s.canopyGain = 40f; s.minDegrees = 0; s.maxDegrees = 40;
                    break;
            }
            return s;
        }

        /// <summary>
        /// Weight, thrust and FCS tuning (2026-11-25, "needs more weight and oomph, lose speed in full-G turns").
        /// Figures follow public F/A-18E/F data: ≈21 t at a mid-fuel fighter weight (empty ≈14.5 t), F414-class
        /// engines ≈62 kN dry / ≈98 kN with afterburner each, 7.5 g design limit. Inertia scales with mass. Nothing is
        /// taken from any game. These are first-pass tuning inputs, not validated data.
        /// </summary>
        static void ApplyFlightTuning(AircraftConfig c)
        {
            c.massKg = 21000f;
            c.inertiaKgM2 = new Vector3(287000f, 322000f, 43400f);
            c.maxThrustPerEngineNewtons = 62000f;
            c.afterburnerThrustFactor = 1.58f;
            c.spoolUpSeconds = 1.6f;          // time constant: ~95 % of the way idle -> max in ~5 s
            c.spoolDownSeconds = 1.8f;
            // Pitch feel (2026-11-25b, "high AoA pull isn't snappy"): faster rate cap, higher gain, AoA limit 26° (the
            // wing stall angles were raised with it for LEX vortex lift) and a tighter 2.5° fade, so a full pull reaches
            // the limit quickly instead of creeping up to it.
            c.maxPitchRateDegPerSec = 30f;
            c.pitchRateKp = 0.08f;
            c.aoaLimitDegrees = 26f;
            c.aoaFadeDegrees = 2.5f;
            c.negativeAoaLimitDegrees = 12f;  // forward stick can no longer push the wing into a negative stall
            // Flaps-down approach mode (2026-12-10): stick = AoA around on-speed 8.1°, hands-off never above 1 g;
            // flaps travel 4 s and blow back above 125 m/s (≈243 kt). Fixes "flaps make it float up at idle".
            c.approachModeFlaps = 0.25f; c.approachAoaDegrees = 8.1f; c.approachTrimAoaRange = 4f; c.approachAoaGain = 2f;
            c.flapLimitSpeed = 125f; c.flapBlowbackRange = 15f; c.flapTravelSeconds = 4f;
            c.pathHoldGain = 0.8f; c.pathHoldStickThreshold = 0.05f;
            c.fcsGLimit = 7.5f;
            c.fcsNegativeGLimit = 3f;
            c.gLimiterGain = 0.15f;
            c.positiveGLimit = 9f;            // structural over-G (damage) above the FCS limit
            c.negativeGLimit = 4.5f;          // was 3 = the FCS limit, so every full push read "OVERSTRESS"
            c.transonicDragAreaM2 = 1.4f;
            c.speedBrakeDragAreaM2 = 8f; c.speedBrakeTravelSeconds = 0.8f; c.speedBrakeHoldPressure = 11000f; c.groundSpoilerAreaM2 = 14f;   // 2026-12-29: was 2.2, which nobody felt on the approach (0.3 m/s² at 90 m/s)
            c.controlFadeDynamicPressure = 40000f;
            c.maxBrakeTorqueNm = 30000f; c.antiSkidSlip = 0.35f; c.levelWingsBank = 12f; c.levelWingsSpeed = 140f;
            c.fuelKg = 6500f; c.postStallAoaDegrees = 0f; c.thrustVectorRollDegrees = 0f; c.automaticFlaps = false;   // conventional: stays at its 26° limit
        }

        /// <summary>Hand travel from idle to full power. The rail in the model is made for 0.24 m, which was a long reach (user, 2026-12-29).</summary>
        const float ThrottleTravel = 0.15f, RailLength = 0.70f;

        /// <summary>Draws the rail in along the jet about the idle position of the lever, so that it ends where the lever does.</summary>
        static void ShortenRail(Transform cockpit, Transform lever)
        {
            var rail = Find(cockpit, "Throttle_Rail"); if (rail == null) return;
            Vector3 idle = rail.InverseTransformPoint(lever.position), along = rail.InverseTransformDirection(cockpit.root.forward);
            int axis = Mathf.Abs(along.x) > 0.9f ? 0 : Mathf.Abs(along.y) > 0.9f ? 1 : 2;
            Vector3 from = Vector3.zero; from[axis] = idle[axis] * (1f - RailLength); Vector3 at = rail.TransformPoint(from), k = rail.localScale; k[axis] *= RailLength;
            rail.localScale = k; rail.position = at;
        }

        static void AssignConfig(GameObject prefab)
        {
            var config = LoadConfig();
            config.visualPrefab = prefab; config.displayName = spec.displayName;
            // Centre of mass ahead of the wing aerodynamic centre for positive static margin (first-pass estimate),
            // moved aft with the v2 wing so the margin matches the earlier tested layout.
            config.centreOfMassMetres = spec.centreOfMass;
            spec.tuning(config);
            config.developmentNotes = spec.notes;
            EditorUtility.SetDirty(config);
        }

        public static void BuildReviewScene(bool capture)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)
                         ?? throw new InvalidOperationException("Import the aircraft first.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(40, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.35f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.23f, 0.22f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Apron";
            ground.transform.position = new Vector3(0, -0.05f, 0);
            ground.transform.localScale = new Vector3(80, 0.1f, 80);
            var runwayMat = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.Root + "/Materials/Runway.mat");
            if (runwayMat != null) ground.GetComponent<Renderer>().sharedMaterial = runwayMat;
            var aircraft = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            aircraft.transform.position = new Vector3(0, GearHeight, 0);
            var camera = new GameObject("Review Camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(-15f, 6.5f, 17f);
            camera.transform.LookAt(new Vector3(0, 1.4f, 0.5f));
            camera.fieldOfView = 40;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.43f, 0.62f, 0.74f);
            camera.tag = "Untagged";
            camera.enabled = false; // external review/capture camera; the pilot sees through the XR rig
            AddSeatedPilot(aircraft);
            EditorSceneManager.SaveScene(scene, ReviewScene);

            if (!capture) return;
            ProjectSetup.Folder(ValidationDir);
            Capture(camera, ValidationDir + "/FA18Inspired-Neutral.png");
            var rig = aircraft.GetComponent<ControlSurfaceRig>();
            rig.CaptureRestPose();
            rig.pitch = 1; rig.roll = 1; rig.yaw = 1; rig.flaps = 1; rig.canopyOpen = 1;
            rig.Apply(0);
            Capture(camera, ValidationDir + "/FA18Inspired-Deflected.png");
            rig.pitch = rig.roll = rig.yaw = rig.flaps = rig.canopyOpen = 0;
            rig.Apply(0);
            AssetDatabase.Refresh();
        }

        public const string FlightTestScene = ProjectSetup.Root + "/Scenes/FlightTest_FA18Inspired.unity";
        public const float RunwayLength = 3000f;

        [MenuItem("AeroSim VR/Setup/Build FA18-Inspired Flight Test Scene")]
        public static void BuildFlightTestSceneMenu() => BuildFlightTestScene();

        /// <summary>
        /// Flat 12 km test field with a 3 km runway along +Z, the aircraft at the threshold and a seated pilot, plus
        /// speed-reference scenery (FlightTestEnvironment: field texture, trees, buildings, runway distance boards).
        /// Stand-in until the procedural terrain module exists.
        /// </summary>
        public static void BuildFlightTestScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)
                         ?? throw new InvalidOperationException("Import the aircraft first.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.5f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(45, -30, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.32f, 0.37f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.23f, 0.22f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = SkyColour;
            RenderSettings.fogStartDistance = FogStart; RenderSettings.fogEndDistance = ViewDistance;   // 2026-11-25: longer view
            var groundMat = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.Root + "/Materials/Ground.mat");
            var runwayMat = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.Root + "/Materials/Runway.mat");
            var markMat = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.Root + "/Materials/RunwayMarking.mat");
            GameObject Slab(string name, Vector3 pos, Vector3 size, Material m)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = name; g.transform.position = pos; g.transform.localScale = size; g.isStatic = true;
                if (m != null) g.GetComponent<Renderer>().sharedMaterial = m;
                return g;
            }
            Slab("Ground", new Vector3(0, -0.5f, RunwayLength * 0.5f), new Vector3(FlightTestEnvironment.GroundSize, 1f, FlightTestEnvironment.GroundSize), groundMat);
            Slab("Runway", new Vector3(0, 0.005f, RunwayLength * 0.5f - 100f), new Vector3(45, 0.01f, RunwayLength), runwayMat);
            var marks = new GameObject("Runway Markings").transform;
            for (int i = 0; i < 50; i++)
                Slab("Centreline " + i, new Vector3(0, 0.012f, -60f + i * 60f), new Vector3(0.6f, 0.005f, 24f), markMat).transform.SetParent(marks, true);
            FlightTestEnvironment.Build(RunwayLength * 0.5f, -100f, RunwayLength - 100f, groundMat);   // speed cues
            var aircraft = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            aircraft.transform.position = new Vector3(0, GearHeight + 0.01f, -50f);
            AddSeatedPilot(aircraft);
            var flyby = new GameObject("AI_Flyby").AddComponent<AeroSimVR.Audio.FlybyAircraft>();   // passing jet (ambience)
            flyby.transform.position = flyby.startPoint;
            flyby.engineLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectSetup.Root + "/Audio/engine_idle.wav");
            EditorSceneManager.SaveScene(scene, FlightTestScene);
        }

        /// <summary>
        /// Seats an XRI Starter Assets rig in the cockpit: parented to the aircraft so it travels with it,
        /// device tracking, locomotion off, camera height placed on the model's PilotEye. Mirrors the proof scene.
        /// </summary>
        internal static void AddSeatedPilot(GameObject aircraft)
        {
            var rigSource = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSetup.Samples + "/Starter Assets/Prefabs/XR Origin (XR Rig).prefab")
                            ?? throw new InvalidOperationException("Import the XR Interaction Toolkit Starter Assets sample first (Package Manager > XR Interaction Toolkit > Samples).");
            var flight = aircraft.GetComponent<ControlSurfaceRig>();
            var eye = flight.pilotEye;
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigSource);
            rig.name = "Seated XR Origin";
            var origin = rig.GetComponent<XROrigin>();
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset = 1.2f;
            if (origin.CameraFloorOffsetObject != null)   // starter rig ships at 1.36 m; keep the eye on PilotEye
                origin.CameraFloorOffsetObject.transform.localPosition = new Vector3(0f, origin.CameraYOffset, 0f);
            rig.transform.SetParent(aircraft.transform, false);
            rig.transform.SetPositionAndRotation(eye.position - aircraft.transform.up * origin.CameraYOffset, aircraft.transform.rotation);
            var locomotion = rig.transform.Find("Locomotion");
            if (locomotion != null) locomotion.gameObject.SetActive(false);
            foreach (var (name, hand) in new[] { ("Left Controller", Hand.Left), ("Right Controller", Hand.Right) })
            {
                var controller = rig.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
                if (controller != null) controller.gameObject.AddComponent<CockpitHand>().hand = hand;
            }
            var character = rig.GetComponent<CharacterController>();
            if (character != null) character.enabled = false;
            var cam = origin.Camera;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = ViewDistance + 500f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = SkyColour;          // matches the fog so the horizon blends
            cam.allowHDR = false;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(origin);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cam);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cam.GetUniversalAdditionalCameraData());
            foreach (var hudR in aircraft.GetComponentsInChildren<AeroSimVR.Avionics.HudRenderer>(true))
            { hudR.eye = cam.transform; PrefabUtility.RecordPrefabInstancePropertyModifications(hudR); }
            if (character != null) PrefabUtility.RecordPrefabInstancePropertyModifications(character);

            var session = new GameObject("Simulation Session");
            var calibration = session.AddComponent<SeatCalibration>();
            calibration.origin = origin;
            var seatAdjuster = aircraft.GetComponent<SeatAdjuster>();
            calibration.eyeAnchor = seatAdjuster != null && seatAdjuster.eyeAnchor != null ? seatAdjuster.eyeAnchor : eye;
            if (seatAdjuster != null) { seatAdjuster.origin = origin; PrefabUtility.RecordPrefabInstancePropertyModifications(seatAdjuster); }
            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
            var simulatorSource = ProjectSetup.DeviceSimulatorPrefab()
                                  ?? throw new InvalidOperationException("Import XRI XR Device Simulator first.");
            var simulator = (GameObject)PrefabUtility.InstantiatePrefab(simulatorSource);
            simulator.name = "Desktop XR Simulator (Editor Only)";
            simulator.tag = "EditorOnly";
            PrefabUtility.RecordPrefabInstancePropertyModifications(simulator);
        }

        static void Capture(Camera camera, string path)
        {
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
            var previous = RenderTexture.active;
            bool wasEnabled = camera.enabled;
            try
            {
                camera.enabled = true;
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally
            {
                camera.targetTexture = null;
                camera.enabled = wasEnabled;
                RenderTexture.active = previous;
                Object.DestroyImmediate(rt);
            }
        }
    }
}
