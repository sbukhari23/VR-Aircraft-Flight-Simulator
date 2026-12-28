using System;
using System.Collections.Generic;
using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.Combat
{
    public enum Team { Friendly, Hostile }

    /// <summary>
    /// Anything that can be tracked, shot at and destroyed: AI jets, ground sites and the player's own aircraft.
    /// Hits are tested against a sphere (hitRadius), so AI aircraft need no colliders. On the player's jet a hit is
    /// passed on to the structural damage model, so a missile near the left wing costs the left wing.
    /// </summary>
    public sealed class CombatTarget : MonoBehaviour
    {
        public string displayName = "TARGET";
        public Team team = Team.Hostile;
        [Tooltip("True for aircraft: air-to-air weapons can lock it. False for ground targets.")]
        public bool airborne = true;
        [Min(1)] public float maxHealth = 100f;
        [Min(0.5f)] public float hitRadius = 9f;
        [Tooltip("Explosion size when destroyed (metres).")]
        [Min(1)] public float explosionSize = 22f;
        [Tooltip("Hide the visuals when destroyed (ground targets keep their burnt base).")]
        public GameObject[] hideOnDestroy = Array.Empty<GameObject>();

        public float Health { get; private set; } = -1f;
        public bool Alive => Health > 0f && isActiveAndEnabled;
        public Vector3 Velocity { get; private set; }
        public Vector3 Position => body != null ? body.worldCenterOfMass : transform.position;
        public bool IsPlayer => damageModel != null;
        /// <summary>How hot the engines look to a heat seeker: about 0.6 idling, 1 at full dry power, 1.4 in afterburner.</summary>
        public float Heat { get; set; } = 1f;

        public static readonly List<CombatTarget> All = new();
        /// <summary>(victim, attacker). Raised once, when health reaches zero.</summary>
        public static event Action<CombatTarget, CombatTarget> AnyDestroyed;
        /// <summary>(victim, damage, world point).</summary>
        public event Action<CombatTarget, float, Vector3> Hit;

        Rigidbody body;
        AircraftDamage damageModel;
        Vector3 last;

        void Awake() => Initialise();

        /// <summary>Public so edit-mode tests can set the target up without play mode.</summary>
        public void Initialise()
        {
            Health = maxHealth;
            body = GetComponent<Rigidbody>();
            damageModel = GetComponent<AircraftDamage>();
            last = transform.position;
            if (!All.Contains(this)) All.Add(this);
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); last = transform.position; World.WorldOrigin.Shifted += OnShift; }
        void OnDisable() { All.Remove(this); World.WorldOrigin.Shifted -= OnShift; }
        void OnShift(Vector3 by) => last += by;

        void FixedUpdate() => Track(Time.fixedDeltaTime);

        public void Track(float dt)
        {
            if (body != null && !body.isKinematic) { Velocity = body.linearVelocity; return; }
            if (dt > 0f) Velocity = (transform.position - last) / dt;
            last = transform.position;
        }

        /// <summary>For movers that know their own velocity (AI jets), so it is exact from the first step.</summary>
        public void SetVelocity(Vector3 v) { Velocity = v; last = transform.position; }

        /// <summary>direction: flight path of a round (it is traced through the player's jet); zero for a warhead burst.</summary>
        public void Damage(float amount, Vector3 point, CombatTarget attacker, Vector3 direction = default)
        {
            if (Health <= 0f || amount <= 0f) return;
            if (damageModel != null && damageModel.Internals != null)
            {
                // The player's jet has no health pool: it is lost when it breaks up, burns out or hits the ground.
                if (damageModel.Crashed) { Health = 0f; return; }
                Hit?.Invoke(this, amount, point);
                if (direction.sqrMagnitude > 1e-6f)
                {
                    // the round passed within hitRadius; bring its line halfway to the airframe, then trace it exactly
                    if (damageModel.Internals.Hit(Vector3.Lerp(point, Position, 0.5f), direction, amount / 6f)) CombatEffects.Sparks(point, Velocity * 0.9f, 6);
                }
                else damageModel.Internals.Blast(point, amount);
                Health = Mathf.Max(1f, maxHealth * damageModel.Internals.BodyHealth);
                if (damageModel.Crashed) { Health = 0f; AnyDestroyed?.Invoke(this, attacker); }
                return;
            }
            Health = Mathf.Max(0f, Health - amount);
            Hit?.Invoke(this, amount, point);
            if (damageModel != null) DamageStructure(amount, point);
            if (Health > 0f) return;
            foreach (var g in hideOnDestroy) if (g != null) g.SetActive(false);
            CombatEffects.Explosion(Position, explosionSize, Velocity * 0.3f);
            if (damageModel != null && !damageModel.Crashed) damageModel.Crash("shot down");
            AnyDestroyed?.Invoke(this, attacker);
        }

        /// <summary>Player's jet: the two attached parts closest to the hit take the damage.</summary>
        void DamageStructure(float amount, Vector3 point)
        {
            BreakablePart a = null, b = null; float da = float.MaxValue, db = float.MaxValue;
            foreach (var p in damageModel.parts)
            {
                if (p == null || p.Separated) continue;
                float d = (p.WorldCentre() - point).sqrMagnitude;
                if (d < da) { b = a; db = da; a = p; da = d; }
                else if (d < db) { b = p; db = d; }
            }
            if (a != null && a.Damage(amount * 0.012f)) damageModel.Break(a, "hit");
            if (b != null && !b.Separated && b.Damage(amount * 0.006f)) damageModel.Break(b, "hit");
        }

        /// <summary>As new again (the mission is flown once more).</summary>
        public void Repair() { Health = maxHealth; foreach (var g in hideOnDestroy) if (g != null) g.SetActive(true); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); AnyDestroyed = null; }
    }
}
