using System.Collections;
using UnityEngine;

namespace FlightSim.Core
{
    /// <summary>
    /// VR-safe fade to black: a black quad just in front of the current main camera (screen-space UI is not
    /// visible in XR). The quad follows whichever camera is Camera.main when a fade starts.
    /// Material: Resources/FlightSim/FadeMaterial (keeps the shader in builds), else Sprites/Default.
    /// </summary>
    public sealed class ScreenFader : MonoBehaviour
    {
        GameObject quad;
        Material material;
        float alpha;

        public float Alpha => alpha;

        void EnsureQuad()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (quad == null)
            {
                quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "[ScreenFade]";
                Destroy(quad.GetComponent<Collider>());
                var baseMat = Resources.Load<Material>("FlightSim/FadeMaterial");
                material = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Sprites/Default"));
                material.renderQueue = 5000; // draw over everything
                var r = quad.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                DontDestroyOnLoad(quad);
            }
            Follow();
        }

        // The quad stays a root object (so it survives scene loads) and follows the camera every frame,
        // including just before rendering so it tracks the headset pose.
        void OnEnable() => Application.onBeforeRender += Follow;
        void OnDisable() => Application.onBeforeRender -= Follow;
        void LateUpdate() => Follow();

        void Follow()
        {
            if (quad == null || !quad.activeSelf) return;
            var cam = Camera.main;
            if (cam == null) return;
            float d = Mathf.Max(cam.nearClipPlane * 1.5f, 0.05f);
            var ct = cam.transform;
            quad.transform.SetPositionAndRotation(ct.position + ct.forward * d, ct.rotation);
            quad.transform.localScale = Vector3.one * d * 6f; // covers the full field of view
        }

        void Apply(float a)
        {
            alpha = a;
            if (quad == null) return;
            material.color = new Color(0f, 0f, 0f, a);
            quad.SetActive(a > 0.001f);
            Follow();
        }

        /// <summary>Fades to the target alpha (1 = black, 0 = clear) over the given seconds.</summary>
        public IEnumerator Fade(float target, float seconds)
        {
            EnsureQuad();
            float start = alpha;
            if (seconds <= 0f) { Apply(target); yield break; }
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                if (quad == null) EnsureQuad();
                Apply(Mathf.Lerp(start, target, t / seconds));
                yield return null;
            }
            EnsureQuad();
            Apply(target);
        }
    }
}
