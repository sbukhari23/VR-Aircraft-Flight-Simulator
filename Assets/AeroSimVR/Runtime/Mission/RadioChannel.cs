using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>Plays radio lines one after another with subtitles that float, softly following the head, below the view.</summary>
    public sealed class RadioChannel : MonoBehaviour
    {
        [Serializable] public struct Line { public string id, speaker, text; public AudioClip clip; }
        public Line[] lines = Array.Empty<Line>();
        [Range(0, 1)] public float volume = 0.85f;
        public bool subtitles = true;
        public Material textMaterial;

        public string Current { get; private set; } = "";
        public int Said { get; private set; }

        readonly Queue<int> queue = new(); readonly Dictionary<string, float> lastSaid = new();
        AudioSource voice; TextMeshPro label; float until; bool placed;

        void Awake()
        {
            voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0f; voice.priority = 10;
            var go = new GameObject("Subtitles"); go.transform.SetParent(transform, false);
            label = go.AddComponent<TextMeshPro>();
            ((RectTransform)go.transform).sizeDelta = new Vector2(1.3f, 0.2f);
            label.fontSize = 0.42f; label.alignment = TextAlignmentOptions.Center; label.textWrappingMode = TextWrappingModes.Normal; label.color = new Color(1f, 1f, 1f, 0.95f);
            if (textMaterial != null) label.fontSharedMaterial = textMaterial;
            label.text = "";
        }

        /// <summary>Queues a line. A line said less than cooldown seconds ago is skipped. Urgent lines jump the queue.</summary>
        public bool Say(string id, float cooldown = 0f, bool urgent = false)
        {
            if (lastSaid.TryGetValue(id, out float t) && Time.time - t < cooldown) return false;
            int i = Array.FindIndex(lines, l => l.id == id);
            if (i < 0) { Debug.LogWarning("[AeroSim] Unknown radio line " + id); return false; }
            lastSaid[id] = Time.time; Said++;
            if (urgent) { queue.Clear(); until = 0f; if (voice != null) voice.Stop(); }
            queue.Enqueue(i);
            return true;
        }

        void Update()
        {
            if (Time.time >= until)
            {
                if (queue.Count > 0)
                {
                    var l = lines[queue.Dequeue()];
                    Current = l.speaker + ": " + l.text;
                    float s = l.clip != null ? l.clip.length : 1.5f + l.text.Length * 0.055f;
                    if (l.clip != null) voice.PlayOneShot(l.clip, volume);
                    until = Time.time + s + 0.45f;
                    label.text = subtitles ? "<color=#8FE0A0>" + l.speaker + "</color>\n" + l.text : "";
                }
                else if (Current.Length > 0) { Current = ""; label.text = ""; }
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main; if (cam == null || label == null) return;
            // Lazy follow in the head's frame of reference (the cockpit), so it stays put in a manoeuvring jet.
            var frame = cam.transform.parent != null ? cam.transform.parent : cam.transform;
            Vector3 want = frame.InverseTransformPoint(cam.transform.TransformPoint(new Vector3(0f, -0.42f, 1.5f)));
            if (label.transform.parent != frame) { label.transform.SetParent(frame, false); placed = false; }
            label.transform.localPosition = placed ? Vector3.Lerp(label.transform.localPosition, want, 1f - Mathf.Exp(-2.5f * Time.deltaTime)) : want;
            placed = true;
            Vector3 look = label.transform.position - cam.transform.position;
            if (look.sqrMagnitude > 1e-4f) label.transform.rotation = Quaternion.LookRotation(look, frame.up);
        }
    }
}
