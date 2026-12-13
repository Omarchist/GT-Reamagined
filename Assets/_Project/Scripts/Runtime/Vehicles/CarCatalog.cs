using System.Collections.Generic;
using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>All drivable cars, in showroom order. Lives at Resources/CarCatalog.</summary>
    [CreateAssetMenu(menuName = "GTR/Car Catalog", fileName = "CarCatalog")]
    public class CarCatalog : ScriptableObject
    {
        public const string ResourcePath = "CarCatalog";
        public const string DefaultCarId = "hoshiro_raiden_rs";

        [SerializeField] private List<CarSpec> cars = new List<CarSpec>();

        public IReadOnlyList<CarSpec> Cars => cars;

        public void SetCars(List<CarSpec> list) => cars = list;

        public CarSpec Find(string id)
        {
            foreach (CarSpec car in cars)
                if (car != null && car.id == id) return car;
            return null;
        }

        public int IndexOf(string id)
        {
            for (int i = 0; i < cars.Count; i++)
                if (cars[i] != null && cars[i].id == id) return i;
            return -1;
        }

        private static CarCatalog _loaded;

        public static CarCatalog Load()
        {
            if (_loaded == null) _loaded = Resources.Load<CarCatalog>(ResourcePath);
            return _loaded;
        }
    }
}
