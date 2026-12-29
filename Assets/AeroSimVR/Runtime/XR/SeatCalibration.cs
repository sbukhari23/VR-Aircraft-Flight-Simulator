using UnityEngine;
using UnityEngine.InputSystem;
using Unity.XR.CoreUtils;

namespace AeroSimVR.XR
{
    public sealed class SeatCalibration : MonoBehaviour
    {
        public XROrigin origin;
        public Transform eyeAnchor;
        [Range(-0.3f, 0.3f)] public float heightAdjustment;
        public int RecenterCount { get; private set; }
        InputAction recenterAction;

        void Awake() => recenterAction = new InputAction("Pilot Recenter", InputActionType.Button,
            "<XRController>{RightHand}/secondaryButton");
        void OnEnable() => recenterAction.Enable();
        void OnDisable() => recenterAction.Disable();
        void OnDestroy() => recenterAction.Dispose();

        void Update()
        {
            // With the stick or throttle in the right hand, B belongs to that control (ContextControls).
            if (recenterAction.WasPressedThisFrame() && CockpitHand.ContextOf(Hand.Right) == ControlContext.Free && !OutsideView.Active) Recenter();
#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) Recenter();
#endif
        }

        XROrigin watched; Vector3 lastHead;

        /// <summary>The headset moves its zero point some frames after a change of mode, and when the pilot recentres it with its own button:
        /// the pilot would sit beside the seat. No head jumps like that, so the seat is found again.</summary>
        void LateUpdate()
        {
            if (origin == null || origin.Camera == null || eyeAnchor == null) { watched = null; return; }
            Vector3 head = RigSettling.Head(origin);
            if (watched == origin && RecenterCount > 0 && RigSettling.Jumped(lastHead, head, Time.unscaledDeltaTime)) { Recenter(); Debug.Log("[AeroSim] The headset moved its zero point; seat recentred."); }
            watched = origin; lastHead = RigSettling.Head(origin);
        }

        public void Recenter()
        {
            if (origin == null || origin.Camera == null || eyeAnchor == null) return;
            // Move the origin once; the runtime continues to own the tracked camera pose.
            origin.MatchOriginUpCameraForward(eyeAnchor.up, eyeAnchor.forward);
            origin.MoveCameraToWorldLocation(eyeAnchor.position + eyeAnchor.up * heightAdjustment);
            foreach (var h in CockpitHand.All) if (h.Held != null) h.Held.Rebase(h);      // the hands moved with the rig: a held throttle must not
            RecenterCount++;
        }
    }
}
