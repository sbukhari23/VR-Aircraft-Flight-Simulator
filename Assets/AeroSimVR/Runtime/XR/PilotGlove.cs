using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// The pilot's hand (2026-12-25d/e). Free, it points the index finger where the controller points and the fingertip is the
    /// spot that presses switches; when a switch is in reach the fingertip settles on it. Holding the stick or the throttle,
    /// the glove lies on that control and moves with it, with every finger joint bent as fitted to the shape of that grip
    /// (<see cref="CockpitGrabControl.rightHandFingers"/>, made by fit_hand.py). The wrist bends so the sleeve leads to the elbow.
    /// The hand's own axes: +Z along the fingers, +Y to the thumb side, palm towards the middle of the closed fist (origin).
    /// One skinned mesh made in code, about 2,000 triangles, vertex colours, no collider.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class PilotGlove : MonoBehaviour
    {
        const float Settle = 0.08f;      // seconds to glide onto a control and back
        /// <summary>Joint angles of a hand: four fingers of (spread, knuckle, middle, end), thumb (across, up, roll, middle, end).</summary>
        public const int Angles = 21;

        CockpitHand hand; Transform jet, eye, forearm;
        readonly Transform[,] fingers = new Transform[5, 3];     // index, middle, ring, little, thumb
        readonly float[] now = new float[Angles], want = new float[Angles];
        float side, onto; Vector3 target; Quaternion targetRotation;

        // The same numbers stand in fit_hand.py. Knuckle: x = depth from the palm side.
        public static readonly Vector3[] Knuckle = { new(.027f, .030f, .030f), new(.028f, .010f, .034f), new(.027f, -.010f, .030f), new(.025f, -.028f, .022f), new(.020f, .020f, -.046f) };
        public static readonly Vector3[] Length = { new(.040f, .023f, .016f), new(.044f, .027f, .017f), new(.041f, .025f, .017f), new(.033f, .019f, .015f), new(.042f, .031f, .022f) };
        /// <summary>Radius at the knuckle, the two joints and the tip.</summary>
        public static readonly Vector4[] Radius = { new(.0110f, .0102f, .0094f, .0086f), new(.0113f, .0105f, .0097f, .0088f), new(.0108f, .0100f, .0092f, .0084f), new(.0100f, .0090f, .0083f, .0076f), new(.0150f, .0128f, .0114f, .0098f) };
        static readonly Vector3 Wrist = new(.027f, 0f, -.058f);

        static readonly float[] Pointing = { 0, 4, 5, 3,  0, 36, 48, 28,  -2, 43, 54, 32,  -4, 47, 55, 32,  16, 22, 25, 12, 14 };
        static readonly float[] Fist =     { 0, 6, 8, 5,  0, 68, 88, 44,  -2, 70, 88, 44,  -5, 70, 84, 42,  48, 18, 50, 28, 34 };

        /// <summary>Joints of one finger and its tip in the hand's own axes (5 = tip including the finger's end).</summary>
        public static Vector3[] Chain(Hand h, int f, float[] a)
        {
            float s = h == Hand.Right ? 1f : -1f; var p = new Vector3[5]; p[0] = Side(Knuckle[f], s); var q = Quaternion.identity;
            for (int i = 0; i < 3; i++) { q *= Joint(f, i, a, s); p[i + 1] = p[i] + q * Vector3.forward * Length[f][i]; }
            p[4] = p[3] + q * Vector3.forward * Radius[f].w; return p;
        }

        static Quaternion Joint(int f, int i, float[] a, float s)
        {
            int o = f * 4;
            if (f < 4) return i == 0 ? Quaternion.AngleAxis(-a[o], Vector3.right) * Quaternion.AngleAxis(-s * a[o + 1], Vector3.up) : Quaternion.AngleAxis(-s * a[o + 1 + i], Vector3.up);
            return i == 0 ? Quaternion.AngleAxis(-s * a[o], Vector3.up) * Quaternion.AngleAxis(-a[o + 1], Vector3.right) * Quaternion.AngleAxis(s * a[o + 2], Vector3.forward) : Quaternion.AngleAxis(-s * a[o + 2 + i], Vector3.up);
        }

        static readonly Vector3 tipRight = Chain(Hand.Right, 0, Pointing)[4], tipLeft = Chain(Hand.Left, 0, Pointing)[4];
        /// <summary>Tip of the pointing index finger in the hand's own axes.</summary>
        public static Vector3 Tip(Hand h) => h == Hand.Right ? tipRight : tipLeft;

        static Vector3 Side(Vector3 v, float s) => new(v.x * s, v.y, v.z);

        /// <summary>Gives a hand its glove (once) and hides whatever drew the controller before.</summary>
        public static PilotGlove Attach(CockpitHand hand, Transform jet, Transform eye, Material material)
        {
            if (hand == null || hand.Glove != null || material == null) return hand != null ? hand.Glove : null;
            foreach (var r in hand.GetComponentsInChildren<Renderer>(true)) if (r is MeshRenderer or SkinnedMeshRenderer) r.enabled = false;
            var g = new GameObject("Pilot Glove " + hand.hand).AddComponent<PilotGlove>();
            g.hand = hand; g.jet = jet; g.eye = eye; g.side = hand.hand == Hand.Right ? 1f : -1f;
            g.transform.SetParent(hand.Pose, false);
            g.Build(material); hand.Glove = g; g.Place(0f);
            return g;
        }

        void OnDestroy() { if (hand != null && hand.Glove == this) hand.Glove = null; }
        void LateUpdate() { if (hand == null) Destroy(gameObject); else Place(Time.unscaledDeltaTime); }

        /// <summary>Puts the glove at the controller or on the control it works. dt 0 = at once.</summary>
        public void Place(float dt)
        {
            Vector3 at = hand.Pose.position; Quaternion rot = hand.Aim;
            var held = hand.Held; var press = hand.Poking != null ? hand.Poking : hand.PokeTarget; bool right = hand.hand == Hand.Right;
            var pose = held != null ? right ? held.rightHandPose : held.leftHandPose : null;
            var fit = held != null ? right ? held.rightHandFingers : held.leftHandFingers : null;
            bool attached = pose != null || (held == null && press != null);
            if (pose != null) { target = jet.InverseTransformPoint(pose.position); targetRotation = Quaternion.Inverse(jet.rotation) * pose.rotation; }
            else if (attached)
            {
                Vector3 push = rot * Vector3.forward * (hand.Poking != null ? 0.004f : -0.004f);       // rests just off the switch, leans on it when pressed
                target = jet.InverseTransformPoint(press.ContactPoint(hand.FingerTip) + push - rot * Tip(hand.hand)); targetRotation = Quaternion.Inverse(jet.rotation) * rot;
            }
            onto = dt <= 0f ? (attached ? 1f : 0f) : Mathf.MoveTowards(onto, attached ? 1f : 0f, dt / Settle);
            // Riding on the controller it gets the late head-and-hand update of the headset; on a control it belongs to the jet.
            var parent = onto > 0f ? jet : hand.Pose;
            if (transform.parent != parent) transform.SetParent(parent, true);
            float k = Mathf.SmoothStep(0f, 1f, onto);
            transform.SetPositionAndRotation(Vector3.Lerp(at, jet.TransformPoint(target), k), Quaternion.Slerp(rot, jet.rotation * targetRotation, k));

            bool fitted = fit != null && fit.Length == Angles; float blend = dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * 2.5f / Settle);
            for (int i = 0; i < Angles; i++)
            {
                want[i] = fitted ? fit[i] : Mathf.Lerp(Pointing[i], Fist[i], held != null ? 1f : hand.GripValue);
                now[i] = Mathf.Lerp(now[i], want[i], blend);
            }
            float pull = held != null ? hand.TriggerValue * 7f : 0f; now[2] += pull;
            for (int f = 0; f < 5; f++) for (int i = 0; i < 3; i++) fingers[f, i].localRotation = Joint(f, i, now, side);
            now[2] -= pull;
            Forearm();
        }

        /// <summary>The sleeve leads from the wrist to about where the elbow is, as far as a wrist bends.</summary>
        void Forearm()
        {
            Vector3 back = transform.rotation * Vector3.back, to = back;
            if (eye != null) to = eye.position + jet.rotation * new Vector3(side * 0.27f, -0.46f, -0.16f) - forearm.position;
            to = Vector3.RotateTowards(back, to.normalized, 48f * Mathf.Deg2Rad, 0f);
            forearm.rotation = Quaternion.FromToRotation(back, to) * transform.rotation;
        }

        // ---- the mesh ----
        readonly List<Vector3> v = new(); readonly List<Color> c = new(); readonly List<int> tri = new(); readonly List<BoneWeight> w = new();

        /// <summary>One cut through a tube along +Z: half height, half thickness, the two bones it follows, and its shade.</summary>
        struct Ring { public float z, y, x, blend, shade; public int a, b; }

        void Build(Material material)
        {
            Color cloth = new(.42f, .46f, .35f), leather = new(.24f, .22f, .19f), sleeve = new(.33f, .37f, .27f), strap = new(.12f, .12f, .12f);
            var bones = new List<Transform> { transform }; var binds = new List<Matrix4x4> { Matrix4x4.identity };
            forearm = new GameObject("Forearm").transform; forearm.SetParent(transform, false); forearm.localPosition = Side(Wrist, side); bones.Add(forearm); binds.Add(Matrix4x4.Translate(-Side(Wrist, side)));
            Ring R(float z, float y, float x, int a = 0, int b = 0, float blend = 0f, float shade = 1f) => new() { z = z, y = y, x = x, a = a, b = b, blend = blend, shade = shade };
            var axis = new Vector3(.027f * side, 0f, 0f);
            Tube(axis, 14, .80f, cloth, leather, cloth, R(-.066f, .026f, .0185f, 0, 1, .5f), R(-.050f, .031f, .0195f), R(-.026f, .040f, .0175f), R(.004f, .0435f, .0150f), R(.022f, .0425f, .0140f), R(.032f, .0400f, .0125f), R(.037f, .0355f, .0085f));
            Tube(axis, 12, 1f, strap, strap, strap, R(-.078f, .0300f, .0235f, 1, 1), R(-.077f, .0325f, .0255f, 1, 1), R(-.063f, .0320f, .0245f, 0, 1, .6f), R(-.062f, .0290f, .0215f, 0, 1, .6f));
            Tube(axis, 12, 1f, sleeve, sleeve, strap, R(-.262f, .0400f, .0370f, 1, 1), R(-.272f, .0450f, .0420f, 1, 1), R(-.200f, .0430f, .0390f, 1, 1), R(-.140f, .0385f, .0335f, 1, 1), R(-.076f, .0315f, .0245f, 1, 1), R(-.075f, .0260f, .0190f, 1, 1));
            for (int f = 0; f < 5; f++)
            {
                var parent = transform; var from = Side(Knuckle[f], side); int first = bones.Count; float z = 0f;
                for (int i = 0; i < 3; i++)
                {
                    var b = new GameObject("Finger " + f + i).transform; b.SetParent(parent, false); b.localPosition = i == 0 ? from : Vector3.forward * Length[f][i - 1]; fingers[f, i] = b; parent = b;
                    bones.Add(b); binds.Add(Matrix4x4.Translate(-(from + Vector3.forward * z))); z += Length[f][i];
                }
                Vector4 r = Radius[f]; var l = Length[f]; float z1 = l.x, z2 = l.x + l.y, tip = z; var t = new List<Ring>();
                float root = f == 4 ? .008f : .013f;                                    // starts inside the hand
                t.Add(R(-root, r.x * .60f, r.x * .60f, 0, first, f == 4 ? 1f : .5f)); t.Add(R(-root * .4f, r.x * .92f, r.x * .92f, 0, first, .75f)); t.Add(R(r.x * .3f, r.x, r.x, first, first));
                t.Add(R(z1 * .55f, Mathf.Lerp(r.x, r.y, .55f) * .98f, Mathf.Lerp(r.x, r.y, .55f) * .97f, first, first));
                foreach (var (at, rad, a) in new[] { (z1, r.y, first), (z2, r.z, first + 1) })
                {
                    t.Add(R(at - rad * .75f, rad * .99f, rad * .97f, a, a + 1, .12f)); t.Add(R(at - rad * .3f, rad * 1.02f, rad * 1.02f, a, a + 1, .35f, .90f)); t.Add(R(at + rad * .3f, rad * 1.02f, rad * 1.02f, a, a + 1, .65f, .90f)); t.Add(R(at + rad * .75f, rad * .98f, rad * .96f, a, a + 1, .88f));
                }
                int e = first + 2; t.Add(R(tip, r.w * 1.02f, r.w * .97f, e, e)); t.Add(R(tip + r.w * .45f, r.w * .90f, r.w * .84f, e, e)); t.Add(R(tip + r.w * .80f, r.w * .60f, r.w * .54f, e, e)); t.Add(R(tip + r.w * .97f, r.w * .24f, r.w * .22f, e, e));
                Tube(from, 10, .88f, cloth, leather, cloth, t.ToArray());
            }
            int thumb = bones.Count - 3;               // flesh between the thumb and the palm: follows both
            Tube(new Vector3(.023f * side, .024f, 0f), 10, 1f, cloth, leather, cloth, R(-.050f, .008f, .008f, 0, thumb, .3f), R(-.040f, .0150f, .0125f, 0, thumb, .4f), R(-.022f, .0185f, .0125f, 0, thumb, .5f), R(-.004f, .0160f, .0105f, 0, thumb, .5f), R(.008f, .0090f, .0070f, 0, thumb, .45f));
            var m = new Mesh { name = "Pilot Glove" }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.boneWeights = w.ToArray(); m.bindposes = binds.ToArray(); m.RecalculateNormals(); m.RecalculateBounds();
            var skin = gameObject.AddComponent<SkinnedMeshRenderer>(); skin.sharedMesh = m; skin.bones = bones.ToArray(); skin.rootBone = transform; skin.sharedMaterial = material;
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one * .6f); skin.quality = SkinQuality.Bone2; skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; skin.receiveShadows = false;
        }

        /// <summary>Closed tube along +Z through a centre. round 1 = ellipse, less = squarer; the side facing the palm gets the second colour.</summary>
        void Tube(Vector3 centre, int sides, float round, Color back, Color palm, Color ends, params Ring[] rings)
        {
            int first = v.Count; BoneWeight Weight(Ring r) => new() { boneIndex0 = r.a, weight0 = 1f - r.blend, boneIndex1 = r.b, weight1 = r.blend };
            Color Shade(Color k, float s) => new(k.r * s, k.g * s, k.b * s, 1f);
            float Pow(float a) => Mathf.Sign(a) * Mathf.Pow(Mathf.Abs(a), round);
            foreach (var r in rings)
                for (int i = 0; i < sides; i++)
                {
                    float a = (i + .5f) * 2f * Mathf.PI / sides, x = Mathf.Cos(a), y = Mathf.Sin(a);
                    v.Add(centre + new Vector3(Pow(x) * r.x, Pow(y) * r.y, r.z)); c.Add(Shade(x * side < -.35f ? palm : back, r.shade)); w.Add(Weight(r));
                }
            for (int k = 0; k < rings.Length - 1; k++)
                for (int i = 0; i < sides; i++)
                {
                    int a = first + k * sides + i, b = first + k * sides + (i + 1) % sides;
                    tri.AddRange(new[] { a, b, a + sides, b, b + sides, a + sides });
                }
            for (int end = 0; end < 2; end++)
            {
                var r = rings[end == 0 ? 0 : rings.Length - 1]; int ring = first + (end == 0 ? 0 : (rings.Length - 1) * sides), mid = v.Count; v.Add(centre + new Vector3(0f, 0f, r.z)); c.Add(ends); w.Add(Weight(r));
                for (int i = 0; i < sides; i++) { int a = ring + i, b = ring + (i + 1) % sides; tri.AddRange(end == 0 ? new[] { mid, b, a } : new[] { mid, a, b }); }
            }
        }
    }
}
