using System.Collections.Generic;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using UnityEngine;
using UnityEngine.Audio;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// Cockpit click layer. Plays a click at each control's position:
    /// toggle switches and levers via AircraftSystems.SwitchChanged (so controller shortcuts click too),
    /// guards when they open/close, push buttons and rockers when pressed. Reads only; no edits to XR code.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CockpitControlAudio : MonoBehaviour
    {
        [Header("Clips")]
        public AudioClip switchOn;
        public AudioClip switchOff;
        [Tooltip("Optional: flaps and gear levers. Falls back to the switch clicks.")]
        public AudioClip leverDetent;
        public AudioClip guardOpen;
        public AudioClip guardClose;
        public AudioClip buttonPress;
        public AudioClip rockerClick;

        [Header("Mix")]
        public AudioMixerGroup output;
        [Range(0, 1)] public float volume = 0.6f;
        [Tooltip("Pitch used for the guard close sound (lets one clip serve open and close).")]
        public float guardClosePitch = 0.85f;
        [Tooltip("Ignore events for this long after start, so initial switch setup is silent.")]
        public float startupMute = 0.5f;

        AircraftSystems systems;
        readonly Dictionary<SwitchFunction, CockpitToggleSwitch> switchByFunction = new Dictionary<SwitchFunction, CockpitToggleSwitch>();
        CockpitGuard[] guards = new CockpitGuard[0];
        bool[] guardOpenState = new bool[0];
        CockpitPokeControl[] pressables = new CockpitPokeControl[0];
        bool[] pressedState = new bool[0];
        AudioSource[] pool;
        int next;
        float startTime;

        void Awake()
        {
            systems = GetComponent<AircraftSystems>();
            foreach (var s in GetComponentsInChildren<CockpitToggleSwitch>(true))
                if (!switchByFunction.ContainsKey(s.function)) switchByFunction.Add(s.function, s);

            guards = GetComponentsInChildren<CockpitGuard>(true);
            guardOpenState = new bool[guards.Length];

            var list = new List<CockpitPokeControl>();
            list.AddRange(GetComponentsInChildren<CockpitPushButton>(true));
            list.AddRange(GetComponentsInChildren<CockpitRocker>(true));
            pressables = list.ToArray();
            pressedState = new bool[pressables.Length];

            pool = new AudioSource[4];
            for (int i = 0; i < pool.Length; i++)
            {
                var go = new GameObject("Audio_Click" + i);
                go.transform.SetParent(transform, false);
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 1f;
                a.spatialize = true;
                a.dopplerLevel = 0f;
                a.rolloffMode = AudioRolloffMode.Logarithmic;
                a.minDistance = 0.3f;
                a.maxDistance = 20f;
                a.outputAudioMixerGroup = output;
                pool[i] = a;
            }
        }

        void OnEnable()
        {
            startTime = Time.time;
            if (systems != null) systems.SwitchChanged += OnSwitchChanged;
            for (int i = 0; i < guards.Length; i++) guardOpenState[i] = guards[i] != null && guards[i].IsOpen;
        }

        void OnDisable()
        {
            if (systems != null) systems.SwitchChanged -= OnSwitchChanged;
        }

        bool Muted => Time.time - startTime < startupMute;

        void OnSwitchChanged(SwitchFunction f, int position)
        {
            if (Muted) return;
            CockpitToggleSwitch sw;
            if (!switchByFunction.TryGetValue(f, out sw) || sw == null) return; // e.g. NWS button: handled as a press
            bool isLever = f == SwitchFunction.Flaps || f == SwitchFunction.Gear;
            AudioClip clip = isLever && leverDetent != null ? leverDetent : (position > 0 ? switchOn : switchOff);
            Play(clip, sw.PressCentre, 1f);
        }

        void Update()
        {
            bool muted = Muted;
            for (int i = 0; i < guards.Length; i++)
            {
                var g = guards[i];
                if (g == null) continue;
                bool open = g.IsOpen;
                if (open != guardOpenState[i])
                {
                    guardOpenState[i] = open;
                    if (!muted) Play(open ? guardOpen : (guardClose != null ? guardClose : guardOpen), g.PressCentre, open ? 1f : guardClosePitch);
                }
            }
            for (int i = 0; i < pressables.Length; i++)
            {
                var p = pressables[i];
                if (p == null) continue;
                bool pressed = p.PressedBy != null;
                if (pressed && !pressedState[i] && !muted)
                    Play(p is CockpitRocker ? (rockerClick != null ? rockerClick : buttonPress) : buttonPress, p.PressCentre, 1f);
                pressedState[i] = pressed;
            }
        }

        void Play(AudioClip clip, Vector3 worldPos, float pitch)
        {
            if (clip == null) return;
            var a = pool[next];
            next = (next + 1) % pool.Length;
            a.transform.position = worldPos;
            a.pitch = pitch * Random.Range(0.97f, 1.03f); // slight variation so repeats don't sound identical
            a.PlayOneShot(clip, volume);
        }
    }
}
