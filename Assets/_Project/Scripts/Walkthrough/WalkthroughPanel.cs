using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlightSim.Walkthrough
{
    /// <summary>
    /// World-space instruction panel. Built at runtime so it needs no prefab.
    /// HCI choices: one instruction at a time; step counter so users know where they are; large high-contrast text
    /// (body ≈ 1.4° visual angle at 1.6 m); world-locked, never head-locked (head-locked UI causes discomfort).
    /// It is re-placed in front of the user only when the step changes or they teleport.
    /// </summary>
    public sealed class WalkthroughPanel : MonoBehaviour
    {
        const float PixelsToMetres = 0.001f;      // 1 canvas unit = 1 mm
        static readonly Vector2 Size = new Vector2(640f, 380f);

        TextMeshProUGUI counter, title, body, hint, skip;
        Canvas canvas;

        public static WalkthroughPanel Create(Transform parent)
        {
            var go = new GameObject("WalkthroughPanel");
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<WalkthroughPanel>();
            p.Build();
            return p;
        }

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)transform;
            rt.sizeDelta = Size;
            rt.localScale = Vector3.one * PixelsToMetres;

            var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(transform, false);
            Stretch((RectTransform)bg.transform, 0f);
            bg.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.09f, 0.88f);

            var accent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(transform, false);
            var art = (RectTransform)accent.transform;
            art.anchorMin = new Vector2(0f, 1f); art.anchorMax = new Vector2(1f, 1f);
            art.pivot = new Vector2(0.5f, 1f); art.sizeDelta = new Vector2(0f, 8f); art.anchoredPosition = Vector2.zero;
            accent.GetComponent<Image>().color = new Color(1f, 0.72f, 0.15f, 1f); // amber, matches the cockpit theme

            counter = Text("Counter", 26f, new Color(1f, 0.72f, 0.15f), FontStyles.Bold, new Vector2(28f, -26f), 30f);
            skip = Text("Skip", 24f, new Color(0.55f, 0.6f, 0.65f), FontStyles.Normal, new Vector2(28f, -30f), 26f);
            skip.alignment = TextAlignmentOptions.TopRight;
            skip.text = "Hold RIGHT stick click: skip";
            title   = Text("Title",   46f, Color.white, FontStyles.Bold, new Vector2(28f, -62f), 60f);
            body    = Text("Body",    34f, new Color(0.88f, 0.92f, 0.95f), FontStyles.Normal, new Vector2(28f, -132f), 140f);
            hint    = Text("Hint",    26f, new Color(0.6f, 0.85f, 0.65f), FontStyles.Italic, new Vector2(28f, -284f), 76f); // room for 2 lines
        }

        TextMeshProUGUI Text(string name, float size, Color colour, FontStyles style, Vector2 topLeft, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = topLeft; rt.sizeDelta = new Vector2(-2f * topLeft.x, height);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.fontSize = size; t.color = colour; t.fontStyle = style;
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Truncate;
            t.alignment = TextAlignmentOptions.TopLeft;
            return t;
        }

        static void Stretch(RectTransform rt, float pad)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad); rt.offsetMax = new Vector2(-pad, -pad);
        }

        public void Show(string stepCounter, string stepTitle, string stepBody, string stepHint)
        {
            gameObject.SetActive(true);
            counter.text = stepCounter; title.text = stepTitle; body.text = stepBody; hint.text = stepHint ?? "";
        }

        public void SetHint(string text) { if (hint.text != text) hint.text = text ?? ""; }

        public void Hide() => gameObject.SetActive(false);

        /// <summary>Places the panel in front of the head: horizontal only, slightly below eye level, facing the user.</summary>
        public void PlaceInFrontOf(Transform head, float distance = 1.6f, float drop = 0.15f, float sideOffset = 0f)
        {
            if (head == null) return;
            Vector3 fwd = head.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            transform.position = head.position + fwd * distance + right * sideOffset + Vector3.down * drop;
            transform.rotation = Quaternion.LookRotation(fwd, Vector3.up); // text faces the user
            transform.localScale = Vector3.one * PixelsToMetres;            // it is smaller in the cockpit
        }

        /// <summary>Places the panel at a fixed world pose (used in the cockpit so it never blocks the HUD).</summary>
        public void PlaceAt(Vector3 position, Quaternion rotation, float scale = 1f)
        {
            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = Vector3.one * PixelsToMetres * scale;
        }
    }
}
