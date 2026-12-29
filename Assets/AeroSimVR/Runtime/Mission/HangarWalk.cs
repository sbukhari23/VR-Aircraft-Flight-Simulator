using System;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

namespace AeroSimVR.Mission
{
    /// <summary>
    /// The start on foot (2026-12-24): the pilot stands at the base with every jet parked in the hangar, walks up to one
    /// and boards it. Left stick walks, a trigger runs, right stick turns in steps, A or X boards the jet in reach.
    /// The parked jets are pictures only; the caller spawns the real one where it stood.
    /// </summary>
    public sealed class HangarWalk : MonoBehaviour
    {
        [Serializable] public struct Stand { public GameObject prefab; public Vector3 position; public Quaternion rotation;
            [Tooltip("The real jet, already standing there; without it a picture of the prefab is parked.")] public GameObject jet; }

        public float walkSpeed = 2.4f, runSpeed = 6f, turnDegrees = 30f, reach = 6.5f;
        static readonly Vector3 Cockpit = new(0f, 0f, 4.1f);

        public Stand[] Stands { get; private set; }
        /// <summary>The jet in reach; -1 for none.</summary>
        public int Near { get; private set; } = -1;
        public Transform Walker => rig.transform;
        /// <summary>Second line on the sign of a jet the pilot has climbed out of.</summary>
        public string Note = "";

        XROrigin rig; Action<Stand> board; TextMeshPro[] signs; string[] names;
        InputAction move, turn, run, use; bool turned; float height;

        public static HangarWalk Begin(XROrigin rig, Vector3 from, Quaternion facing, Stand[] stands, Mesh ladder, Material props, Action<Stand> board)
        {
            var w = new GameObject("Hangar Walk").AddComponent<HangarWalk>();
            w.rig = rig; w.Stands = stands; w.board = board; w.signs = new TextMeshPro[stands.Length]; w.names = new string[stands.Length];
            foreach (var p in rig.GetComponentsInChildren<LocomotionProvider>(true)) p.enabled = false;       // one way of walking only
            CockpitPilotRig.QuietInteractors(rig);
            if (rig.TryGetComponent(out CharacterController body)) body.enabled = false;
            rig.transform.SetParent(null, true);
            rig.transform.SetPositionAndRotation(from, facing);
            w.height = from.y - Ground(from + Vector3.up * 1.5f, 0f);
            for (int i = 0; i < stands.Length; i++) w.Park(i, ladder, props);
            if (System.Array.Exists(stands, s => s.jet != null)) return w;       // out in the open
            var lamp = new GameObject("Hangar Light").AddComponent<Light>(); lamp.transform.SetParent(w.transform, false);
            Vector3 middle = Vector3.zero; foreach (var s in stands) middle += s.position / stands.Length;
            lamp.type = LightType.Point; lamp.transform.position = middle + Vector3.up * 7.5f; lamp.range = 45f; lamp.intensity = 90f; lamp.color = new Color(1f, .95f, .86f); lamp.shadows = LightShadows.None;
            return w;
        }

        static readonly Vector3 Beside = new(-4.3f, 0f, 4.1f);

        /// <summary>Where a pilot stands who has just climbed out: on the ground left of the cockpit, facing it.</summary>
        public static void AtLadder(GameObject jet, float rigHeight, out Vector3 at, out Quaternion facing)
        {
            Transform t = jet.transform; Physics.SyncTransforms();
            Quaternion heading = Quaternion.LookRotation(Vector3.ProjectOnPlane(t.forward, Vector3.up)); facing = heading * Quaternion.Euler(0f, 90f, 0f);
            at = t.position + heading * Beside; at.y = Ground(at, t.position.y - SortieManager.StandHeight(jet)) + rigHeight;
        }

        /// <summary>The pilot has climbed out and stands at the ladder of the parked jet, free to walk around it and to board it again.</summary>
        public static HangarWalk AroundJet(XROrigin rig, GameObject jet, float rigHeight, Mesh ladder, Material props, Action<Stand> board)
        {
            Transform t = jet.transform; AtLadder(jet, rigHeight, out Vector3 at, out Quaternion facing); Quaternion heading = facing * Quaternion.Euler(0f, -90f, 0f);
            var w = Begin(rig, at, facing, new[] { new Stand { prefab = jet, jet = jet, position = t.position, rotation = heading } }, ladder, props, board);
            CockpitPilotRig.StandAt(rig, at, facing, rigHeight);
            return w;
        }

