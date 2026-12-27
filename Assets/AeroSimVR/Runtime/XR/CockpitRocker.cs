using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Two-way momentary rocker for the seat: pressing the forward half drives +, the aft half drives −,
    /// for as long as the trigger is held.
    /// </summary>
    public sealed class CockpitRocker : CockpitPokeControl
    {
        public SeatAdjuster seat;
        public bool vertical = true;   // true: up/down, false: forward/aft
        public Transform rockerVisual;
        [Tooltip("Aircraft-space direction of the rocker's '+' half (forward on a console, panel-up on a vertical face).")]
        public Vector3 pressAxis = Vector3.forward;
        int direction;
        Quaternion rest; bool hasRest;

        protected override void OnPress(CockpitHand hand)
        {
            direction = hand == null ? 1 : Half(hand.FingerTip);
            Tilt(direction);
        }

        int Half(Vector3 at) => Vector3.Dot(Frame.InverseTransformPoint(at) - Frame.InverseTransformPoint(PressCentre), pressAxis) >= 0f ? 1 : -1;
        /// <summary>The finger rests on the half it will press.</summary>
        public override Vector3 ContactPoint(Vector3 from) => PressCentre + Frame.TransformDirection(pressAxis).normalized * (0.009f * Half(from));

        public void PressDirection(int dir) { direction = dir; Tilt(dir); }

        public override void HoldUpdate(CockpitHand hand, float dt) => Drive(dt);
        public void Drive(float dt) { if (seat != null && direction != 0) seat.Nudge(vertical ? Vector2.up * direction : Vector2.right * direction, dt); }

        protected override void OnRelease(CockpitHand hand) { direction = 0; Tilt(0); }

        void Tilt(int dir)
        {
            if (rockerVisual == null) return;
            if (!hasRest) { rest = Quaternion.Inverse(Frame.rotation) * rockerVisual.rotation; hasRest = true; }
            rockerVisual.rotation = Frame.rotation * Quaternion.AngleAxis(dir * 12f, Vector3.right) * rest;
        }
    }
}
