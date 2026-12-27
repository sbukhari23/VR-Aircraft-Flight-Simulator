using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AeroSimVR.XR
{
    /// <summary>
    /// World-space board with buttons: point either controller and pull the trigger (mouse in the Editor). Built at run time
    /// from quads and text; no canvas or event system needed. The pause board is made with it.
    /// </summary>
    public abstract class HandBoard : MonoBehaviour
    {
        public Material panelMaterial;      // AeroSim/FX, alpha blended
        public Transform leftController, rightController;
        public AudioClip click;

        sealed class Button { public Rect rect; public Material fill; public TextMeshPro text; public Func<bool> selected; public Action press; public bool primary; }
        readonly List<Button> buttons = new();
        InputAction left, right; bool leftWas = true, rightWas = true; LineRenderer beam; Transform dot; AudioSource voice;
        Mesh quad; readonly List<GameObject> pieces = new(); bool building;

        /// <summary>Half the width and height of the board.</summary>
        protected abstract Vector2 Extents { get; }
        protected virtual Material TextMaterial => null;
        protected virtual int Order => 0;
        protected abstract void Build();
        protected virtual void Refresh() { }
        protected virtual void Submit() { }
        /// <summary>Where a controller points from; the outside camera moves it.</summary>
        protected virtual Ray AimRay(Transform c) => c.TryGetComponent<CockpitHand>(out var h) && h.Glove != null ? h.AimRay : new Ray(c.position, c.forward);

        public int ButtonCount => buttons.Count;

        /// <summary>Takes away everything Build made, for a board whose rows change.</summary>
        protected void Clear() { foreach (var g in pieces) if (g != null) { g.SetActive(false); if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); } pieces.Clear(); buttons.Clear(); building = true; }

        void Awake()
        {
            left = new InputAction("Menu Left", InputActionType.Value, "<XRController>{LeftHand}/{Trigger}", expectedControlType: "Axis");
            right = new InputAction("Menu Right", InputActionType.Value, "<XRController>{RightHand}/{Trigger}", expectedControlType: "Axis");
            left.Enable(); right.Enable();
            voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0f; voice.ignoreListenerPause = true;
            quad = new Mesh { name = "Menu Quad" };
            quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f), new Vector3(.5f, -.5f) };
            quad.uv = new Vector2[4]; quad.colors = new[] { Color.white, Color.white, Color.white, Color.white }; quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            Vector2 e = Extents;
            Panel("Board", new Rect(-e.x, -e.y, 2f * e.x, 2f * e.y), 0.02f, new Color(0.03f, 0.05f, 0.07f, 0.88f), 0);
            building = true; Build(); building = false;
            var go = new GameObject("Beam"); go.transform.SetParent(transform, false);
            beam = go.AddComponent<LineRenderer>(); beam.sharedMaterial = panelMaterial; beam.positionCount = 2; beam.widthMultiplier = 0.004f; beam.useWorldSpace = true; beam.sortingOrder = Order + 6;
            beam.startColor = new Color(0.6f, 1f, 0.75f, 0.1f); beam.endColor = new Color(0.6f, 1f, 0.75f, 0.9f); beam.enabled = false;
            dot = Panel("Pointer", new Rect(-0.008f, -0.008f, 0.016f, 0.016f), -0.012f, new Color(0.7f, 1f, 0.8f, 1f), 7).transform; dot.gameObject.SetActive(false);
            Refresh();
        }

        // a trigger that is already down when the board appears has to be let go first
        void OnEnable() => leftWas = rightWas = true;

        void OnDestroy() { left.Dispose(); right.Dispose(); }

        protected void Row<T>(float y, string title, (string, T)[] options, Func<T, bool> selected, Action<T> set)
        {
            Label(title, new Rect(-0.98f, y - 0.055f, 0.34f, 0.11f), 0.5f, TextAlignmentOptions.Left, new Color(0.62f, 0.72f, 0.78f));
            float x0 = -0.62f, w = 1.60f / options.Length;
            for (int i = 0; i < options.Length; i++)
            {
                var v = options[i].Item2;
                Add(options[i].Item1, new Rect(x0 + i * w, y - 0.055f, w - 0.014f, 0.11f), options.Length > 4 ? 0.40f : 0.46f, () => selected(v), () => set(v), false);
            }
        }

        protected void Add(string text, Rect r, float size, Func<bool> selected, Action press, bool primary)
        {
            var g = Panel("Button " + text, r, 0f, Color.black, 2);
            buttons.Add(new Button { rect = r, fill = g.GetComponent<MeshRenderer>().material, text = Label(text, r, size, TextAlignmentOptions.Center, Color.white), selected = selected, press = press, primary = primary });
        }

        protected GameObject Panel(string name, Rect r, float z, Color c, int order)
        {
            var g = new GameObject(name); g.transform.SetParent(transform, false);
            g.transform.localPosition = new Vector3(r.center.x, r.center.y, z); g.transform.localScale = new Vector3(r.width, r.height, 1f);
            g.AddComponent<MeshFilter>().sharedMesh = quad;
            var m = g.AddComponent<MeshRenderer>(); m.sharedMaterial = panelMaterial; m.material.SetColor("_Tint", c); m.sortingOrder = Order + order;
            m.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (building) pieces.Add(g);
            return g;
        }

        protected TextMeshPro Label(string text, Rect r, float size, TextAlignmentOptions align, Color c)
        {
            var g = new GameObject("Text " + text); g.transform.SetParent(transform, false); g.transform.localPosition = new Vector3(r.center.x, r.center.y, -0.006f);
            var t = g.AddComponent<TextMeshPro>(); ((RectTransform)g.transform).sizeDelta = r.size;
            if (TextMaterial != null) t.fontSharedMaterial = TextMaterial;
            t.fontSize = size; t.alignment = align; t.color = c; t.text = text; t.textWrappingMode = TextWrappingModes.Normal; t.sortingOrder = Order + 5;
            if (building) pieces.Add(g);
            return t;
        }

        void Update()
        {
            bool hitAny = false; Vector2 at = default; bool press = false; Vector3 from = default;
            float l = CockpitHand.IsPoking(Hand.Left) ? 0f : left.ReadValue<float>(), r = CockpitHand.IsPoking(Hand.Right) ? 0f : right.ReadValue<float>();
            bool rightEdge = r > 0.6f && !rightWas, leftEdge = l > 0.6f && !leftWas;
            bool onRight = Aim(rightController, out var a, out var fromRight), onLeft = Aim(leftController, out var b, out var fromLeft);
            if (onRight && (rightEdge || !(onLeft && leftEdge))) { hitAny = true; at = a; from = fromRight; press = rightEdge; }
            else if (onLeft) { hitAny = true; at = b; from = fromLeft; press = leftEdge; }
            rightWas = r > 0.6f || (rightWas && r > 0.35f); leftWas = l > 0.6f || (leftWas && l > 0.35f);
#if UNITY_EDITOR || UNITY_STANDALONE
            var m = Mouse.current; var cam = Camera.main;
            if (m != null && cam != null && m.leftButton.wasPressedThisFrame && Intersect(cam.ScreenPointToRay(m.position.ReadValue()), out a)) { hitAny = true; at = a; press = true; from = cam.transform.position; }
            if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame) { Submit(); return; }
