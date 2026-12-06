using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Parts;
using SkyForge.VehiclePhysics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Turns the build into physical vehicles for Drive mode, and removes them again afterwards.
    ///
    /// Every group of parts that touch face to face is "welded" into one GameObject with one Rigidbody.
    /// Each part keeps its own collider as a child, and Unity combines child colliders into one
    /// "compound" collider for the body. The build itself (the BuildModel) is never changed.
    /// </summary>
    public class VehicleSpawner : MonoBehaviour
    {
        [SerializeField] private InputActionAsset controls;
        [Tooltip("Lift the vehicles this far when they appear, so nothing starts stuck in the ground.")]
        [SerializeField] private float spawnLift = 0.05f;

        private readonly List<VehicleController> spawned = new List<VehicleController>();

        public IReadOnlyList<VehicleController> Vehicles => spawned;

        /// <summary>The vehicle with the driver's seat, or null when the build has no seat.</summary>
        public VehicleController Driven { get; private set; }

        public void Spawn(BuildModel model)
        {
            Despawn();
            PartCatalog catalog = model.Catalog;

            // The driver sits in the seat placed first (lowest id).
            int driverSeatId = 0;
            foreach (PlacedPart part in model.Parts)
            {
                if (catalog.TryGet(part.PartId, out PartDefinition def) && def.Function == PartFunction.Seat &&
                    (driverSeatId == 0 || part.Id < driverSeatId))
                {
                    driverSeatId = part.Id;
                }
            }

            List<List<PlacedPart>> groups = PartConnectivity.FindGroups(model);
            for (int i = 0; i < groups.Count; i++)
            {
                VehicleController vehicle = SpawnGroup(groups[i], catalog, $"Vehicle {i + 1}", driverSeatId);
                spawned.Add(vehicle);
                if (vehicle.HasDriver) Driven = vehicle;
            }
        }

        public void Despawn()
        {
            foreach (VehicleController vehicle in spawned)
            {
                if (vehicle == null) continue;
                vehicle.gameObject.SetActive(false); // gone from physics right away; Destroy happens at frame end
                Destroy(vehicle.gameObject);
            }
            spawned.Clear();
            Driven = null;
        }

        private VehicleController SpawnGroup(List<PlacedPart> parts, PartCatalog catalog, string name, int driverSeatId)
        {
            // The root sits at the build origin, so every part keeps the exact position it was built at.
            var root = new GameObject(name);
            root.transform.SetParent(transform, false);
            root.transform.position = Vector3.up * spawnLift;

            Transform driverSeat = null;
            foreach (PlacedPart part in parts)
            {
                if (!catalog.TryGet(part.PartId, out PartDefinition definition) || definition.Prefab == null) continue;

                GameObject go = Instantiate(definition.Prefab, root.transform);
                go.transform.SetLocalPositionAndRotation(BuildView.PartWorldPosition(part), BuildView.PartWorldRotation(part));
                go.name = $"{definition.DisplayName} #{part.Id}";
                go.AddComponent<PartInstance>().Init(part.Id, part.PartId);
                PartColorizer.Apply(go, part.Color);

                switch (definition.Function)
                {
                    case PartFunction.Wheel:
                        // A driving wheel touches the ground with its raycast, not with a collider.
                        // (Immediate, so the Rigidbody we add below never sees it.)
                        foreach (Collider c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
                        go.AddComponent<RaycastWheel>();
                        break;
                    case PartFunction.Seat:
                        if (part.Id == driverSeatId) driverSeat = go.transform;
                        break;
                }
            }

            // Mass and balance point come from the part definitions (Unity would assume equal density).
            MassProperties mass = MassProperties.Compute(parts, catalog);
            var body = root.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(1f, mass.Mass);
            body.centerOfMass = mass.CenterOfMass; // root is unrotated at the origin, so build space = local space
            body.interpolation = RigidbodyInterpolation.Interpolate; // smooth movement between physics steps
            body.linearDamping = 0.05f;
            body.angularDamping = 0.3f;

            var vehicle = root.AddComponent<VehicleController>();
            vehicle.Init(driverSeat, controls);
            return vehicle;
        }
    }
}
