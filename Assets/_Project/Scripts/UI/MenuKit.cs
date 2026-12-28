using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace FlightSim.UI
{
    /// <summary>
    /// Builds world-space VR menus in code (no prefabs). HCI choices for VR: large targets (rows 84 px = 8.4 cm at the
    /// canvas scale, about 2.4° at 2 m), segmented choices instead of dropdowns, −/+ steppers instead of sliders (easier
    /// with a laser pointer), the current choice always highlighted, one column, plain words.
    /// </summary>
    public static class MenuKit
    {
        public const float PixelsToMetres = 0.001f;
        public static readonly Color Background = new Color(0.05f, 0.07f, 0.09f, 0.92f);
        public static readonly Color Accent = new Color(1f, 0.72f, 0.15f, 1f);
        public static readonly Color ButtonColour = new Color(0.16f, 0.2f, 0.24f, 1f);
        public static readonly Color ButtonHover = new Color(0.26f, 0.32f, 0.38f, 1f);
        public static readonly Color TextColour = new Color(0.9f, 0.93f, 0.96f);
        public static readonly Color MutedText = new Color(0.6f, 0.66f, 0.72f);

        /// <summary>Raised on every press, for a click sound.</summary>
        public static event Action Clicked;

        // ---------------- Canvas and pages ----------------

        public static Canvas CreateCanvas(string name, Transform parent, Vector2 sizePx)
        {
            EnsureEventSystem();
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = sizePx;
            rt.localScale = Vector3.one * PixelsToMetres;
            return canvas;
        }

        /// <summary>A full-size page with background and a vertical column. Only one page is shown at a time.</summary>
        public static Page CreatePage(Canvas canvas, string name, string title, string subtitle = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvas.transform, false);
            Stretch((RectTransform)go.transform);
            go.GetComponent<Image>().color = Background;

            var bar = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(go.transform, false);
            var brt = (RectTransform)bar.transform;
            brt.anchorMin = new Vector2(0, 1); brt.anchorMax = new Vector2(1, 1); brt.pivot = new Vector2(0.5f, 1);
            brt.sizeDelta = new Vector2(0, 10); brt.anchoredPosition = Vector2.zero;
            bar.GetComponent<Image>().color = Accent;

            var column = new GameObject("Column", typeof(RectTransform), typeof(VerticalLayoutGroup));
            column.transform.SetParent(go.transform, false);
            var crt = (RectTransform)column.transform;
            Stretch(crt); crt.offsetMin = new Vector2(48, 40); crt.offsetMax = new Vector2(-48, -40);
            var layout = column.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 18; layout.childControlHeight = true; layout.childControlWidth = true;
            layout.childForceExpandHeight = false; layout.childForceExpandWidth = true; layout.childAlignment = TextAnchor.UpperCenter;

            var page = new Page { root = go, column = column.transform };
            page.Text(title, 60, Accent, FontStyles.Bold, 76);
            if (!string.IsNullOrEmpty(subtitle)) page.Text(subtitle, 30, MutedText, FontStyles.Normal, 44);
            return page;
        }

        public sealed class Page
        {
            public GameObject root;
            public Transform column;
            readonly List<Action> refreshers = new List<Action>();

            public void Show(bool on) { root.SetActive(on); if (on) Refresh(); }
            public void Refresh() { foreach (var r in refreshers) r(); }

            public TextMeshProUGUI Text(string text, float size, Color colour, FontStyles style, float height)
            {
                var t = NewText(column, text, size, colour, style, TextAlignmentOptions.Left);
                Height(t.gameObject, height);
                return t;
            }

            public void Space(float height) { var g = new GameObject("Space", typeof(RectTransform)); g.transform.SetParent(column, false); Height(g, height); }

            /// <summary>A big full-width button.</summary>
            public Button Button(string label, Action onClick, bool primary = false)
            {
                var b = MakeButton(column, label, onClick, primary ? Accent : ButtonColour, primary ? Color.black : TextColour);
                Height(b.gameObject, 84);
                return b;
            }

            /// <summary>Label on the left, one button per option on the right; the current option is highlighted.</summary>
            public void Choice(string label, string[] options, Func<int> get, Action<int> set, string help = null)
            {
                var row = Row(label);
                var buttons = new Button[options.Length];
                for (int i = 0; i < options.Length; i++)
                {
                    int index = i;
                    buttons[i] = MakeButton(row, options[i], () => { set(index); Refresh(); }, ButtonColour, TextColour);
                    buttons[i].gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                }
                refreshers.Add(() =>
                {
                    int current = get();
                    for (int i = 0; i < buttons.Length; i++)
                    {
                        bool on = i == current;
                        var c = buttons[i].colors; c.normalColor = on ? Accent : ButtonColour; c.highlightedColor = on ? Accent : ButtonHover; c.selectedColor = c.normalColor;
                        buttons[i].colors = c;
                        buttons[i].GetComponentInChildren<TextMeshProUGUI>().color = on ? Color.black : TextColour;
                    }
                });
                if (help != null) Help(help);
            }

            /// <summary>Label, a − button, the value, a + button.</summary>
            public void Stepper(string label, Func<string> value, Action minus, Action plus, string minusSign = "−", string plusSign = "+", string help = null)
            {
                var row = Row(label);
                var m = MakeButton(row, minusSign, () => { minus(); Refresh(); }, ButtonColour, TextColour);
                m.gameObject.AddComponent<LayoutElement>().preferredWidth = 110;
                var v = NewText(row, "", 38, TextColour, FontStyles.Bold, TextAlignmentOptions.Center);
                v.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                var p = MakeButton(row, plusSign, () => { plus(); Refresh(); }, ButtonColour, TextColour);
                p.gameObject.AddComponent<LayoutElement>().preferredWidth = 110;
                refreshers.Add(() => v.text = value());
                if (help != null) Help(help);
            }

            /// <summary>A line of text that follows the choices.</summary>
            public void Info(Func<string> text, float height = 30, float size = 24)
            {
                var t = NewText(column, "", size, MutedText, FontStyles.Normal, TextAlignmentOptions.Left);
                Height(t.gameObject, height); refreshers.Add(() => t.text = text());
            }

            void Help(string text)
            {
                var t = NewText(column, text, 24, MutedText, FontStyles.Italic, TextAlignmentOptions.Left);
                Height(t.gameObject, 30);
            }

            Transform Row(string label)
            {
                var row = new GameObject(label + " Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                row.transform.SetParent(column, false);
                var h = row.GetComponent<HorizontalLayoutGroup>();
                h.spacing = 12; h.childControlHeight = true; h.childControlWidth = true; h.childForceExpandHeight = true; h.childForceExpandWidth = false;
                Height(row, 84);
                var l = NewText(row.transform, label, 36, TextColour, FontStyles.Normal, TextAlignmentOptions.Left);
                l.gameObject.AddComponent<LayoutElement>().preferredWidth = 330;
                return row.transform;
            }
        }

        // ---------------- Low-level helpers ----------------

        static Button MakeButton(Transform parent, string label, Action onClick, Color colour, Color textColour)
        {
            var go = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>(); img.color = Color.white;
            var b = go.GetComponent<Button>();
            var c = b.colors;
            c.normalColor = colour; c.highlightedColor = colour == Accent ? new Color(1f, 0.82f, 0.4f) : ButtonHover;
            c.pressedColor = Accent; c.selectedColor = colour; c.colorMultiplier = 1f; c.fadeDuration = 0.08f;
            b.colors = c;
            b.onClick.AddListener(() => { Clicked?.Invoke(); onClick?.Invoke(); });
            var t = NewText(go.transform, label, 36, textColour, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch((RectTransform)t.transform);
            return b;
        }

        static TextMeshProUGUI NewText(Transform parent, string text, float size, Color colour, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.text = text; t.fontSize = size; t.color = colour; t.fontStyle = style; t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Truncate;
            t.raycastTarget = false;
            return t;
        }

        static void Height(GameObject go, float h)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.preferredHeight = h; le.minHeight = h;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        /// <summary>World-space UI in XR needs an EventSystem with the XR UI input module.</summary>
        public static void EnsureEventSystem()
        {
            var es = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
            if (es == null) es = new GameObject("EventSystem").AddComponent<EventSystem>();
            if (es.GetComponent<XRUIInputModule>() == null)
            {
                foreach (var m in es.GetComponents<BaseInputModule>()) UnityEngine.Object.Destroy(m);
                es.gameObject.AddComponent<XRUIInputModule>();
            }
        }

        /// <summary>Places a canvas in front of the head at a comfortable distance, facing the user.</summary>
        public static void PlaceInFront(Transform canvas, float distance = 2f, float drop = 0.1f)
        {
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : new Vector3(0, 1.6f, 0);
            Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            canvas.position = eye + fwd * distance + Vector3.down * drop;
            canvas.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        }
    }
}
