using System.Linq;
using AeroSimVR.XR;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>How each hand lies on each grip: place and turn from the grab point (aircraft axes) and the finger joints.
    /// Written by 02_Models/Cockpit_Components/write_hand_fits.py; fit again when a grip or the glove changes shape.</summary>
    static class HandFits
    {
        public sealed class Fit
        {
            public readonly bool glassCockpit, throttle; public readonly Hand hand; public readonly Vector3 offset; public readonly Quaternion rotation; public readonly float[] fingers;
            public Fit(bool glassCockpit, bool throttle, Hand hand, Vector3 offset, Quaternion rotation, float[] fingers)
            { this.glassCockpit = glassCockpit; this.throttle = throttle; this.hand = hand; this.offset = offset; this.rotation = rotation; this.fingers = fingers; }
        }

        static readonly Fit[] All =
        {
            new(false, false, Hand.Left, new Vector3(-0.011f, -0.0612f, -0.0087f), new Quaternion(-0.13842f, -0.19366f, -0.06207f, 0.96927f), new[] { -10.1f, 44.5f, 43.3f, 34.8f, -10.4f, 56.7f, 48.1f, 42.9f, -1f, 66.6f, 45.7f, 35.4f, -6.3f, 62.9f, 30.2f, 24.5f, 46.6f, 65.3f, 90f, 34.2f, 25f }),
            new(false, false, Hand.Right, new Vector3(0.011f, -0.0612f, -0.0087f), new Quaternion(-0.13842f, 0.19366f, 0.06207f, 0.96927f), new[] { -10.3f, 43.9f, 44.1f, 34.7f, -10.4f, 55.3f, 49.8f, 42.1f, -0.7f, 67.9f, 43.9f, 35.7f, -6.3f, 63.1f, 29.7f, 24.6f, 46.7f, 65.2f, 90f, 34.1f, 25.5f }),
            new(false, true, Hand.Left, new Vector3(-0.0026f, 0.0181f, -0.0272f), new Quaternion(-0.10504f, -0.09131f, -0.64967f, 0.74736f), new[] { 1.1f, 5.2f, 40.4f, 33.1f, 3.5f, 2f, 60f, 48f, -2.5f, -5.2f, 53.2f, 40.5f, -6.9f, -5f, 23f, 21.5f, 22.9f, 38.3f, 51.3f, 26.4f, 16.3f }),
            new(false, true, Hand.Right, new Vector3(0.0024f, 0.0162f, -0.0266f), new Quaternion(-0.10504f, 0.09131f, 0.64967f, 0.74736f), new[] { 4.7f, -1.2f, 48.6f, 32.4f, 0.1f, 3.1f, 61.5f, 48f, -2.3f, -6.4f, 52.2f, 44.3f, -9.1f, -3f, 23.3f, 20.7f, 14.2f, 42.9f, 46.1f, 29.2f, 28.1f }),
            new(true, false, Hand.Left, new Vector3(-0.0087f, -0.0614f, -0.0077f), new Quaternion(-0.13842f, -0.19366f, -0.06207f, 0.96927f), new[] { -0.7f, 41f, 52.1f, 37.9f, -0f, 53.8f, 57.4f, 47f, -2.8f, 72.6f, 57.2f, 31.9f, -5.6f, 73.9f, 30.8f, 23.8f, 45.5f, 53.4f, 90f, 13.8f, 14.1f }),
            new(true, false, Hand.Right, new Vector3(0.0087f, -0.0614f, -0.0077f), new Quaternion(-0.13842f, 0.19366f, 0.06207f, 0.96927f), new[] { -0.7f, 41f, 52.1f, 37.9f, -0f, 53.8f, 57.4f, 47f, -2.8f, 72.6f, 57.2f, 31.9f, -5.6f, 73.9f, 30.8f, 23.8f, 45.5f, 53.4f, 90f, 13.8f, 14.1f }),
            new(true, true, Hand.Left, new Vector3(-0.0023f, 0.0157f, -0.0265f), new Quaternion(-0.10504f, -0.09131f, -0.64967f, 0.74736f), new[] { 10.6f, -3.2f, 56.4f, 42.5f, -0.4f, 5.4f, 73.4f, 55.3f, -1.9f, -8f, 48.1f, 61.6f, -6.1f, -8f, 31f, 28.3f, 17.4f, 32.2f, 30.9f, 14.5f, 22.9f }),
            new(true, true, Hand.Right, new Vector3(0.0023f, 0.0157f, -0.0265f), new Quaternion(-0.10504f, 0.09131f, 0.64967f, 0.74736f), new[] { 11.6f, 2.1f, 50.3f, 45.2f, -2.3f, 5.7f, 78.6f, 52f, 0.7f, -8f, 52.4f, 62f, -8.4f, -8f, 31.8f, 29.9f, 22.2f, 39.3f, 58.8f, 14.5f, 28.8f }),
        };

        public static Fit Get(bool glassCockpit, bool throttle, Hand hand) => All.First(f => f.glassCockpit == glassCockpit && f.throttle == throttle && f.hand == hand);
    }
}
