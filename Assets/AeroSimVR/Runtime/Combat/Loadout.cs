using System;
using System.Text;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>What hangs on one side of a pair of stations: up to two kinds of weapon.</summary>
    [Serializable]
    public struct StationLoad
    {
        public string name;
        public Weapon a; public int countA;
        public Weapon b; public int countB;
        [Tooltip("Satellite guided bomb of this load, e.g. GBU-38.")] public string bomb;
    }

    /// <summary>A left and a right station that are loaded alike: the choices, the usual choice per task, and the visible stores.</summary>
    [Serializable]
    public sealed class StationPair
    {
        public string name;
        public StationLoad[] options = Array.Empty<StationLoad>();
        [Tooltip("Option for air combat, strike and mixed tasks.")] public int[] preset = { 0, 0, 0 };
        [Tooltip("Places under the wing, in the order of the weapons; empty for an internal bay.")] public Transform[] left = Array.Empty<Transform>(), right = Array.Empty<Transform>();
    }

    public enum LoadoutPreset { Air, Strike, Mixed }

    /// <summary>Weapon data that does not change in flight.</summary>
    public static class Stores
    {
        public static float Mass(Weapon w, string bomb) => w switch
        {
            Weapon.HeatSeeker => 85f, Weapon.Radar => 152f, Weapon.Strike => 300f, Weapon.Bomb => 241f,
            Weapon.GuidedBomb => bomb == "GBU-32" ? 460f : 253f, Weapon.SmallBomb => 129f, _ => 0f,
        };
        /// <summary>Drag area hanging outside, m^2.</summary>
        public static float Drag(Weapon w) => w switch { Weapon.HeatSeeker => 0.010f, Weapon.Radar => 0.018f, Weapon.Strike => 0.045f, Weapon.GuidedBomb or Weapon.Bomb => 0.035f, Weapon.SmallBomb => 0.015f, _ => 0f };
    }

    /// <summary>The numbers that a choice of stations comes to.</summary>
    public struct LoadoutTotal
    {
        public int heat, radar, strike, guided, small, bombs; public string bomb; public float mass, drag;

        public static LoadoutTotal Of(StationPair[] stations, int[] picks)
        {
            var t = new LoadoutTotal { bomb = "GBU-38" };
            foreach (var s in stations) foreach (var o in s.options) if (!string.IsNullOrEmpty(o.bomb)) t.bomb = o.bomb;     // one kind per aircraft
            for (int i = 0; i < stations.Length; i++)
            {
                if (stations[i].options.Length == 0) continue;
                var o = stations[i].options[Mathf.Clamp(picks != null && i < picks.Length ? picks[i] : 0, 0, stations[i].options.Length - 1)];
                t.Add(o.a, 2 * o.countA, o.bomb); t.Add(o.b, 2 * o.countB, o.bomb);
            }
            return t;
        }

        void Add(Weapon w, int n, string name)
        {
            if (n <= 0) return;
            switch (w) { case Weapon.HeatSeeker: heat += n; break; case Weapon.Radar: radar += n; break; case Weapon.Strike: strike += n; break; case Weapon.GuidedBomb: guided += n; break; case Weapon.SmallBomb: small += n; break; case Weapon.Bomb: bombs += n; break; default: return; }
            mass += n * Stores.Mass(w, name); drag += n * Stores.Drag(w);
        }

        public static int[] Preset(StationPair[] stations, LoadoutPreset p)
        {
            var r = new int[stations.Length]; for (int i = 0; i < r.Length; i++) r[i] = stations[i].preset[(int)p]; return r;
        }

        /// <summary>Nothing hangs anywhere: only the gun.</summary>
        public static int[] Clean(StationPair[] stations) => Array.ConvertAll(stations, s => Mathf.Max(0, Array.FindIndex(s.options, o => o.countA + o.countB == 0)));

        public override string ToString()
        {
            var s = new StringBuilder();
            void Item(int n, string name) { if (n > 0) s.Append(s.Length > 0 ? "   " : "").Append(n).Append("x ").Append(name); }
            Item(heat, "AIM-9X"); Item(radar, "AIM-120"); Item(strike, "AGM-65"); Item(guided, bomb); Item(small, "GBU-39"); Item(bombs, "MK-82");
            return s.Length > 0 ? s.ToString() : "GUN ONLY";
        }
    }
}
