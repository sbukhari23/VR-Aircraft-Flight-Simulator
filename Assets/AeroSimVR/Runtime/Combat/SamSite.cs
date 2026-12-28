using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// Surface-to-air missile battery. Its radar needs a clear line of sight to a target above the minimum height, so
    /// flying low inside the canyon keeps the jet hidden. Tracking takes a few seconds before each launch.
    /// </summary>
    [RequireComponent(typeof(CombatTarget))]
    public sealed class SamSite : MonoBehaviour
    {
        public CombatTarget target;
        public float range = 9000f, minHeight = 160f, trackSeconds = 5f, reloadSeconds = 16f;
        public Transform turret;
        public GameObject missileVisual;
        public Material missileTrail;
        public float Tracking { get; private set; }   // 0..1
        public bool SeesTarget { get; private set; }
        public int Launched { get; private set; }

        CombatTarget self; float reload, nextCheck;

        void Awake() => self = GetComponent<CombatTarget>();
        void FixedUpdate() => Step(Time.fixedDeltaTime);

        public void Step(float dt)
        {
            if (self == null) self = GetComponent<CombatTarget>();
            if (!self.Alive || target == null || !target.Alive) { Tracking = 0f; SeesTarget = false; return; }
            Vector3 eye = transform.position + Vector3.up * 8f;
            nextCheck -= dt; reload -= dt;
            if (nextCheck <= 0f)
            {
                nextCheck = 0.4f;
                Vector3 p = target.Position;
                SeesTarget = Vector3.Distance(eye, p) < range && p.y - World.WorldTerrain.HeightAt(p) > minHeight && World.WorldTerrain.LineOfSight(eye, p);
            }
            if (turret != null && SeesTarget)
            {
                Vector3 flat = Vector3.ProjectOnPlane(target.Position - turret.position, Vector3.up);
                if (flat.sqrMagnitude > 1f) turret.rotation = Quaternion.RotateTowards(turret.rotation, Quaternion.LookRotation(flat), 60f * dt);
            }
            Tracking = Mathf.MoveTowards(Tracking, SeesTarget && reload <= 0f ? 1f : 0f, dt / trackSeconds);
            if (Tracking < 1f) return;
            Tracking = 0f; reload = reloadSeconds; Launched++;
            Vector3 dir = ((target.Position - eye).normalized + Vector3.up * 0.9f).normalized;
            Missile.Launch(MissileKind.SurfaceToAir, eye, dir, dir * 40f, self, target, missileVisual, missileTrail);
        }
    }
}
