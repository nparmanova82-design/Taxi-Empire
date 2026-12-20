using System.Collections.Generic;
using UnityEngine;

namespace TaxiEmpire.Vehicles
{
    /// <summary>Catalogue of every car in the game.</summary>
    [CreateAssetMenu(menuName = "Taxi Empire/Vehicle Database", fileName = "VehicleDatabase")]
    public sealed class VehicleDatabase : ScriptableObject
    {
        [SerializeField] private List<VehicleDefinition> vehicles = new();

        public IReadOnlyList<VehicleDefinition> Vehicles => vehicles;

        public VehicleDefinition Find(string id) => vehicles.Find(v => v != null && v.id == id);

#if UNITY_EDITOR
        public void SetVehicles(IEnumerable<VehicleDefinition> items) => vehicles = new List<VehicleDefinition>(items);
#endif
    }
}
