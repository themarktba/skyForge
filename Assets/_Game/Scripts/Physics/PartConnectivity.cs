using System.Collections.Generic;
using System.Linq;
using SkyForge.Building;
using SkyForge.Parts;
using UnityEngine;

// Note: the namespace is "VehiclePhysics", not "Physics". A namespace called SkyForge.Physics would
// hide Unity's Physics class (Physics.Raycast...) everywhere else inside SkyForge.
namespace SkyForge.VehiclePhysics
{
    /// <summary>
    /// Finds which parts are welded together. Two parts are welded when they touch face to face
    /// (edges or corners touching is not enough). Each group becomes one rigid body in Drive mode,
    /// so a part floating on its own simply falls off.
    /// Pure data, no GameObjects, so it is easy to unit test.
    /// </summary>
    public static class PartConnectivity
    {
        private static readonly Vector3Int[] FaceDirections =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down,
            new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        /// <summary>
        /// Splits the build into connected groups. Parts inside a group are sorted by id, and groups are
        /// sorted by their lowest id, so the result is the same every time (important for multiplayer later).
        /// </summary>
        public static List<List<PlacedPart>> FindGroups(BuildModel model)
        {
            var groups = new List<List<PlacedPart>>();
            var visited = new HashSet<int>();
            var queue = new Queue<PlacedPart>();
            var cells = new List<Vector3Int>();

            foreach (PlacedPart start in model.Parts.OrderBy(p => p.Id))
            {
                if (!visited.Add(start.Id)) continue;

                // Breadth-first search: keep adding neighbours of parts already in the group.
                var group = new List<PlacedPart>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    PlacedPart part = queue.Dequeue();
                    group.Add(part);

                    model.Catalog.TryGet(part.PartId, out PartDefinition definition);
                    BuildModel.GetCells(definition, part.Cell, part.Rotation, cells);
                    foreach (Vector3Int cell in cells)
                    {
                        foreach (Vector3Int direction in FaceDirections)
                        {
                            if (model.TryGetPartAt(cell + direction, out PlacedPart neighbour) && visited.Add(neighbour.Id))
                            {
                                queue.Enqueue(neighbour);
                            }
                        }
                    }
                }

                group.Sort((a, b) => a.Id.CompareTo(b.Id));
                groups.Add(group);
            }
            return groups;
        }
    }
}
