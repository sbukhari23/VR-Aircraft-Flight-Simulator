using System;
using AeroSimVR.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AeroSimVR.World
{
    /// <summary>
    /// Keeps the player near the zero point of the scene (2026-12-24). Positions are 32-bit numbers: 20 km out they round
    /// to 2 mm, so the cockpit trembled and the layers of the displays, about a millimetre apart, flickered through each
    /// other. When the jet strays more than <see cref="radius"/>, the whole world is moved back in steps of
    /// <see cref="Step"/>. Code that stores absolute positions listens to <see cref="Shifted"/>; the world shaders add
    /// _AeroOrigin. Statically batched meshes cannot move, so scenes that use this must not have any.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class WorldOrigin : MonoBehaviour
    {
        public const float Step = 1024f;
        /// <summary>True position = position in the scene + Offset.</summary>
        public static Vector3 Offset { get; private set; }
        /// <summary>Everything has moved by this vector.</summary>
        public static event Action<Vector3> Shifted;

        public Transform focus;
        [Min(1024)] public float radius = 3000f;
        /// <summary>Extra condition, for worlds that are not always movable.</summary>
        public Func<bool> allowed;

        static readonly int ShaderOffset = Shader.PropertyToID("_AeroOrigin");

        public static Vector3 True(Vector3 inScene) => inScene + Offset;
        public static void Clear() { Offset = Vector3.zero; Shader.SetGlobalVector(ShaderOffset, Vector4.zero); }

        void OnDestroy() => Clear();

        // Before physics, where transforms hold the physics pose and not the interpolated one.
        void FixedUpdate()
        {
            if (focus == null || (allowed != null && !allowed())) return;
            Vector3 p = focus.position; p.y = 0f;
            if (p.sqrMagnitude < radius * radius) return;
            Move(new Vector3(-Mathf.Round(p.x / Step) * Step, 0f, -Mathf.Round(p.z / Step) * Step));
        }

        /// <summary>Puts the world back where it was built.</summary>
        public static void Restore() { if (Offset != Vector3.zero) Move(Offset); }

        public static void Move(Vector3 by)
        {
            if (by == Vector3.zero) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (!s.isLoaded) continue;
                foreach (GameObject root in s.GetRootGameObjects())
                {
                    if (root.transform is RectTransform) continue;
                    // An interpolated body would be drawn between its old and its new place for a frame.
                    Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>();
                    var modes = new RigidbodyInterpolation[bodies.Length];
                    for (int k = 0; k < bodies.Length; k++) { modes[k] = bodies[k].interpolation; bodies[k].interpolation = RigidbodyInterpolation.None; }
                    root.transform.position += by;
                    for (int k = 0; k < bodies.Length; k++) bodies[k].interpolation = modes[k];
                    foreach (TrailRenderer t in root.GetComponentsInChildren<TrailRenderer>())
                        for (int k = 0; k < t.positionCount; k++) t.SetPosition(k, t.GetPosition(k) + by);
                }
            }
            Physics.SyncTransforms();
            Offset -= by;
            Shader.SetGlobalVector(ShaderOffset, Offset);
            GunFire.Shift(by); Countermeasures.Shift(by); CombatEffects.Shift(by);
            Shifted?.Invoke(by);
        }
    }
}
