using AeroSimVR.World;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// Targets for training flights: vehicles and buildings on the ground, and unarmed target jets that fly a round and defend
    /// themselves but never shoot. Whatever is destroyed comes back after a while.
    /// </summary>
    public sealed class PracticeRange : MonoBehaviour
    {
        [System.Serializable]
        public struct Drone { public string name; public Vector3 centre; public float radius, speed; }

        public CombatTarget[] ground = System.Array.Empty<CombatTarget>();
        public GameObject dronePrefab;
        public Drone[] drones = System.Array.Empty<Drone>();
        [Min(5)] public float respawnSeconds = 45f;

        CombatTarget[] flying; float[] groundTimer, airTimer;

        public CombatTarget[] Flying => flying;

        void Start()
        {
            groundTimer = new float[ground.Length]; airTimer = new float[drones.Length]; flying = new CombatTarget[drones.Length];
            foreach (var t in ground) { Vector3 p = t.transform.position; p.y = WorldTerrain.HeightAt(p); t.transform.position = p; }
            for (int i = 0; i < drones.Length; i++) Launch(i);
        }

        void Update()
        {
            for (int i = 0; i < ground.Length; i++)
            {
                if (ground[i].Alive || (groundTimer[i] += Time.deltaTime) < respawnSeconds) continue;
                groundTimer[i] = 0f; ground[i].Repair();
                foreach (var g in ground[i].hideOnDestroy) if (g != null) g.SetActive(true);
            }
            for (int i = 0; i < flying.Length; i++)
                if ((flying[i] == null || !flying[i].gameObject.activeSelf) && (airTimer[i] += Time.deltaTime) >= respawnSeconds) { airTimer[i] = 0f; if (flying[i] != null) Destroy(flying[i].gameObject); Launch(i); }
        }

        void Launch(int i)
        {
            if (dronePrefab == null) return;
            const int corners = 8; var d = drones[i]; var route = new Vector3[corners];
            for (int k = 0; k < corners; k++)
            {
                float a = k * Mathf.PI * 2f / corners; Vector3 p = transform.position + d.centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * d.radius;
                p.y = Mathf.Max(d.centre.y, WorldTerrain.HeightAt(p) + 600f); route[k] = p;
            }
            var go = Instantiate(dronePrefab, route[0], Quaternion.LookRotation(route[1] - route[0]), transform); go.name = d.name;
            var ai = go.GetComponent<AiJet>(); ai.mode = AiJet.Mode.Route; ai.route = route; ai.missiles = ai.radarMissiles = 0;
            // The first one hardly defends itself; the others know a little.
            ai.flares = ai.chaff = i == 0 ? 0 : 3; ai.notchError = i == 0 ? 60f : 30f; ai.cruiseSpeed = d.speed;
            flying[i] = go.GetComponent<CombatTarget>(); flying[i].team = Team.Hostile; flying[i].displayName = d.name;
        }
    }
}
