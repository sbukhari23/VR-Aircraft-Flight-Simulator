using System;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>All radio lines with their sound (Resources/RadioKit.asset, made by "AeroSim VR/Setup/Build Radio"). Every kind of flight uses the same ones.</summary>
    public sealed class RadioKit : ScriptableObject
    {
        public RadioChannel.Line[] lines = Array.Empty<RadioChannel.Line>();
        public Material textMaterial;
        public int IndexOf(string id) => Array.FindIndex(lines, l => l.id == id);
    }
}
