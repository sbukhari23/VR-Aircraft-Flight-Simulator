using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>Pure helpers that turn raw controller values into pilot commands.</summary>
    public static class FlightInputShaping
    {
        /// <summary>Flap detents: up, half, full.</summary>
        public static readonly float[] FlapDetents = { 0f, 0.5f, 1f };

        /// <summary>
        /// Applies a centre dead zone, rescales the remaining travel to the full range, then blends in a cubic
        /// curve (expo) for finer control near centre. Output is clamped to [-1, 1].
        /// </summary>
        public static float Axis(float raw, float deadZone, float expo)
        {
            raw = Mathf.Clamp(raw, -1f, 1f);
            deadZone = Mathf.Clamp(deadZone, 0f, 0.95f);
            float magnitude = Mathf.Abs(raw);
            if (magnitude <= deadZone) return 0f;
            float x = (magnitude - deadZone) / (1f - deadZone);
            expo = Mathf.Clamp01(expo);
            x = (1f - expo) * x + expo * x * x * x;
            return Mathf.Sign(raw) * Mathf.Clamp01(x);
        }

        /// <summary>Next flap detent after the current setting, wrapping from full back to up.</summary>
        public static float NextFlapDetent(float current)
        {
            for (int i = 0; i < FlapDetents.Length; i++)
                if (current < FlapDetents[i] - 0.01f) return FlapDetents[i];
            return FlapDetents[0];
        }
    }
}
