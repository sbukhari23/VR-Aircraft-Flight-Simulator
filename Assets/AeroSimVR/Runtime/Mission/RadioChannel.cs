using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>
    /// The one radio of a flight: plays calls one after another with subtitles that float, softly following the head, below the
    /// view. A call is a line or several pieces said in one breath ("group BRAA", "three four zero", "twelve", ...). It keeps quiet
    /// while the jet has no power, and drops calls that have waited too long to make sense.
    /// </summary>
    public sealed class RadioChannel : MonoBehaviour
    {
        [Serializable] public struct Line { public string id, speaker, text; public AudioClip clip; }
        public RadioKit kit;
        [Range(0, 1)] public float volume = 0.85f;
        public bool subtitles = true;

        /// <summary>The radio of this flight; null if there is none.</summary>
        public static RadioChannel Instance { get; private set; }
        /// <summary>The pilot's radio has power. Calls wait meanwhile.</summary>
        public bool Powered { get; set; } = true;
        public string Current { get; private set; } = "";
        public int Said { get; private set; }
        /// <summary>Nothing is being said and nothing waits.</summary>
        public bool Idle => now == null && queue.Count == 0;
        /// <summary>Seconds since the last word.</summary>
        public float Silence => Idle ? Time.time - quietSince : 0f;

        sealed class Call { public int[] parts; public float at, fresh; public bool urgent, traffic; public string speaker, text; public Func<string[]> latest; }
        readonly List<Call> queue = new(); readonly Dictionary<string, float> lastSaid = new();
        Call now; int part; AudioSource voice; TextMeshPro label; float until, quietSince; bool placed;

        /// <summary>The radio of this flight, made under the given object if there is none yet; null without a RadioKit in the project.</summary>
        public static RadioChannel Get(Transform parent)
        {
            if (Instance != null) return Instance;
            var kit = Resources.Load<RadioKit>("RadioKit"); if (kit == null) return null;
            var g = new GameObject("Radio"); g.SetActive(false); g.transform.SetParent(parent, false);
            var r = g.AddComponent<RadioChannel>(); r.kit = kit; g.SetActive(true);
            return r;
        }

        void Awake()
        {
            Instance = this; if (kit == null) kit = Resources.Load<RadioKit>("RadioKit");
            voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0f; voice.priority = 10;
        }

        /// <summary>The label hangs on the pilot's rig, which may go away with a jet; then a new one is made.</summary>
        void Show(string text)
        {
            if (label == null)
            {
                if (text.Length == 0) return;
                var go = new GameObject("Subtitles"); go.transform.SetParent(transform, false);
                label = go.AddComponent<TextMeshPro>();
                ((RectTransform)go.transform).sizeDelta = new Vector2(1.3f, 0.2f);
                label.fontSize = 0.42f; label.alignment = TextAlignmentOptions.Center; label.textWrappingMode = TextWrappingModes.Normal; label.color = new Color(1f, 1f, 1f, 0.95f);
                if (kit != null && kit.textMaterial != null) label.fontSharedMaterial = kit.textMaterial;
                placed = false;
            }
            label.text = text;
        }

        /// <summary>A group of aircraft as a controller calls it: bearing, range (nautical miles), altitude (thousands of feet) and aspect,
        /// seen from the fighter. lead = the line it begins with. Scene axes: +z is north.</summary>
        public static string[] Braa(string lead, Vector3 fighter, Vector3 group, Vector3 groupVelocity)
        {
            Vector3 to = group - fighter; float bearing = Mathf.Repeat(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 360f); int b = Mathf.RoundToInt(bearing / 10f) * 10; if (b == 0) b = 360;
            float miles = new Vector2(to.x, to.z).magnitude / 1852f; int r = miles <= 20.5f ? Mathf.Max(1, Mathf.RoundToInt(miles)) : Mathf.Min(40, Mathf.RoundToInt(miles / 5f) * 5);
            int a = Mathf.Clamp(Mathf.RoundToInt(group.y * 3.28084f / 1000f), 1, 30);
            float nose = Vector2.Angle(new Vector2(groupVelocity.x, groupVelocity.z), new Vector2(-to.x, -to.z));
            return new[] { lead, $"b{b:000}", $"r{r:00}", $"a{a:00}", nose <= 30f ? "s_hot" : nose <= 70f ? "s_flanking" : nose <= 120f ? "s_beaming" : "s_cold" };
        }

        void OnDestroy() { if (Instance == this) Instance = null; if (label != null) Destroy(label.gameObject); }

        /// <summary>Queues a line. A line said less than cooldown seconds ago is skipped. Urgent lines go first and cut into others.</summary>
        public bool Say(string id, float cooldown = 0f, bool urgent = false, float fresh = 60f) => Say(new[] { id }, cooldown, urgent, fresh);

        /// <summary>Queues a call made of pieces. fresh = seconds it may wait for its turn. traffic = other aircraft: quiet, no subtitle.
        /// latest = asked for the pieces again when the call begins (null = no longer true, nothing is said): positions change while a call waits.</summary>
        public bool Say(string[] ids, float cooldown = 0f, bool urgent = false, float fresh = 60f, bool traffic = false, Func<string[]> latest = null)
        {
            if (kit == null) return false;
            if (cooldown > 0f && lastSaid.TryGetValue(ids[0], out float t) && Time.time - t < cooldown) return false;
            var c = new Call { latest = latest, at = Time.time, fresh = fresh, urgent = urgent, traffic = traffic };
            if (!Fill(c, ids)) return false;
            lastSaid[ids[0]] = Time.time; Said++;
            if (!urgent) { queue.Add(c); return true; }
            int at = 0; while (at < queue.Count && queue[at].urgent) at++;
            queue.Insert(at, c);
            if (now != null && !now.urgent)        // an ordinary call is cut off and said again afterwards
            {
                if (!now.traffic) { now.at = Time.time; queue.Insert(at + 1, now); }
                Stop();
            }
            return true;
        }

        bool Fill(Call c, string[] ids)
        {
            c.parts = new int[ids.Length]; c.text = "";
            for (int i = 0; i < ids.Length; i++)
            {
                c.parts[i] = kit.IndexOf(ids[i]);
                if (c.parts[i] < 0) { Debug.LogWarning("[AeroSim] Unknown radio line " + ids[i]); return false; }
                var l = kit.lines[c.parts[i]]; if (i == 0) c.speaker = l.speaker; c.text += (i == 0 ? "" : i == 1 ? " " : ", ") + l.text;
            }
            return true;
        }

        /// <summary>Forgets everything that has not been said yet (a new flight).</summary>
        public void Clear() { queue.Clear(); lastSaid.Clear(); Stop(); }
        void Stop() { if (voice != null) voice.Stop(); now = null; until = 0f; quietSince = Time.time; Current = ""; Show(""); }

        void Update()
        {
            if (!Powered) { if (now != null) { if (!now.traffic) queue.Insert(0, now); Stop(); } foreach (var q in queue) q.at = Time.time; return; }
            if (Time.time < until) return;
            if (now != null && ++part < now.parts.Length) { Play(); return; }
            if (now != null) { now = null; quietSince = Time.time; until = Time.time + 0.4f; if (queue.Count > 0) return; }
            while (queue.Count > 0 && Time.time - queue[0].at > queue[0].fresh) queue.RemoveAt(0);
            if (queue.Count == 0) { if (Current.Length > 0) { Current = ""; Show(""); } return; }
            now = queue[0]; queue.RemoveAt(0); part = 0;
            if (now.latest != null) { var ids = now.latest(); if (ids == null || !Fill(now, ids)) { now = null; return; } }
            Current = now.speaker + ": " + now.text; Show(subtitles && !now.traffic ? "<color=#8FE0A0>" + now.speaker + "</color>\n" + now.text : "");
            Play();
        }

        void Play()
        {
            var l = kit.lines[now.parts[part]];
            if (l.clip != null) voice.PlayOneShot(l.clip, volume * (now.traffic ? 0.45f : 1f));
            until = Time.time + (l.clip != null ? l.clip.length : 1.5f + l.text.Length * 0.055f);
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
