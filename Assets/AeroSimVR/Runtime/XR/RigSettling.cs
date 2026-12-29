using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// The headset changes between "seated" and "standing" some frames after it was asked to, and it moves its zero point while it does
    /// (XROrigin also asks for a recentre when it leaves the seated mode). Whoever was placed before that stood somewhere else and at another
    /// height afterwards, mostly on the second time out of the jet (2026-12-29). So: wait until the head pose is calm, place the player, and
    /// keep the place for a while against late jumps.
    /// </summary>
    public static class RigSettling
    {
        /// <summary>Wait for this after SeatPilot or LeaveSeat and before the player is placed. The picture should be dark meanwhile.</summary>
        public static IEnumerator Settled(XROrigin rig)
        {
            yield return null; yield return null; if (rig == null || rig.Camera == null) yield break;
            float start = Time.unscaledTime; int calm = 0; Vector3 last = Head(rig);
            while (Time.unscaledTime - start < 1.2f)
            {
                yield return null;
                if (rig == null || rig.Camera == null) yield break;
                Vector3 now = Head(rig); calm = (now - last).magnitude < 0.04f ? calm + 1 : 0; last = now;
                if (calm >= 8 && Time.unscaledTime - start > 0.3f) yield break;
            }
        }

        /// <summary>The head in the axes of the rig; walking and teleporting move the rig and do not change it.</summary>
        public static Vector3 Head(XROrigin rig) => rig != null && rig.Camera != null ? rig.transform.InverseTransformPoint(rig.Camera.transform.position) : Vector3.zero;

        /// <summary>No head moves like that: the zero point of the headset has moved.</summary>
        public static bool Jumped(Vector3 before, Vector3 now, float dt) => (now - before).magnitude > Mathf.Max(0.2f, 8f * dt);

        /// <summary>Lowest and highest eye above the ground that is taken as it is; anything else (a player in a chair, a zero point at the
        /// head) is put at a normal height.</summary>
        public const float LowEye = 1.45f, HighEye = 2f, NormalEye = 1.7f;

        /// <summary>Puts the eyes at the height of somebody who stands on this floor.</summary>
        public static void StandUp(XROrigin rig, float floor)
        {
            if (rig == null || rig.Camera == null || rig.CameraFloorOffsetObject == null) return;
            float eye = rig.Camera.transform.position.y - floor;
            if (eye < LowEye || eye > HighEye) rig.CameraFloorOffsetObject.transform.position += Vector3.up * (NormalEye - eye);
        }
    }

    /// <summary>Holds a player who has just climbed out at the same place for some seconds, whatever the headset does with its zero point.</summary>
    public sealed class StandGuard : MonoBehaviour
    {
        XROrigin rig; Transform parent; float until, above; Vector3 last, eye; float yaw;

        public static void Hold(XROrigin rig, float rigHeight)
        {
            if (!rig.TryGetComponent(out StandGuard g)) g = rig.gameObject.AddComponent<StandGuard>();
            g.rig = rig; g.parent = rig.transform.parent; g.until = Time.unscaledTime + 4f; g.above = rigHeight; g.Remember();
        }

        void Remember() { last = RigSettling.Head(rig); eye = rig.Camera.transform.position; yaw = rig.Camera.transform.eulerAngles.y; }

        void LateUpdate()
        {
            if (rig == null || rig.Camera == null || Time.unscaledTime > until || rig.transform.parent != parent) { Destroy(this); return; }
            if (RigSettling.Jumped(last, RigSettling.Head(rig), Time.unscaledDeltaTime))
            {
                Transform head = rig.Camera.transform;
                rig.transform.RotateAround(head.position, Vector3.up, Mathf.DeltaAngle(head.eulerAngles.y, yaw));
                Vector3 off = eye - head.position; off.y = 0f; rig.transform.position += off;
                RigSettling.StandUp(rig, rig.transform.position.y - above);
                Debug.Log($"[AeroSim] The headset moved its zero point after climbing out; put back ({off.magnitude:0.00} m).");
            }
            Remember();
        }
    }
}
