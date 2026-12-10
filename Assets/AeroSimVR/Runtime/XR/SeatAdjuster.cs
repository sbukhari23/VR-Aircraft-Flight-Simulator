using Unity.XR.CoreUtils;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Seat height and fore/aft adjustment. Moves the seat mesh, the XR Origin and the recenter eye anchor together,
    /// so a later recenter (SeatCalibration) keeps the chosen seat position. The offset persists in PlayerPrefs.
    /// </summary>
    public sealed class SeatAdjuster : MonoBehaviour
    {
        public Transform aircraftFrame;
        public XROrigin origin;
        [Tooltip("Recenter target used by SeatCalibration; moved with the seat.")]
        public Transform eyeAnchor;
        public Transform seatVisual;
        [Tooltip("Limits in metres: x = fore/aft, y = up/down.")]
        public Vector2 range = new(0.15f, 0.12f);
        [Min(0.01f)] public float speed = 0.08f;
        public string prefsKey = "AeroSim.Seat.FA18Inspired";

        public Vector2 Offset { get; private set; }   // x = forward (+), y = up (+)

        Transform Frame => aircraftFrame != null ? aircraftFrame : transform;

        void Start()
        {
            Apply(new Vector2(PlayerPrefs.GetFloat(prefsKey + ".x", 0f), PlayerPrefs.GetFloat(prefsKey + ".y", 0f)));
        }

        /// <summary>Moves the seat by direction × speed × dt (x fore/aft, y up/down), clamped to range.</summary>
        public void Nudge(Vector2 direction, float dt) => Apply(Offset + direction * speed * dt);

        public void Apply(Vector2 offset)
        {
            var clamped = new Vector2(Mathf.Clamp(offset.x, -range.x, range.x), Mathf.Clamp(offset.y, -range.y, range.y));
            // Moved by the change only, so a recenter (SeatCalibration moves the XR Origin) is kept, not undone.
            Vector3 d = Frame.TransformVector(new Vector3(0f, clamped.y - Offset.y, clamped.x - Offset.x));
            Offset = clamped;
            if (origin != null) origin.transform.position += d;
            if (eyeAnchor != null) eyeAnchor.position += d;
            if (seatVisual != null) seatVisual.position += d;
            if (Application.isPlaying)
            {
                PlayerPrefs.SetFloat(prefsKey + ".x", Offset.x);
                PlayerPrefs.SetFloat(prefsKey + ".y", Offset.y);
            }
        }
    }
}
