using System.Collections.Generic;
using AeroSimVR.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AeroSimVR.Editor
{
    /// <summary>Makes Resources/CombatKit.asset and the practice range near the airport (see <see cref="CombatKit"/>).</summary>
    public static class CombatKitBuilder
    {
        const string Folder = ProjectSetup.Root + "/Resources", KitPath = Folder + "/CombatKit.asset", RangePath = GameContent.PrefabDir + "/PracticeRange.prefab";
        /// <summary>Middle of the range in the airport's coordinates; IslandShape keeps this place level.</summary>
        public static readonly Vector3 Centre = new(-3200f, 0f, 10500f);
        static readonly Color Olive = new(.27f, .30f, .20f), Dark = new(.16f, .17f, .18f), White = new(.85f, .86f, .86f), Red = new(.70f, .13f, .09f), Sand = new(.46f, .42f, .33f), Rust = new(.48f, .24f, .15f);

        [MenuItem("AeroSim VR/Setup/Build Combat Kit and Practice Range")]
        public static void Build()
        {
            ProjectSetup.Folder(Folder); ProjectSetup.Folder(GameContent.PrefabDir);
            var kit = AssetDatabase.LoadAssetAtPath<CombatKit>(KitPath);
            if (kit == null) { kit = ScriptableObject.CreateInstance<CombatKit>(); AssetDatabase.CreateAsset(kit, KitPath); }
            kit.glow = GameContent.GlowMaterial(); kit.smoke = GameContent.SmokeMaterial(); kit.explosionNear = Clip("fx_explosion_near"); kit.explosionFar = Clip("fx_explosion_far");
            kit.missileLaunch = Clip("fx_missile_launch"); kit.thunder = Clip("fx_thunder1"); kit.range = Range();
            EditorUtility.SetDirty(kit); AssetDatabase.SaveAssets();
            Debug.Log("[AeroSim] Combat kit and practice range built.");
        }

        static AudioClip Clip(string n) => AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectSetup.Root + "/Audio/" + n + ".wav");

        static GameObject Range()
        {
            var root = new GameObject("PracticeRange"); var range = root.AddComponent<PracticeRange>(); var list = new List<CombatTarget>();
            void Add(string name, Vector2 at, float yaw, Mesh mesh, float health, float radius, float blast)
            {
                var g = new GameObject(name); g.transform.SetParent(root.transform, false); g.transform.SetPositionAndRotation(Centre + new Vector3(at.x, 0f, at.y), Quaternion.Euler(0f, yaw, 0f));
                var t = g.AddComponent<CombatTarget>(); t.displayName = name.ToUpperInvariant(); t.team = Team.Hostile; t.airborne = false; t.maxHealth = health; t.hitRadius = radius; t.explosionSize = blast;
                t.hideOnDestroy = new[] { Body("Body", mesh, g.transform) }; list.Add(t);
            }
            Mesh truck = Truck(), tank = Tank(), shed = Shed(), radar = Radar(), stack = Containers();
            for (int i = 0; i < 6; i++) Add("Truck " + (i + 1), new Vector2(-360f + i * 32f, 260f + i * 9f), 74f, truck, 30f, 6f, 20f);
            for (int i = 0; i < 4; i++) Add("Tank " + (i + 1), new Vector2(260f + i % 2 * 70f, 120f + i / 2 * 80f), 200f + i * 17f, tank, 60f, 6f, 22f);
            Add("Depot 1", new Vector2(-150f, -260f), 10f, shed, 140f, 20f, 36f); Add("Depot 2", new Vector2(-60f, -285f), 10f, shed, 140f, 20f, 36f);
            Add("Radar", new Vector2(120f, -210f), 30f, radar, 90f, 11f, 30f);
            Add("Bullseye", new Vector2(0f, 0f), 0f, stack, 120f, 14f, 32f);
            // rings around the bullseye: thick enough not to flicker against the ground, and never destroyed
            var rings = new PropMesh();
            foreach (var (r, k) in new[] { (30f, Red), (75f, White), (150f, White) })
                for (int i = 0; i < 40; i++) { float a = i * Mathf.PI * 2f / 40f; if (i % 10 == 0 && r > 100f) continue; rings.Box(new Vector3(Mathf.Sin(a) * r, -3f, Mathf.Cos(a) * r), new Vector3(r * .115f, 3.8f, 4f), k, a * Mathf.Rad2Deg); }
            var mark = Body("Rings", GameContent.SaveMesh(rings.Build("Range_Rings"), "Range_Rings"), list[^1].transform); mark.transform.localPosition = Vector3.zero;
            range.ground = list.ToArray();
            range.dronePrefab = GameContent.AiJetPrefab(FA18InspiredImport.Hornet, "AI_Bandit", GameContent.PaintVariant(FA18InspiredImport.Hornet, "FA18Inspired_Splinter"));
            range.drones = new[]
            {
                new PracticeRange.Drone { name = "TARGET 1", centre = new Vector3(-2000f, 2600f, 17000f), radius = 5200f, speed = 190f },
                new PracticeRange.Drone { name = "TARGET 2", centre = new Vector3(2500f, 4200f, 24000f), radius = 7000f, speed = 220f },
                new PracticeRange.Drone { name = "TARGET 3", centre = new Vector3(4500f, 1500f, 13500f), radius = 3600f, speed = 170f },
            };
            var p = PrefabUtility.SaveAsPrefabAsset(root, RangePath); Object.DestroyImmediate(root); return p;
        }

        static GameObject Body(string name, Mesh mesh, Transform parent)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = GameContent.PropMaterial(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return g;
        }

        static Mesh Save(PropMesh m, string name) => GameContent.SaveMesh(m.Build(name), name);

        static Mesh Truck()
        {
            var m = new PropMesh(); m.Box(new Vector3(0, .8f, -.6f), new Vector3(2.6f, .5f, 8.4f), Dark); m.Box(new Vector3(0, 1.3f, -1.6f), new Vector3(2.7f, 2.1f, 5.8f), Olive); m.Box(new Vector3(0, 1.1f, 2.7f), new Vector3(2.5f, 1.9f, 2.1f), Olive);
            for (int i = 0; i < 3; i++) m.Box(new Vector3(0, 0, -3.6f + i * 3.1f), new Vector3(2.8f, 1.1f, 1.1f), Dark); return Save(m, "Range_Truck");
        }

        static Mesh Tank()
        {
            var m = new PropMesh(); m.Box(new Vector3(0, .5f, 0), new Vector3(3.4f, 1f, 7f), Olive); foreach (float s in new[] { -1f, 1f }) m.Box(new Vector3(1.5f * s, 0, 0), new Vector3(.7f, 1.1f, 7.4f), Dark);
            m.Box(new Vector3(0, 1.5f, -.4f), new Vector3(2.3f, .9f, 3.1f), Olive); m.Rod(new Vector3(0, 1.95f, 1.1f), new Vector3(0, 2.1f, 6f), .11f, 6, Dark); return Save(m, "Range_Tank");
        }

        static Mesh Shed()
        {
            var m = new PropMesh(); m.Box(new Vector3(0, -2f, 0), new Vector3(24, 9, 40), Sand); m.Box(new Vector3(0, 7f, 0), new Vector3(18, 2.6f, 40), Rust); for (int i = 0; i < 3; i++) m.Box(new Vector3(12.1f, 0, -12f + i * 12f), new Vector3(.3f, 5f, 7f), Dark); return Save(m, "Range_Depot");
        }

        static Mesh Radar()
        {
            var m = new PropMesh(); m.Box(new Vector3(0, -1f, 0), new Vector3(9, 5, 7), Olive); m.Cylinder(new Vector3(0, 4, 0), 1f, .8f, 8, 8, Dark); m.Box(new Vector3(0, 12, 0), new Vector3(11, 4.4f, .7f), White); return Save(m, "Range_Radar");
        }

        static Mesh Containers()
        {
            var m = new PropMesh(); foreach (var (x, y, z, k) in new[] { (-3f, -.5f, 0f, Red), (0f, -.5f, 0f, White), (3f, -.5f, 0f, Rust), (-1.5f, 2.1f, 0f, White), (1.5f, 2.1f, 0f, Red), (0f, 4.7f, 0f, Rust) }) m.Box(new Vector3(x, y, z), new Vector3(2.5f, 2.6f, 12f), k); return Save(m, "Range_Containers");
        }
    }
}
