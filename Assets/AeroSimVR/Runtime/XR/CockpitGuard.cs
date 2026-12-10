using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Hinged flip cover over a critical switch (APU, engines). A trigger press lifts or closes it; the switch it
    /// protects (<see cref="CockpitToggleSwitch.guard"/>) only accepts presses while it is open. What closing does
    /// depends on <see cref="closeAction"/>: a slotted cover (engines) closes over the switch in either position and
    /// leaves it alone; a solid cover with <see cref="CloseAction.ForceOff"/> (APU) pushes the switch to OFF.
    /// </summary>
    public sealed class CockpitGuard : CockpitPokeControl
    {
        public enum CloseAction { LeaveSwitch, ForceOff }

        [Tooltip("LeaveSwitch: slotted cover, the switch keeps its position. ForceOff: closing the cover turns the function off.")]
        public CloseAction closeAction = CloseAction.LeaveSwitch;
        [Tooltip("Function the cover protects (used by ForceOff).")]
        public SwitchFunction function;
        [Tooltip("Cover mesh; its origin is on the hinge.")]
        public Transform lid;
        [Tooltip("Hinge axis in aircraft space.")]
        public Vector3 axis = Vector3.forward;
        [Tooltip("Signed lift angle when open (sign chosen so the cover swings toward the pilot).")]
        public float openDegrees = 110f;
        [Min(0.01f)] public float swingSeconds = 0.15f;
        public bool startOpen;

        public bool IsOpen { get; private set; }
        float shown;            // 0 closed .. 1 open
        Quaternion restRot; bool hasRest;

        void Awake() => IsOpen = startOpen;

        protected override void OnPress(CockpitHand hand) => SetOpen(!IsOpen);

        public void SetOpen(bool open)
        {
            bool closing = IsOpen && !open;
            IsOpen = open;
            if (closing && closeAction == CloseAction.ForceOff && systems != null && systems.Get(function) != 0)
                systems.SetSwitch(function, 0);
        }

        void EnsureRest()
        {
            if (lid == null || hasRest) return;
            restRot = Quaternion.Inverse(Frame.rotation) * lid.rotation;
            shown = IsOpen ? 1f : 0f;
            hasRest = true;
        }

        void LateUpdate() => SyncVisual(Time.deltaTime);

        /// <summary>Moves the cover toward its state; dt &lt;= 0 snaps.</summary>
        public void SyncVisual(float dt)
        {
            if (lid == null) return;
            EnsureRest();
            float target = IsOpen ? 1f : 0f;
            shown = dt <= 0f ? target : Mathf.MoveTowards(shown, target, dt / swingSeconds);
            lid.rotation = Frame.rotation * Quaternion.AngleAxis(openDegrees * shown, axis) * restRot;
        }
    }
}
