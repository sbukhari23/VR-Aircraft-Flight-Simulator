using System.Linq;
using AeroSimVR.Mission;
using FlightSim.Core;
using UnityEngine;

namespace FlightSim.Environments
{
    /// <summary>The airport's hangars as places where a parked jet can be rearmed or exchanged (ServiceBoard).</summary>
    public static class AirportHangars
    {
        /// <summary>From inside the hangar to about forty metres in front of its doors.</summary>
        const float Reach = 60f;

        public static void Mark()
        {
            for (int i = 1; i <= 4; i++)
            {
                GameObject hangar = GameObject.Find("Hangar_" + i);
                if (hangar != null && hangar.GetComponentInChildren<ServicePoint>() == null) ServicePoint.Put(hangar.transform, hangar.transform.TransformPoint(new Vector3(0f, 0f, -18f)), Reach)
                    .Hangar(hangar.transform.rotation, new Vector2(21f, 18f), hangar.transform.TransformPoint(new Vector3(0f, 0f, -11f)));      // where the jets of the start on foot stand
            }
        }

        /// <summary>Every jet of the catalogue.</summary>
        public static GameObject[] Fleet()
        {
            AircraftCatalog catalog = AircraftCatalog.Load();
            return catalog == null ? System.Array.Empty<GameObject>() : catalog.aircraft.Where(a => a != null && a.prefab != null).Select(a => a.prefab).ToArray();
        }
    }
}
