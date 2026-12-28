using System;
using System.Collections.Generic;
using AeroSimVR.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static FlightSim.EnvironmentTools.AirportLayoutBuilder;
using static FlightSim.EnvironmentTools.MeshKit;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Dresses the airport (Task 1.2): hangars, control tower, buildings, vehicles, lights, signs, trees and the
    /// boarding stand. Props are saved as prefabs, then placed under Environment_Airport/Dressing, which is rebuilt each
    /// time; hand-placed objects belong next to it, not inside it. Does not save the scene.
    ///
    /// Placement rules: nothing but the boarding stand within 30 m of the parked jet (teleport area), nothing solid
    /// near the taxi route or runway, and nothing over 30 m tall near the fly-by path.
    /// All lamps are emissive or glow points only: the scene keeps a single real-time light.
    /// </summary>
    public static class AirportDressingBuilder
    {
        const string DressingName = "Dressing";
        const string PrefabFolder = Folder + "/Prefabs";

        static Material[] slots;   // indexed by MeshKit slot: palette, lamps, corrugated metal
        static Transform dressing;

        [MenuItem("Flight Sim/Environment/Rebuild Airport Dressing")]
        public static void Build()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                Debug.LogError("[Airport] Open " + ScenePath + " first.");
                return;
            }
            foreach (string f in new[] { "/Materials", "/Meshes", "/Prefabs" }) EnsureFolder(Folder + f);
            slots = Materials();

            Transform root = FindOrCreateRoot(scene);
            Transform old = root.Find(DressingName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            dressing = Child(root, DressingName);

            Buildings();
            Vehicles();
            ApronAndRunwayLights();
            Signs();
            Trees();
            foreach (Transform t in dressing.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic
                    | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);

            RenderingOptimiser.CombineAirport();

            BoardingStand();   // not static: the walkthrough may need to hide or move it before taxiing

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Airport] Dressing rebuilt.");
        }

        // ---------- Buildings ----------

        static void Buildings()
        {
            Transform group = Child(dressing, "Buildings");
            GameObject hangar = Prefab("Hangar", Hangar,
                Solid(-21.75f, 4f, -18f, 0.5f, 8f, 36f), Solid(21.75f, 4f, -18f, 0.5f, 8f, 36f), Solid(0f, 6f, -35.75f, 44f, 12f, 0.5f),
                Solid(0f, 10.8f, -18f, 44f, 5f, 36f), Solid(-18.5f, 4f, -0.2f, 7f, 8f, 1f), Solid(18.5f, 4f, -0.2f, 7f, 8f, 1f));
            for (int i = 0; i < 3; i++)
            {
                float x = -70f + i * 70f;
                Place(group, hangar, "Hangar_" + (i + 1), new Vector3(x, 0f, -102f), 0f);
                Label(group, "HangarNumber_" + (i + 1), (i + 1).ToString(), new Vector3(x, 10.4f, -101.35f), Vector3.forward, 2.6f, Color.white);
            }

            // Maintenance hangar on the runway side, so the view across the jet from its left is not empty.
            Place(group, hangar, "Hangar_4", new Vector3(122f, 0f, -20f), 270f);
            Label(group, "HangarNumber_4", "4", new Vector3(121.35f, 10.4f, -20f), Vector3.left, 2.6f, Color.white);
            GameObject radar = Prefab("RadarDome", RadarDome, Solid(0f, 7f, 0f, 7f, 14f, 7f));
            Place(group, radar, "RadarDome", new Vector3(142f, 0f, -72f), 0f);

            GameObject tower = Prefab("ControlTower", ControlTower, Solid(0f, 3.5f, 0f, 16f, 7f, 12f), Solid(0f, 16f, 0f, 7f, 32f, 7f));
            Place(group, tower, "ControlTower", new Vector3(-150f, 0f, 55f), 90f);

            GameObject ops = Prefab("OperationsBuilding", k => Office(k, 54f, 14f, 8f), Solid(0f, 4f, 0f, 54f, 8f, 14f));
            Place(group, ops, "OperationsBuilding", new Vector3(-138f, 0f, -5f), 90f);
            Label(group, "OperationsName", "SEECS FLIGHT OPERATIONS", new Vector3(-130.6f, 7.2f, -5f), Vector3.right, 1.3f, Color.white);

            GameObject fire = Prefab("FireStation", FireStation, Solid(0f, 3.5f, 0f, 30f, 7f, 16f), Solid(-12f, 6f, -5f, 5f, 12f, 5f));
            Place(group, fire, "FireStation", new Vector3(-65f, 0f, 118f), 180f);
            Label(group, "FireStationName", "FIRE RESCUE", new Vector3(-65f, 6.1f, 109.7f), Vector3.back, 1.2f, Color.white);

            GameObject warehouse = Prefab("Warehouse", Warehouse, Solid(0f, 4.5f, 0f, 46f, 9f, 24f));
            Place(group, warehouse, "Warehouse", new Vector3(10f, 0f, 124f), 180f);

            GameObject tank = Prefab("FuelTank", FuelTank, Solid(0f, 4f, 0f, 11f, 8f, 11f));
            Place(group, tank, "FuelTank_1", new Vector3(-142f, 0f, -62f), 0f);
            Place(group, tank, "FuelTank_2", new Vector3(-142f, 0f, -79f), 0f);
        }

        /// <summary>44 x 36 m arched hangar, front at z = 0 facing +Z, doors slid open, 30 m wide opening.</summary>
        static void Hangar(MeshKit k)
        {
            const float hw = 22f, depth = 36f, wall = 8f, rise = 5f, open = 15f, t = 0.3f;
            k.Quad(P(-hw, 0.02f, -depth), P(hw, 0.02f, -depth), P(hw, 0.02f, 2f), P(-hw, 0.02f, 2f), Vector3.up, Floor);
            foreach (float s in new[] { -1f, 1f })
            {
                k.Quad(P(s * hw, 0, 0), P(s * hw, wall, 0), P(s * hw, wall, -depth), P(s * hw, 0, -depth), P(s, 0, 0), Metres);
                k.Quad(P(s * (hw - t), 0, 0), P(s * (hw - t), wall, 0), P(s * (hw - t), wall, -depth), P(s * (hw - t), 0, -depth), P(-s, 0, 0), Interior);
                for (int panel = 0; panel < 2; panel++)   // door panels stacked at the sides
                    k.Box(P(s * (open + 3.4f + panel * 0.2f), wall * 0.5f, 0.35f + panel * 0.35f), P(6.8f, wall, 0.25f), panel == 0 ? LightGrey : Blue);
                k.Box(P(s * (open + 3.5f), wall * 0.5f, -0.15f), P(7f, wall, 0.3f), Metres);
            }
            k.Box(P(0, wall + 0.25f, 0.5f), P(hw * 2f, 0.5f, 1.1f), DarkGrey);   // door rail

            const int n = 12;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = Arch(i, n, hw, wall, rise), b = Arch(i + 1, n, hw, wall, rise);
                Vector3 back = P(0, 0, -depth), up = (a + b) * 0.5f - P(0, wall - 6f, 0);
                k.Quad(a + P(0, 0, 0.6f), b + P(0, 0, 0.6f), b + back, a + back, up, LightGrey);
                Vector3 down = P(0, -t, 0);
                k.Quad(a + down, b + down, b + back + down, a + back + down, -up, Interior);
                Vector3 a0 = P(a.x, wall, 0), b0 = P(b.x, wall, 0);
                k.Quad(a0, a, b, b0, Vector3.forward, Blue);                              // front gable
                k.Quad(P(a.x, 0, -depth), a + back, b + back, P(b.x, 0, -depth), Vector3.back, Metres);
                k.Quad(P(a.x, 0, t - depth), a + P(0, 0, t - depth), b + P(0, 0, t - depth), P(b.x, 0, t - depth), Vector3.forward, Interior);
                if (i % 3 == 0) foreach (float z in new[] { -9f, -18f, -27f }) k.Bar(a + P(0, -0.6f, z), b + P(0, -0.6f, z), 0.25f, LightGrey);
            }
            foreach (float z in new[] { -10f, -24f })
                for (int i = -1; i <= 1; i++) k.Box(P(i * 11f, 9.6f, z), P(3f, 0.15f, 0.5f), LampWhite);
            k.Box(P(-17f, 0.6f, -33f), P(6f, 1.2f, 1.2f), Blue);      // work benches and crates
            k.Box(P(15f, 0.9f, -32f), P(3f, 1.8f, 2f), Olive);
            k.Box(P(18f, 0.6f, -29f), P(1.6f, 1.2f, 1.6f), Yellow);
        }

        static Vector3 Arch(int i, int n, float halfWidth, float wall, float rise)
        {
            float a = Mathf.PI * i / n;
            return P(-Mathf.Cos(a) * halfWidth, wall + Mathf.Sin(a) * rise, 0f);
        }

        /// <summary>34 m control tower with a glazed cab, on a small base building.</summary>
        static void ControlTower(MeshKit k)
        {
            Office(k, 16f, 12f, 7f);
            k.Cylinder(P(0, 7f, 0), P(0, 25f, 0), 3.4f, 3f, 8, White, false);
            for (int i = 0; i < 4; i++) k.Box(P(0, 10f + i * 4f, 3.15f - i * 0.08f), P(1f, 1.6f, 0.2f), Glass);
            k.Cylinder(P(0, 24f, 0), P(0, 26f, 0), 3f, 6f, 8, LightGrey, false);
            k.Cylinder(P(0, 26f, 0), P(0, 26.3f, 0), 6.6f, 6.6f, 8, Grey);
            k.Cylinder(P(0, 26.3f, 0), P(0, 27.2f, 0), 4.9f, 5f, 8, White, false);
            k.Cylinder(P(0, 27.2f, 0), P(0, 30f, 0), 5f, 5.8f, 8, Glass, false);
            k.Cylinder(P(0, 30f, 0), P(0, 30.6f, 0), 6.4f, 6.4f, 8, Blue);
            for (int i = 0; i < 8; i++)   // window frames and gallery rail
            {
                float a = i * Mathf.PI / 4f, b = a + Mathf.PI / 4f;
                // Same corner directions as Cylinder uses for a vertical axis.
                Vector3 d = P(0, 0, 1) * Mathf.Cos(a) + P(1, 0, 0) * Mathf.Sin(a), e = P(0, 0, 1) * Mathf.Cos(b) + P(1, 0, 0) * Mathf.Sin(b);
                k.Bar(d * 5f + P(0, 27.2f, 0), d * 5.8f + P(0, 30f, 0), 0.18f, White);
                k.Bar(d * 6.4f + P(0, 26.3f, 0), d * 6.4f + P(0, 27.3f, 0), 0.07f, Yellow);
                k.Bar(d * 6.4f + P(0, 27.3f, 0), e * 6.4f + P(0, 27.3f, 0), 0.07f, Yellow);
            }
            k.Cylinder(P(1.5f, 30.6f, 0), P(1.5f, 34f, 0), 0.08f, 0.04f, 5, Grey);
            k.Cylinder(P(-1.5f, 30.6f, 0), P(-1.5f, 32f, 0), 0.8f, 0.8f, 8, White);
            k.Box(P(1.5f, 34.1f, 0), P(0.3f, 0.3f, 0.3f), LampRed);
        }

        /// <summary>Flat-roofed block centred on the origin, windows on every side, entrance on +Z.</summary>
        static void Office(MeshKit k, float width, float depth, float height)
        {
            k.Box(P(0, height * 0.5f, 0), P(width, height, depth), White);
            k.Box(P(0, height + 0.2f, 0), P(width + 0.6f, 0.4f, depth + 0.6f), Blue);
            k.Box(P(0, 0.25f, 0), P(width + 0.15f, 0.5f, depth + 0.15f), Grey);
            int floors = Mathf.Max(1, Mathf.FloorToInt(height / 3.4f));
            for (int f = 0; f < floors; f++)
            {
                float y = 1.9f + f * 3.4f;
                for (float x = -width * 0.5f + 2.5f; x <= width * 0.5f - 2.4f; x += 3.5f)
                    foreach (float s in new[] { -1f, 1f })
                        if (f > 0 || s < 0f || Mathf.Abs(x) > 2.8f) k.Box(P(x, y, s * depth * 0.5f), P(2.5f, 1.5f, 0.16f), Glass);
                foreach (float s in new[] { -1f, 1f }) k.Box(P(s * width * 0.5f, y, 0), P(0.16f, 1.5f, depth * 0.6f), Glass);
            }
            k.Box(P(0, 1.35f, depth * 0.5f), P(3f, 2.7f, 0.2f), Glass);
            k.Box(P(0, 2.95f, depth * 0.5f + 0.9f), P(4.4f, 0.2f, 2f), Blue);
            k.Box(P(width * 0.3f, height + 0.9f, 0), P(2.4f, 1.1f, 1.8f), LightGrey);   // rooftop plant
            k.Box(P(width * -0.25f, height + 0.8f, 1f), P(1.6f, 0.9f, 1.6f), LightGrey);
        }

        static void RadarDome(MeshKit k)
        {
            k.Box(P(0, 1.5f, 0), P(7f, 3f, 7f), White);
            k.Box(P(0, 1.2f, 3.5f), P(1.2f, 2.2f, 0.15f), Blue);
            foreach (float x in new[] { -2.2f, 2.2f })
                foreach (float z in new[] { -2.2f, 2.2f }) k.Bar(P(x, 3f, z), P(x, 8f, z), 0.3f, Grey);
            for (float s = -2.2f; s < 3f; s += 4.4f)
            {
                k.Bar(P(-2.2f, 3f, s), P(2.2f, 8f, s), 0.15f, Grey);
                k.Bar(P(s, 3f, 2.2f), P(s, 8f, -2.2f), 0.15f, Grey);
            }
            k.Cylinder(P(0, 8f, 0), P(0, 8.4f, 0), 3.8f, 3.8f, 12, LightGrey);
            for (int i = 0; i < 6; i++)   // sphere of radius 3.2 m, cut off at the platform
            {
                float a = Mathf.Lerp(-0.9f, Mathf.PI * 0.5f, i / 6f), b = Mathf.Lerp(-0.9f, Mathf.PI * 0.5f, (i + 1) / 6f);
                k.Cylinder(P(0, 10.9f + Mathf.Sin(a) * 3.2f, 0), P(0, 10.9f + Mathf.Sin(b) * 3.2f, 0), Mathf.Cos(a) * 3.2f, Mathf.Cos(b) * 3.2f, 14, White, false);
            }
        }

        static void FireStation(MeshKit k)
        {
            k.Box(P(0, 3.5f, 0), P(30f, 7f, 16f), White);
            k.Box(P(0, 7.2f, 0), P(30.6f, 0.4f, 16.6f), Red);
            for (int i = 0; i < 4; i++)
            {
                float x = -10.5f + i * 7f;
                k.Box(P(x, 2.4f, 8f), P(5.4f, 4.8f, 0.2f), Red);
                k.Box(P(x, 3.4f, 8.1f), P(4.6f, 0.6f, 0.1f), Glass);
            }
            k.Box(P(-12f, 6f, -5f), P(5f, 12f, 5f), White);
            k.Box(P(-12f, 12.2f, -5f), P(5.4f, 0.4f, 5.4f), Red);
        }

        static void Warehouse(MeshKit k)
        {
            const float w = 23f, d = 12f, h = 7.5f, ridge = 10.5f;
            foreach (float s in new[] { -1f, 1f })
            {
                k.Quad(P(-w, 0, s * d), P(-w, h, s * d), P(w, h, s * d), P(w, 0, s * d), P(0, 0, s), Metres);
                k.Quad(P(s * w, 0, -d), P(s * w, h, -d), P(s * w, h, d), P(s * w, 0, d), P(s, 0, 0), Metres);
                k.Quad(P(s * w, h, -d), P(s * w, h, d), P(s * w, ridge, 0), P(s * w, ridge, 0), P(s, 0, 0), Metres);
                k.Quad(P(-w - 0.4f, h - 0.1f, s * (d + 0.4f)), P(w + 0.4f, h - 0.1f, s * (d + 0.4f)), P(w + 0.4f, ridge, 0), P(-w - 0.4f, ridge, 0), P(0, 1, s), Grey);
            }
            for (int i = -1; i <= 1; i++) k.Box(P(i * 13f, 2.5f, d), P(5.5f, 5f, 0.2f), i == 0 ? Blue : LightGrey);
            int[] colours = { Red, Blue, Olive, Orange };
            for (int i = 0; i < 4; i++)   // shipping containers beside the building
                k.Box(P(w + 3.5f + (i % 2) * 3f, 1.3f + (i / 2) * 2.6f, 1f), P(2.4f, 2.6f, 6f), colours[i]);
        }

        static void FuelTank(MeshKit k)
        {
            k.Cylinder(P(0, 0, 0), P(0, 7f, 0), 5.5f, 5.5f, 20, White, false);
            k.Cylinder(P(0, 7f, 0), P(0, 8f, 0), 5.5f, 0.4f, 20, LightGrey);
            k.Cylinder(P(0, 5f, 0), P(0, 5.6f, 0), 5.53f, 5.53f, 20, Red, false);
            for (int s = -1; s <= 1; s += 2) k.Bar(P(s * 0.25f, 0, 5.8f), P(s * 0.25f, 7.6f, 5.8f), 0.06f, Yellow);
            for (int i = 0; i < 14; i++) k.Bar(P(-0.25f, 0.5f + i * 0.5f, 5.8f), P(0.25f, 0.5f + i * 0.5f, 5.8f), 0.04f, Yellow);
        }

        // ---------- Vehicles and ground equipment (all outside the 30 m teleport area) ----------

        static void Vehicles()
        {
            Transform group = Child(dressing, "Vehicles");
            GameObject truck = Prefab("FuelTruck", FuelTruck, Solid(0f, 1.6f, 0f, 2.5f, 3.2f, 9f));
            Place(group, truck, "FuelTruck", new Vector3(-48f, 0f, -34f), 25f);
            GameObject tug = Prefab("TowTractor", TowTractor, Solid(0f, 0.8f, 0f, 2.2f, 1.6f, 4f));
            Place(group, tug, "TowTractor", new Vector3(24f, 0f, -52f), -35f);
            GameObject gpu = Prefab("GroundPowerUnit", PowerUnit, Solid(0f, 0.9f, 0f, 1.6f, 1.8f, 2.8f));
            Place(group, gpu, "GroundPowerUnit", new Vector3(-22f, 0f, -48f), 70f);
            GameObject engine = Prefab("FireEngine", FireEngine, Solid(0f, 1.7f, 0f, 2.6f, 3.4f, 9f));
            Place(group, engine, "FireEngine", new Vector3(-48f, 0f, 96f), 180f);

            GameObject cone = Prefab("TrafficCone", k =>
            {
                k.Box(P(0, 0.02f, 0), P(0.4f, 0.04f, 0.4f), Black);
                k.Cylinder(P(0, 0.04f, 0), P(0, 0.35f, 0), 0.15f, 0.08f, 8, Orange, false);
                k.Cylinder(P(0, 0.35f, 0), P(0, 0.5f, 0), 0.08f, 0.05f, 8, White, false);
                k.Cylinder(P(0, 0.5f, 0), P(0, 0.7f, 0), 0.05f, 0.02f, 8, Orange);
            });
            Vector3[] cones = { P(-43, 0, -42), P(-54, 0, -40), P(-42, 0, -28), P(-53, 0, -26), P(-18, 0, -45), P(-26, 0, -45) };
            for (int i = 0; i < cones.Length; i++) Place(group, cone, "Cone_" + (i + 1), cones[i], 0f);
        }

        static void Wheels(MeshKit k, float x, float radius, params float[] z)
        {
            foreach (float at in z)
                foreach (float s in new[] { -1f, 1f })
                    k.Cylinder(P(s * (x - 0.18f), radius, at), P(s * (x + 0.18f), radius, at), radius, radius, 12, Black);
        }

        static void FuelTruck(MeshKit k)
        {
            Wheels(k, 1.05f, 0.5f, 3.1f, -1.8f, -3.1f);
            k.Box(P(0, 0.85f, 0), P(1.6f, 0.3f, 8.8f), DarkGrey);
            k.Box(P(0, 1.65f, 3.4f), P(2.4f, 1.5f, 1.9f), White);
            k.Box(P(0, 2.7f, 3.2f), P(2.2f, 0.7f, 1.4f), White);
            k.Box(P(0, 2.6f, 3.93f), P(2f, 0.65f, 0.1f), Glass);
            k.Box(P(0, 2.6f, 3.3f), P(2.26f, 0.55f, 0.9f), Glass);
            k.Cylinder(P(0, 1.95f, 2.2f), P(0, 1.95f, -4.3f), 1.15f, 1.15f, 14, White);
            k.Cylinder(P(0, 1.95f, -0.7f), P(0, 1.95f, -1.4f), 1.17f, 1.17f, 14, Red, false);
            k.Box(P(0, 1f, -4.35f), P(2.4f, 0.25f, 0.2f), Yellow);
            k.Box(P(0, 3.15f, 3.2f), P(0.5f, 0.18f, 0.2f), LampRed);
        }

        static void FireEngine(MeshKit k)
        {
            Wheels(k, 1.05f, 0.55f, 2.9f, -1.6f, -3f);
            k.Box(P(0, 0.9f, 0), P(2.3f, 0.35f, 8.8f), DarkGrey);
            k.Box(P(0, 2.05f, 3.2f), P(2.5f, 2.1f, 2.4f), Red);
            k.Box(P(0, 2.5f, 4.38f), P(2.2f, 0.9f, 0.1f), Glass);
            k.Box(P(0, 2.5f, 3.3f), P(2.56f, 0.8f, 1.3f), Glass);
            k.Box(P(0, 2f, -1.3f), P(2.5f, 2f, 6.2f), Red);
            k.Box(P(0, 1.7f, -1.3f), P(2.56f, 0.25f, 6.24f), White);
            k.Bar(P(-0.5f, 3.15f, 1.5f), P(-0.5f, 3.15f, -4.2f), 0.12f, LightGrey);
            k.Bar(P(0.5f, 3.15f, 1.5f), P(0.5f, 3.15f, -4.2f), 0.12f, LightGrey);
            for (int i = 0; i < 10; i++) k.Bar(P(-0.5f, 3.15f, 1.2f - i * 0.58f), P(0.5f, 3.15f, 1.2f - i * 0.58f), 0.07f, LightGrey);
            k.Box(P(0, 3.2f, 3.4f), P(1.8f, 0.2f, 0.3f), LampRed);
        }

        static void TowTractor(MeshKit k)
        {
            Wheels(k, 0.95f, 0.42f, 1.3f, -1.3f);
            k.Box(P(0, 0.75f, 0), P(1.8f, 0.6f, 3.9f), Yellow);
            k.Box(P(0, 1.2f, 1.2f), P(1.7f, 0.35f, 1.4f), Yellow);
            k.Box(P(0, 1.1f, -0.9f), P(1.4f, 0.2f, 0.5f), Black);
            k.Box(P(0, 1.4f, -1.15f), P(1.4f, 0.6f, 0.12f), Black);
            k.Bar(P(0, 1.2f, 0.4f), P(0, 1.55f, 0.1f), 0.06f, Black);
            k.Box(P(0, 0.6f, -2.05f), P(0.3f, 0.2f, 0.3f), DarkGrey);
            foreach (float s in new[] { -1f, 1f }) k.Box(P(s * 0.6f, 1f, 1.96f), P(0.22f, 0.16f, 0.05f), LampWhite);
        }

        static void PowerUnit(MeshKit k)
        {
            Wheels(k, 0.7f, 0.28f, 0.9f, -0.9f);
            k.Box(P(0, 1.05f, 0), P(1.5f, 1.3f, 2.6f), Yellow);
            k.Box(P(0, 1.2f, 1.31f), P(1.1f, 0.7f, 0.05f), Black);
            k.Box(P(0.76f, 1.2f, 0.2f), P(0.05f, 0.6f, 1.2f), DarkGrey);
            k.Cylinder(P(0.4f, 1.7f, -0.8f), P(0.4f, 2.05f, -0.8f), 0.07f, 0.07f, 8, DarkGrey);
            k.Bar(P(0, 0.45f, 1.3f), P(0, 0.25f, 2.3f), 0.08f, DarkGrey);
        }

        // ---------- Boarding stand ----------

        /// <summary>
        /// Steps up to the left cockpit sill (sill about x = -0.5, y = 2.2, z = 4.1). No colliders on purpose: the jet's
        /// wing sweeps over this spot when it taxis ahead, and a solid stand would break it.
        /// </summary>
        static void BoardingStand()
        {
            GameObject stand = Prefab("BoardingStand", k =>
            {
                const float width = 0.8f, top = 1.45f, half = width * 0.5f;
                k.Box(P(0f, top - 0.04f, 0f), P(0.8f, 0.08f, width), Yellow);
                for (int i = 0; i < 5; i++)
                    k.Box(P(-0.55f - i * 0.28f, top - (i + 1) * 0.24f, 0f), P(0.28f, 0.05f, width), LightGrey);
                foreach (float s in new[] { -half, half })
                {
                    k.Bar(P(-0.4f, top - 0.08f, s), P(-1.85f, 0.05f, s), 0.08f, Yellow);        // stringers
                    k.Bar(P(0.36f, 0f, s), P(0.36f, top, s), 0.07f, Yellow);                     // legs
                    k.Bar(P(-0.36f, 0f, s), P(-0.36f, top + 0.95f, s), 0.05f, Yellow);           // rail posts
                    k.Bar(P(0.36f, top, s), P(0.36f, top + 0.95f, s), 0.05f, Yellow);
                    k.Bar(P(0.36f, top + 0.95f, s), P(-0.36f, top + 0.95f, s), 0.05f, Yellow);   // hand rails
                    k.Bar(P(-0.36f, top + 0.95f, s), P(-1.8f, 0.95f, s), 0.05f, Yellow);
                    k.Bar(P(-1.8f, 0.1f, s), P(-1.8f, 0.95f, s), 0.05f, Yellow);
                    k.Bar(P(-0.36f, 0.3f, s), P(0.36f, top - 0.1f, s), 0.05f, Yellow);
                }
                k.Bar(P(0.36f, 0.12f, -half), P(0.36f, 0.12f, half), 0.06f, Yellow);
            });
            Place(dressing, stand, "BoardingStand", new Vector3(-1.5f, 0f, 4.1f), 0f);
        }

        // ---------- Lights ----------

        static void ApronAndRunwayLights()
        {
            Transform group = Child(dressing, "Lights");
            GameObject mast = Prefab("FloodlightMast", k =>
            {
                k.Cylinder(P(0, 0, 0), P(0, 0.8f, 0), 0.5f, 0.5f, 8, Yellow);
                k.Cylinder(P(0, 0.8f, 0), P(0, 20f, 0), 0.25f, 0.13f, 8, LightGrey, false);
                k.Box(P(0, 20f, 0), P(4.4f, 0.2f, 0.4f), Grey);
                for (int i = 0; i < 4; i++)
                {
                    var tilt = Quaternion.Euler(35f, 0f, 0f);
                    Vector3 at = P(-1.65f + i * 1.1f, 19.7f, 0.35f);
                    k.Box(at, P(0.8f, 0.6f, 0.25f), DarkGrey, tilt);
                    k.Box(at + tilt * P(0, 0, 0.14f), P(0.68f, 0.48f, 0.03f), LampWhite, tilt);
                }
            }, Solid(0f, 10f, 0f, 1f, 20f, 1f));
            Vector3[] masts = { P(-35, 0, -98), P(35, 0, -98), P(-117, 0, 25), P(-117, 0, -45), P(-30, 0, 98), P(45, 0, 98), P(117, 0, -52), P(117, 0, 16) };
            for (int i = 0; i < masts.Length; i++)   // each faces the middle of the apron
                Place(group, mast, "FloodlightMast_" + (i + 1), masts[i], Mathf.Atan2(-masts[i].x, -masts[i].z) * Mathf.Rad2Deg);

            Scatter(group, "RunwayLights", RunwayHousings());
            Scatter(group, "TaxiwayLights", TaxiwayLamps());
            LightPoints(group);
        }

        const string LightPointsName = "Light Points";
        static readonly List<Vector3> blues = new List<Vector3>();

        /// <summary>
        /// New runway paint and lights in the finished airport: keeps every other object, so the baked lighting stays valid.
        /// The lamps shine as glow points that know their direction (AeroSim/LightPoints), the boxes only carry them.
        /// </summary>
        [MenuItem("Flight Sim/Environment/Rebuild Runway Lights and Paint")]
        static void RebuildRunway()
        {
            Scene scene = SceneManager.GetActiveScene();
            Transform old = scene.path == ScenePath ? GameObject.Find(RootName + "/" + DressingName)?.transform : null;
            if (old == null) { Debug.LogError("[Airport] Open " + ScenePath + " first."); return; }
            dressing = old; slots = Materials();
            Repaint();
            Transform group = dressing.Find("Lights");
            foreach ((string name, MeshKit kit) in new[] { ("RunwayLights", RunwayHousings()), ("TaxiwayLights", TaxiwayLamps()) })
            {
                Mesh mesh = kit.Save(Folder + "/Meshes/" + name + ".asset", out List<int> used);
                group.Find(name).GetComponent<MeshFilter>().sharedMesh = mesh;
                group.Find(name).GetComponent<MeshRenderer>().sharedMaterials = used.ConvertAll(i => slots[i]).ToArray();
            }
            LightPoints(group);
            foreach (string number in new[] { "RunwayNumber_36", "RunwayNumber_18" })      // painted with the other marks now
            {
                Transform label = dressing.Find("Signs/" + number);
                if (label != null) UnityEngine.Object.DestroyImmediate(label.gameObject);
            }
            RenderingOptimiser.CombineAirport();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Airport] Runway lights and paint rebuilt.");
        }

        static MeshKit RunwayHousings()
        {
            var k = new MeshKit();
            AirfieldStandard.Lights(Standard(), new List<GameContent.Lamp>(), (at, size) => k.Box(at + Vector3.up * size.y * 0.5f, size, DarkGrey));
            return k;
        }

        /// <summary>One mesh for every lamp of the field. The Terrain scene shows the same one from afar (TerrainWorldBuilder).</summary>
        static void LightPoints(Transform group)
        {
            Transform old = group.Find(LightPointsName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var lamps = new List<GameContent.Lamp>();
            AirfieldStandard.Lights(Standard(), lamps, (at, size) => { });
            foreach (Vector3 p in blues) lamps.Add(new GameContent.Lamp { at = p, colour = AirfieldStandard.Blue, size = 0.35f, flashes = 1 });
            // Control tower: red lamp on the mast, beacon of a military field (two white flashes, one green).
            Vector3 tower = new Vector3(-150f, 0f, 55f);
            lamps.Add(new GameContent.Lamp { at = tower + P(0f, 34.3f, -1.5f), colour = AirfieldStandard.Red, size = 0.9f, flashes = 1 });
            lamps.Add(new GameContent.Lamp { at = tower + P(0f, 32.6f, 1.5f), colour = AirfieldStandard.White, size = 4f, period = 5f, lit = 0.14f, flashes = 2 });
            lamps.Add(new GameContent.Lamp { at = tower + P(0f, 32.6f, 1.5f), colour = AirfieldStandard.Green, size = 4f, period = 5f, lit = 0.06f, phase = 0.5f, flashes = 1 });
            var go = new GameObject(LightPointsName, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(group, false);
            go.GetComponent<MeshFilter>().sharedMesh = GameContent.LightMesh(LightMesh, lamps.ToArray());
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GameContent.LightMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            Debug.Log($"[Airport] {lamps.Count} lamps.");
        }
        internal const string LightMesh = "Airport_Light_Points";

        static MeshKit TaxiwayLamps()
        {
            blues.Clear();
            var taxi = new MeshKit();
            foreach (Rect r in TaxiRects())
            {
                bool alongZ = r.height > r.width;
                float length = alongZ ? r.height : r.width;
                int count = Mathf.Max(1, Mathf.RoundToInt(length / 30f));
                for (int i = 0; i <= count; i++)
                {
                    float f = (float)i / count;
                    if (alongZ) { Blue2(taxi, r.xMin - 1f, r.yMin + f * r.height); Blue2(taxi, r.xMax + 1f, r.yMin + f * r.height); }
                    else { Blue2(taxi, r.xMin + f * r.width, r.yMin - 1f); Blue2(taxi, r.xMin + f * r.width, r.yMax + 1f); }
                }
            }
            for (float x = -ApronHalfWidth; x <= ApronHalfWidth; x += 20f)
                foreach (float z in new[] { -ApronHalfDepth - 1f, ApronHalfDepth + 1f })
                    if (z > 0f || Mathf.Abs(Mathf.Repeat(x + 105f, 70f) - 35f) > 24f) Blue2(taxi, x, z);   // not across hangar doors
            for (float z = -ApronHalfDepth; z <= ApronHalfDepth; z += 20f)
                foreach (float x in new[] { -ApronHalfWidth - 1f, ApronHalfWidth + 1f })
                    if (x < 0f || Mathf.Abs(z + 20f) > 24f) Blue2(taxi, x, z);
            return taxi;
        }

        static Rect[] TaxiRects()
        {
            float west = ParallelX - TaxiHalf, east = ParallelX + TaxiHalf;
            return new[]
            {
                Rect.MinMaxRect(ApronHalfWidth, TaxiAZ - TaxiHalf, RunwayWest, TaxiAZ + TaxiHalf),
                Rect.MinMaxRect(west, TaxiAZ + TaxiHalf, east, TaxiCZ - TaxiHalf),
                Rect.MinMaxRect(east, TaxiBZ - TaxiHalf, RunwayWest, TaxiBZ + TaxiHalf),
                Rect.MinMaxRect(west, TaxiCZ - TaxiHalf, RunwayWest, TaxiCZ + TaxiHalf)
            };
        }

        static bool OnTaxiway(float x, float z)
        {
            foreach (Rect r in TaxiRects()) if (r.Contains(new Vector2(x, z))) return true;
            return false;
        }

        static void Blue2(MeshKit k, float x, float z)
        {
            bool onRunway = Mathf.Abs(x - RunwayX) < RunwayWidth * 0.5f + 2.5f && z > RunwayStart && z < RunwayEnd;
            if (!onRunway) Lamp(k, x, z, LampBlue);
        }

        /// <summary>Knee-high edge light. Skipped where a taxiway joins, so nothing stands on the pavement.</summary>
        static void Lamp(MeshKit k, float x, float z, int colour)
        {
            if (OnTaxiway(x, z)) return;
            k.Box(P(x, 0.1f, z), P(0.12f, 0.3f, 0.12f), DarkGrey);
            k.Box(P(x, 0.33f, z), P(0.22f, 0.18f, 0.22f), colour);
            if (colour == LampBlue) blues.Add(P(x, 0.4f, z));
        }

        // ---------- Signs ----------

        static void Signs()
        {
            Transform group = Child(dressing, "Signs");
            GameObject red = Prefab("Sign_Red", k => SignBoard(k, 2.8f, Red));
            GameObject black = Prefab("Sign_Black", k => SignBoard(k, 1.5f, Black));
            float hold = RunwayWest - 41f;
            Holding(group, red, black, "A", "36", hold, TaxiAZ);
            Holding(group, red, black, "B", "18-36", hold, TaxiBZ);
            Holding(group, red, black, "C", "18", hold, TaxiCZ);

            // Runway remaining, in thousands of feet, facing a jet taking off along +Z.
            GameObject board = Prefab("Sign_Distance", k => SignBoard(k, 1.6f, Black));
            for (int n = 1; n <= 10; n++)
            {
                float z = RunwayEnd - n * 304.8f;
                Vector3 at = P(RunwayX + RunwayWidth * 0.5f + 14f, 0f, z);
                Place(group, board, "Distance_" + n, at, 180f);
                Label(group, "DistanceText_" + n, n.ToString(), at + P(0, 0.95f, -0.12f), Vector3.back, 1.1f, Color.white);
            }

            GameObject sock = Prefab("Windsock", k =>
            {
                k.Cylinder(P(0, 0, 0), P(0, 6f, 0), 0.1f, 0.06f, 6, White);
                for (int i = 0; i < 5; i++)
                    k.Cylinder(P(0, 5.8f - i * 0.12f, 0.1f + i * 0.6f), P(0, 5.68f - i * 0.12f, 0.7f + i * 0.6f), 0.42f - i * 0.05f, 0.37f - i * 0.05f, 10, i % 2 == 0 ? Orange : White, false);
            });
            Place(group, sock, "Windsock", P(228f, 0f, 130f), 35f);
        }

        /// <summary>Board standing on two legs, front facing +Z.</summary>
        static void SignBoard(MeshKit k, float width, int colour)
        {
            k.Box(P(0, 0.95f, 0), P(width, 1.3f, 0.2f), colour);
            foreach (float s in new[] { -1f, 1f }) k.Box(P(s * width * 0.35f, 0.15f, 0), P(0.1f, 0.35f, 0.1f), Grey);
        }

        /// <summary>Runway sign and taxiway letter beside a holding line, facing a jet coming from the west.</summary>
        static void Holding(Transform group, GameObject red, GameObject black, string taxiway, string runway, float x, float z)
        {
            float side = z + TaxiHalf + 6f;
            Vector3 face = Vector3.left;
            Place(group, red, "Hold_" + taxiway, P(x, 0, side + 2.4f), 270f);
            Label(group, "HoldText_" + taxiway, runway, P(x - 0.12f, 0.95f, side + 2.4f), face, 0.95f, Color.white);
            Place(group, black, "Taxiway_" + taxiway, P(x, 0, side), 270f);
            Label(group, "TaxiwayText_" + taxiway, taxiway, P(x - 0.12f, 0.95f, side), face, 1f, new Color(1f, 0.8f, 0.1f));
        }

        // ---------- Trees ----------

        static void Trees()
        {
            Transform group = Child(dressing, "Trees");
            var random = new System.Random(14);
            float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            // Tree belts (x range, z range), all well clear of the runway and its approaches.
            (string name, float x0, float x1, float z0, float z1, int count)[] belts =
            {
                ("West", -330f, -200f, -260f, 520f, 120), ("South", -330f, 110f, -330f, -190f, 90),
                ("NorthWest", -260f, 60f, 190f, 420f, 70), ("East", 520f, 720f, -200f, 1500f, 130), ("EastFar", 540f, 800f, 1500f, 3300f, 90)
            };
            foreach (var belt in belts)
            {
                var k = new MeshKit();
                for (int i = 0; i < belt.count; i++)
                {
                    float x = R(belt.x0, belt.x1), z = R(belt.z0, belt.z1), h = R(8f, 16f), w = h * R(0.2f, 0.28f);
                    int leaf = random.Next(2) == 0 ? Leaf : LeafDark;
                    k.Cylinder(P(x, -0.1f, z), P(x, h * 0.25f, z), h * 0.03f, h * 0.025f, 4, Bark, false);
                    k.Cylinder(P(x, h * 0.18f, z), P(x, h * 0.72f, z), w, w * 0.35f, 6, leaf, false);
                    k.Cylinder(P(x, h * 0.55f, z), P(x, h, z), w * 0.72f, 0f, 6, leaf, false);
                }
                Scatter(group, "Trees_" + belt.name, k);
            }
        }

        // ---------- Helpers ----------

        static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);

        static Bounds Solid(float x, float y, float z, float width, float height, float depth) =>
            new Bounds(P(x, y, z), P(width, height, depth));

        /// <summary>Builds a prop mesh and saves it as a prefab with simple box colliders.</summary>
        static GameObject Prefab(string name, Action<MeshKit> build, params Bounds[] solids)
        {
            var kit = new MeshKit();
            build(kit);
            GameObject temp = Renderer(name, kit, null);
            foreach (Bounds b in solids)
            {
                var box = temp.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = b.size;
            }
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, PrefabFolder + "/" + name + ".prefab");
            UnityEngine.Object.DestroyImmediate(temp);
            return prefab;
        }

        static void Scatter(Transform parent, string name, MeshKit kit) => Renderer(name, kit, parent);

        static GameObject Renderer(string name, MeshKit kit, Transform parent)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = kit.Save(Folder + "/Meshes/" + name + ".asset", out List<int> used);
            go.GetComponent<MeshRenderer>().sharedMaterials = used.ConvertAll(i => slots[i]).ToArray();
            return go;
        }

        static void Place(Transform parent, GameObject prefab, string name, Vector3 position, float yaw)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>Text readable from the side "facing" points to. Height is the approximate capital height in metres.</summary>
        static void Label(Transform parent, string name, string text, Vector3 position, Vector3 facing, float height, Color colour, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var label = go.AddComponent<TextMeshPro>();
            label.text = text;
            label.color = colour;
            label.fontSize = height * 14f;   // capitals are about 0.07 m per point
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(height * Mathf.Max(1, text.Length), height * 1.4f);
            go.transform.localPosition = position;
            go.transform.localRotation = facing == Vector3.up
                ? Quaternion.Euler(90f, yaw, 0f)
                : Quaternion.LookRotation(-facing, Vector3.up);
        }

        static Material[] Materials()
        {
            Material props = Lit("Airport_Props", Color.white, 1f);
            if (props.GetTexture("_BaseMap") == null)
            {
                props.SetTexture("_BaseMap", AirportTextures.Get("Palette_Props"));
                props.SetFloat("_SmoothnessTextureChannel", 1f);   // smoothness from the palette's alpha
                props.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                EditorUtility.SetDirty(props);
            }
            Material lamps = Lit("Airport_Lamps", Color.white, 0.2f);
            if (lamps.GetTexture("_EmissionMap") == null)
            {
                Texture2D palette = AirportTextures.Get("Palette_Lamps");
                lamps.SetTexture("_BaseMap", palette);
                lamps.SetTexture("_EmissionMap", palette);
                lamps.SetColor("_EmissionColor", Color.white * 1.2f);
            }
            AirportLayoutBuilder.Glow(lamps);
            Material metal = Lit("Airport_Metal", new Color(0.78f, 0.8f, 0.81f), 0.3f);
            AirportTextures.Assign(metal, "Metal_Corrugated", 2f);
            return new[] { props, lamps, metal };
        }
    }
}
