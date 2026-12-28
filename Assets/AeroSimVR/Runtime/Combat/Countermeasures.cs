using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// Burning flares and clouds of chaff in the air. A heat seeker checks each new flare once and may follow it instead; a
    /// radar seeker does the same with chaff. Neither looks at the other kind.
    /// </summary>
    public sealed class Countermeasures : MonoBehaviour
    {
        public sealed class Flare { public Vector3 position, velocity; public float life; public int id; public Team team; public bool chaff; }
        public const float BurnSeconds = 4f, ChaffSeconds = 5f;
        static readonly List<Flare> flares = new();
        static int nextId = 1;
        public static IReadOnlyList<Flare> Active => flares;

        public static Flare Drop(Vector3 position, Vector3 velocity, Team team, bool chaff = false)
        {
            var f = new Flare { position = position, velocity = velocity, life = chaff ? ChaffSeconds : BurnSeconds, id = nextId++, team = team, chaff = chaff };
            flares.Add(f);
            return f;
        }

        void OnDisable() => flares.Clear();
        public static void Shift(Vector3 by) { foreach (var f in flares) f.position += by; }
        void Update() => Step(Time.deltaTime);

        public static void Step(float dt)
        {
            for (int i = flares.Count - 1; i >= 0; i--)
            {
                var f = flares[i];
                // foil strips stop in the air at once and then hang there; a flare falls away burning
                f.velocity += f.chaff ? (Vector3.down * 2f - f.velocity * 3.5f) * dt : (Physics.gravity - f.velocity * 0.6f) * dt;
                f.position += f.velocity * dt; f.life -= dt;
                if (f.life <= 0f) { flares.RemoveAt(i); continue; }
                if (f.chaff)
                {
                    if (Random.value < dt * 26f) CombatEffects.Glow(f.position + Random.insideUnitSphere * Mathf.Lerp(7f, 1f, f.life / ChaffSeconds), f.velocity, 0.7f, 0.12f, new Color(0.85f, 0.9f, 1f, 1f));
                    if (Random.value < dt * 6f) CombatEffects.Smoke(f.position, f.velocity * 0.3f, 5f, 2.2f, new Color(0.75f, 0.78f, 0.82f, 0.22f));
                    continue;
                }
                CombatEffects.Glow(f.position, f.velocity * 0.5f, 5f * Mathf.Clamp01(f.life), 0.09f, new Color(1f, 0.85f, 0.6f, 1f));
                if (Random.value < dt * 22f) CombatEffects.Smoke(f.position, f.velocity * 0.15f, 3.5f, 2.6f, new Color(0.9f, 0.9f, 0.9f, 0.55f));
            }
        }
    }
}
