using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// Exhaust and vapour effects of one jet: afterburner plumes that grow with thrust and flicker, wing-tip vapour
    /// in hard turns and condensation trails at altitude. Works for the player's aircraft (reads the flight model)
    /// and for other jets (throttle and load factor set from outside).
    /// </summary>
    public sealed class JetEffects : MonoBehaviour
    {
        public FlightModel flight;
        public Transform[] plumes = System.Array.Empty<Transform>();
        public TrailRenderer[] tipTrails = System.Array.Empty<TrailRenderer>();
        public TrailRenderer[] contrails = System.Array.Empty<TrailRenderer>();
        public float vapourG = 4.5f, contrailAltitude = 6500f;
        /// <summary>For other jets: 0 = no plume, 1 = full afterburner.</summary>
        public float ExternalBurner { get; set; }
        public float ExternalG { get; set; } = 1f;

        float level;

        void Start() { foreach (var t in tipTrails) if (t != null) t.emitting = false; foreach (var t in contrails) if (t != null) t.emitting = false; Apply(0f); }

        void Update()
        {
            float burner = ExternalBurner, g = ExternalG;
            if (flight != null)
            {
                g = Mathf.Abs(flight.State.loadFactor); burner = 0f;
                for (int i = 0; i < flight.engines.Length; i++) if (flight.engines[i].Afterburner) burner += 1f / flight.engines.Length;
            }
            level = Mathf.MoveTowards(level, burner, Time.deltaTime * 3f);
            Apply(level);
            bool fast = flight == null || flight.State.airspeed > 90f;
            foreach (var t in tipTrails) if (t != null) t.emitting = g > vapourG && fast;
            bool high = transform.position.y > contrailAltitude;
            foreach (var t in contrails) if (t != null) t.emitting = high;
        }

        void Apply(float k)
        {
            float flicker = 1f + 0.06f * Mathf.Sin(Time.time * 61f) + 0.04f * Mathf.Sin(Time.time * 97f + 1f);
            foreach (var p in plumes)
            {
                if (p == null) continue;
                bool on = k > 0.02f;
                if (p.gameObject.activeSelf != on) p.gameObject.SetActive(on);
                if (on) p.localScale = new Vector3(0.75f + 0.25f * k, 0.75f + 0.25f * k, k * flicker);
            }
        }
    }
}