#endif
            beam.enabled = hitAny; dot.gameObject.SetActive(hitAny);
            if (hitAny)
            {
                Vector3 w = transform.TransformPoint(new Vector3(at.x, at.y, -0.012f));
                beam.SetPosition(0, from); beam.SetPosition(1, w); dot.localPosition = new Vector3(at.x, at.y, -0.012f);
            }
            foreach (var x in buttons)
            {
                bool hover = hitAny && x.rect.Contains(at), on = x.selected();
                x.fill.SetColor("_Tint", x.primary ? hover ? new Color(0.35f, 0.95f, 0.55f, 1f) : new Color(0.16f, 0.62f, 0.34f, 1f)
                                       : on ? new Color(0.13f, 0.48f, 0.62f, 1f) : hover ? new Color(0.24f, 0.32f, 0.38f, 1f) : new Color(0.10f, 0.14f, 0.18f, 1f));
            }
            if (press) Press(at);
        }

        /// <summary>Presses the button at a board position; true if there was one.</summary>
        public bool Press(Vector2 at)
        {
            foreach (var b in buttons)
                if (b.rect.Contains(at)) { if (click != null) voice.PlayOneShot(click, 0.6f); b.press(); Refresh(); return true; }
            return false;
        }

        bool Aim(Transform c, out Vector2 at, out Vector3 from)
        {
            at = default; from = default; if (c == null || !c.gameObject.activeInHierarchy) return false;
            Ray ray = AimRay(c); from = ray.origin; return Intersect(ray, out at);
        }

        bool Intersect(Ray ray, out Vector2 at)
        {
            at = default;
            if (!new Plane(-transform.forward, transform.position).Raycast(ray, out float d)) return false;
            Vector3 p = transform.InverseTransformPoint(ray.GetPoint(d)); at = p;
            return Mathf.Abs(p.x) < Extents.x && Mathf.Abs(p.y) < Extents.y;
        }
    }
}
