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
            Vector3 local = Frame.InverseTransformPoint(hand != null ? hand.Pose.position : PressCentre + Frame.TransformDirection(pressAxis) * 0.01f);
            Vector3 centre = Frame.InverseTransformPoint(PressCentre);
            direction = Vector3.Dot(local - centre, pressAxis) >= 0f ? 1 : -1;
            Tilt(direction);
        }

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
