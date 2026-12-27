using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Base for grab-operated cockpit controls (stick, throttle, levers). Holds an exclusive lease: one hand at a time,
    /// identified by an acquisition generation so a stale release cannot drop a newer grab.
    /// Controls never become free rigidbodies; derived classes map the hand pose to a constrained value.
    /// </summary>
    public abstract class CockpitGrabControl : MonoBehaviour
    {
        [Tooltip("Grab centre; defaults to this transform.")]
        public Transform grabPoint;
        [Min(0.01f)] public float grabRadius = 0.09f;
        public int priority;
        [Tooltip("Aircraft root: hand poses are measured in this frame so banking does not move a held control.")]
        public Transform aircraftFrame;

        [Tooltip("Renderers tinted while a free hand is within reach (grab cue).")]
        public Renderer[] highlightRenderers = System.Array.Empty<Renderer>();
        public Color highlightColour = new(0.45f, 0.85f, 1f, 1f);

        [Tooltip("Where each glove sits when it holds this control (hand axes: +Z fingers, +Y thumb side). Moves with the control.")]
        public Transform rightHandPose, leftHandPose;
        [Tooltip("Joint angles of each hand on this control, fitted to its shape (see PilotGlove.Angles); empty = plain fist.")]
        public float[] rightHandFingers, leftHandFingers;

        public CockpitHand Owner { get; private set; }
        public bool Hovered { get; private set; }
        static MaterialPropertyBlock block;
        public bool IsHeld => Owner != null;
        int leaseGeneration;

        static readonly List<CockpitGrabControl> controls = new();
        public static IReadOnlyList<CockpitGrabControl> All => controls;

        protected virtual void OnEnable() => controls.Add(this);
        protected virtual void OnDisable() { controls.Remove(this); if (Owner != null) Release(Owner, leaseGeneration); }

        public Vector3 GrabCentre => (grabPoint != null ? grabPoint : transform).position;
        protected Transform Frame => aircraftFrame != null ? aircraftFrame : transform.root;

        public static CockpitGrabControl FindBest(Vector3 handPosition, CockpitHand hand)
        {
            CockpitGrabControl best = null;
            float bestScore = float.MaxValue;
            foreach (var c in controls)
            {
                if (c == null || !c.isActiveAndEnabled || c.IsHeld || !c.Accepts(hand)) continue;
                float d = Vector3.Distance(handPosition, c.GrabCentre);
                if (d > c.grabRadius) continue;
                float score = d - c.priority * 0.01f;
                if (score < bestScore || (Mathf.Approximately(score, bestScore) && c.GetHashCode() < best.GetHashCode()))
                { best = c; bestScore = score; }
            }
            return best;
        }

        public bool TryAcquire(CockpitHand hand, int generation)
        {
            if (Owner != null || !Accepts(hand) || !OnAcquire(hand)) return false;
            Owner = hand; leaseGeneration = generation;
            SetHovered(false);
            return true;
        }

        public void Release(CockpitHand hand, int generation)
        {
            if (Owner != hand || generation != leaseGeneration) return;
            Owner = null;
            OnRelease(hand);
        }

        /// <summary>Grab cue: tints the highlight renderers while a free hand is in reach (cleared when grabbed).</summary>
        public void SetHovered(bool on)
        {
            if (Hovered == on) return;
            Hovered = on;
            block ??= new MaterialPropertyBlock();
            foreach (var r in highlightRenderers)
            {
                if (r == null) continue;
                if (on) { block.Clear(); block.SetColor("_BaseColor", highlightColour); r.SetPropertyBlock(block); }
                else r.SetPropertyBlock(null);
            }
        }

        public virtual bool Accepts(CockpitHand hand) => true;
        protected abstract bool OnAcquire(CockpitHand hand);
        public abstract void HoldUpdate(CockpitHand hand, float dt);
        /// <summary>Re-anchors after a tracking gap or recenter so the output does not jump.</summary>
        public abstract void Rebase(CockpitHand hand);
        protected abstract void OnRelease(CockpitHand hand);

        protected Quaternion LocalRotation(CockpitHand hand) => Quaternion.Inverse(Frame.rotation) * hand.Pose.rotation;
        protected Vector3 LocalPosition(CockpitHand hand) => Frame.InverseTransformPoint(hand.Pose.position);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.7f, 0.1f, 0.5f);
            Gizmos.DrawWireSphere(GrabCentre, grabRadius);
        }
    }
}
