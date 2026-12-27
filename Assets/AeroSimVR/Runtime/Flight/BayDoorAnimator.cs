using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>Swings the bay doors open and shut (BAY switch).</summary>
    public sealed class BayDoorAnimator : MonoBehaviour
    {
        [System.Serializable]
        public sealed class Door { public Transform door; public Vector3 localAxis = Vector3.right; public float openDegrees = 95f; [System.NonSerialized] public Quaternion rest; [System.NonSerialized] public bool hasRest; }
        public AircraftSystems systems;
        public Door[] doors = System.Array.Empty<Door>();
        [Min(0.05f)] public float travelSeconds = 0.4f;
        public float Position { get; private set; }

        void Update() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            float goal = systems != null ? systems.Get(SwitchFunction.BayDoors) : 0f;
            if (Mathf.Approximately(goal, Position)) return;
            Position = Mathf.MoveTowards(Position, goal, dt / travelSeconds);
            foreach (var d in doors)
            {
                if (d.door == null || !d.door.IsChildOf(transform)) continue;      // torn off
                if (d.door.TryGetComponent(out BreakablePart part)) part.Openness = Position;
                if (!d.hasRest) { d.rest = d.door.localRotation; d.hasRest = true; }
                d.door.localRotation = d.rest * Quaternion.AngleAxis(d.openDegrees * Mathf.SmoothStep(0f, 1f, Position), d.localAxis);
            }
        }
    }
}
