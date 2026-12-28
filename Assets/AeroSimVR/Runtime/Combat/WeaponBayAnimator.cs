using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>Swings the weapon-bay doors open and shut (demand from the WPN BAY switch or a missile launch).</summary>
    public sealed class WeaponBayAnimator : MonoBehaviour
    {
        [System.Serializable]
        public sealed class Door { public Transform door; public Vector3 localAxis = Vector3.right; public float openDegrees = 95f; [System.NonSerialized] public Quaternion rest; [System.NonSerialized] public bool hasRest; }
        public WeaponSystem weapons;
        public Door[] doors = System.Array.Empty<Door>();
        [Min(0.05f)] public float travelSeconds = 0.15f;
        public float Position { get; private set; }

        void Update() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            float goal = weapons != null ? weapons.BayDemand : 0f;
            if (Mathf.Approximately(goal, Position)) return;
            Position = Mathf.MoveTowards(Position, goal, dt / travelSeconds);
            foreach (var d in doors)
            {
                if (d.door == null || !d.door.IsChildOf(transform)) continue;      // torn off
                if (d.door.TryGetComponent(out Flight.BreakablePart part)) part.Openness = Position;
                if (!d.hasRest) { d.rest = d.door.localRotation; d.hasRest = true; }
                d.door.localRotation = d.rest * Quaternion.AngleAxis(d.openDegrees * Mathf.SmoothStep(0f, 1f, Position), d.localAxis);
            }
        }
    }
}