        void Park(int i, Mesh ladder, Material props)
        {
            Stand s = Stands[i];
            bool real = s.jet != null; Transform jet;
            if (real) { jet = new GameObject("Spot").transform; jet.SetParent(transform, false); } else jet = SortieManager.ArmedCopy(s.prefab, transform);
            jet.SetPositionAndRotation(s.position, s.rotation);
            if (!real) { var solid = jet.gameObject.AddComponent<CapsuleCollider>(); solid.direction = 2; solid.radius = 1.1f; solid.height = 17f; }
            float floor = Ground(real ? s.position + s.rotation * Beside : s.position, 0f);
            if (ladder != null)
            {
                var g = new GameObject("Ladder"); g.transform.SetParent(jet, false); g.transform.localPosition = new Vector3(-1.05f, floor - s.position.y, Cockpit.z);
                g.transform.localScale = new Vector3(1f, (SortieManager.StandHeight(s.prefab) + 0.79f) / 2.55f, 1f);      // reaches the sill of the taller jet too
                g.AddComponent<MeshFilter>().sharedMesh = ladder; g.AddComponent<MeshRenderer>().sharedMaterial = props;
            }
            var config = s.prefab.TryGetComponent(out FlightModel f) ? f.config : null;
            names[i] = (config != null && !string.IsNullOrEmpty(config.displayName) ? config.displayName : s.prefab.name).ToUpperInvariant();
            var sign = new GameObject("Sign " + s.prefab.name); sign.transform.SetParent(transform, false); sign.transform.position = s.position + s.rotation * new Vector3(0f, 3.1f, Cockpit.z);
            var t = signs[i] = sign.AddComponent<TextMeshPro>(); ((RectTransform)sign.transform).sizeDelta = new Vector2(9f, 2f);
            t.alignment = TextAlignmentOptions.Center; t.fontSize = 5f; t.color = new Color(.72f, 1f, .82f); t.text = names[i];
        }

        void Awake()
        {
            move = new InputAction("Walk", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}", expectedControlType: "Vector2");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            turn = new InputAction("Turn", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}", expectedControlType: "Vector2");
            run = new InputAction("Run", InputActionType.Button, "<XRController>/{TriggerButton}"); run.AddBinding("<Keyboard>/leftShift");
            use = new InputAction("Board", InputActionType.Button, "<XRController>/{PrimaryButton}"); use.AddBinding("<Keyboard>/enter");
            move.Enable(); turn.Enable(); run.Enable(); use.Enable();
        }

        void OnDestroy() { move.Dispose(); turn.Dispose(); run.Dispose(); use.Dispose(); }

        Transform Head => rig.Camera != null ? rig.Camera.transform : rig.transform;

        void Update()
        {
            if (rig == null || SessionControls.Paused) return;
            Walk(move.ReadValue<Vector2>(), run.IsPressed(), Time.deltaTime);
            float x = turn.ReadValue<Vector2>().x;
            if (!turned && Mathf.Abs(x) > .7f) { turned = true; Turn(Mathf.Sign(x) * turnDegrees); }
            else if (Mathf.Abs(x) < .4f) turned = false;
            Look();
            if (use.WasPressedThisFrame()) Board();
        }

        /// <summary>Turns about the head, not about the centre of the play area.</summary>
        public void Turn(float degrees) => rig.transform.RotateAround(Head.position, Vector3.up, degrees);

        /// <summary>One step on foot: along the ground in the direction of view, sliding along walls.</summary>
        public void Walk(Vector2 stick, bool running, float dt)
        {
            if (stick.magnitude < .15f) return;
            Vector3 forward = Vector3.ProjectOnPlane(Head.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, forward);
            Vector3 step = Vector3.ClampMagnitude(forward * stick.y + right * stick.x, 1f) * ((running ? runSpeed : walkSpeed) * dt);
            for (int i = 0; i < 2 && step.sqrMagnitude > 1e-8f; i++)
            {
                Vector3 feet = new(Head.position.x, rig.transform.position.y - height, Head.position.z);
                if (!Physics.CapsuleCast(feet + Vector3.up * .7f, feet + Vector3.up * 1.5f, .3f, step.normalized, out var hit, step.magnitude + .05f, ~0, QueryTriggerInteraction.Ignore)) break;
                step = Vector3.ProjectOnPlane(step, new Vector3(hit.normal.x, 0f, hit.normal.z).normalized); step.y = 0f;
                if (i == 1) step = Vector3.zero;
            }
            Vector3 p = rig.transform.position + step;
            p.y = Ground(new Vector3(Head.position.x + step.x, p.y - height + 1f, Head.position.z + step.z), p.y - height) + height;
            rig.transform.position = p;
        }

        static float Ground(Vector3 from, float otherwise) => Physics.Raycast(from + Vector3.up * .2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : otherwise;

        /// <summary>Finds the jet in reach and turns the signs to the pilot.</summary>
        public void Look()
        {
            Near = -1; float best = reach; Vector3 head = Head.position;
            for (int i = 0; i < Stands.Length; i++)
            {
                Vector3 d = Stands[i].position + Stands[i].rotation * Cockpit - head; d.y = 0f;
                if (d.magnitude < best) { best = d.magnitude; Near = i; }
            }
            for (int i = 0; i < signs.Length; i++)
            {
                string text = i == Near ? names[i] + "\n<size=70%>PRESS A TO BOARD" + (Note.Length > 0 ? "\n<size=45%>" + Note : "") : names[i] + "\n<size=45%>WALK UP TO IT";
                if (signs[i].text != text) signs[i].text = text;
                Vector3 to = signs[i].transform.position - head; to.y = 0f;
                if (to.sqrMagnitude > .01f) signs[i].transform.rotation = Quaternion.LookRotation(to);
                signs[i].transform.localScale = Vector3.one * Mathf.Clamp(to.magnitude / 22f, .28f, 1.4f);
            }
        }

        /// <summary>Takes the parked pictures away.</summary>
        public void End() { gameObject.SetActive(false); Destroy(gameObject); }

        /// <summary>Boards the jet in reach; false if there is none. The caller calls End once the pilot cannot see it.</summary>
        public bool Board()
        {
            if (Near < 0) return false;
            Stand s = Stands[Near]; var b = board; board = null;
            if (b == null) return false;
            enabled = false;
            b(s);
            return true;
        }
    }
}
