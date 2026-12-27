using System;
using UnityEngine;

namespace FlightSim.Core
{
    /// <summary>
    /// The aircraft the player can choose (SessionState.Data.aircraftId). Lives in Resources so the jets are part of
    /// every build. The Selection Menu should list these entries and write the chosen id into the session.
    /// </summary>
    [CreateAssetMenu(menuName = "Flight Sim/Aircraft Catalog", fileName = "AircraftCatalog")]
    public sealed class AircraftCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Id stored in SessionState.aircraftId; also the name the spawned jet gets.")]
            public string id;
            [Tooltip("Name to show in menus.")]
            public string displayName;
            public GameObject prefab;
        }

        public Entry[] aircraft = new Entry[0];

        public const string ResourcePath = "FlightSim/AircraftCatalog";
        static AircraftCatalog cached;
        public static AircraftCatalog Load() => cached != null ? cached : (cached = Resources.Load<AircraftCatalog>(ResourcePath));

        public Entry Find(string id)
        {
            foreach (var e in aircraft) if (e != null && e.prefab != null && e.id == id) return e;
            return null;
        }
    }
}
