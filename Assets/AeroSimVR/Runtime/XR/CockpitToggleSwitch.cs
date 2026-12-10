using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Maintained switch / lever bound to an AircraftSystems function. Each press advances to the next position
    /// (2-position toggles flip; 3-position flaps cycle UP → HALF → FULL → UP). The visual follows the system state,
    /// so switches also move when the function is changed from a controller shortcut. An optional
    /// <see cref="CockpitGuard"/> blocks presses until its cover is lifted.
    /// </summary>
    public sealed class CockpitToggleSwitch : CockpitPokeControl
    {
        public SwitchFunction function;
        [Tooltip("Moving part (lever/handle); its origin is the hinge.")]
        public Transform lever;
        public enum Motion { Rotate, Slide }
        public Motion motion = Motion.Rotate;
        [Tooltip("Hinge axis (Rotate) or slide direction (Slide), in aircraft space.")]
        public Vector3 axis = Vector3.right;
        [Tooltip("Lever angle (deg) or slide (m) at each position.")]
        public float[] positionValues = { -25f, 25f };
        [Tooltip("Optional flip cover; the switch cannot be pressed while it is closed.")]
        public CockpitGuard guard;

        Quaternion restRot; Vector3 restPos; bool hasRest;

        public override bool CanPress => guard == null || guard.IsOpen;

        protected override void OnPress(CockpitHand hand) { if (systems != null) systems.Cycle(function); }

        void EnsureRest()
        {
            if (lever == null || hasRest) return;
            restRot = Quaternion.Inverse(Frame.rotation) * lever.rotation;
            restPos = lever.localPosition;
            hasRest = true;
        }

        void LateUpdate() => SyncVisual();

        public void SyncVisual()
        {
            if (lever == null || systems == null || positionValues.Length == 0) return;
            EnsureRest();
            float v = positionValues[Mathf.Clamp(systems.Get(function), 0, positionValues.Length - 1)];
            if (motion == Motion.Rotate)
                lever.rotation = Frame.rotation * Quaternion.AngleAxis(v, axis) * restRot;
            else
            {
                Vector3 world = Frame.TransformDirection(axis);
                Vector3 dir = lever.parent != null ? lever.parent.InverseTransformDirection(world) : world;
                lever.localPosition = restPos + dir.normalized * v;
            }
        }
    }
}
