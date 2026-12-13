using System.Collections.Generic;
using System.Linq;
using SkyForge.Building;
using SkyForge.Parts;
using UnityEngine;

// Note: the namespace is "VehiclePhysics", not "Physics". A namespace called SkyForge.Physics would
// hide Unity's Physics class (Physics.Raycast...) everywhere else inside SkyForge.
namespace SkyForge.VehiclePhysics
{
    /// <summary>A joint part (hinge, motor, disconnector, piston, spring) that connects two welded groups.</summary>
    public readonly struct JointLink
    {
        public readonly PlacedPart Joint;
        /// <summary>The group the hinge/motor itself belongs to.</summary>
        public readonly int BaseGroup;
        /// <summary>The group sitting on its top face, which swings or spins.</summary>
        public readonly int AttachedGroup;

        public JointLink(PlacedPart joint, int baseGroup, int attachedGroup)
        {
            Joint = joint;
            BaseGroup = baseGroup;
            AttachedGroup = attachedGroup;
        }
    }

    /// <summary>Result of welding a build: the rigid groups, and the joints between them.</summary>
    public sealed class WeldResult
    {
        public readonly List<List<PlacedPart>> Groups = new List<List<PlacedPart>>();
        public readonly List<JointLink> Joints = new List<JointLink>();
        /// <summary>Part id -> index into <see cref="Groups"/>.</summary>
        public readonly Dictionary<int, int> GroupOf = new Dictionary<int, int>();
    }

    /// <summary>
    /// Finds which parts are welded together. Two parts are welded when they touch face to face
    /// (edges or corners touching is not enough). Each group becomes one rigid body in Drive mode,
    /// so a part floating on its own simply falls off.
    ///
    /// Joint parts are the exception (hinges, motors, disconnectors, pistons, springs): they do NOT weld
    /// through their top face. Whatever sits on top becomes a separate group, joined to the joint part's
    /// group by a <see cref="JointLink"/>.
    /// (If the two sides are also welded some other way, the joint is locked and does nothing.)
    ///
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
        public static List<List<PlacedPart>> FindGroups(BuildModel model) => Weld(model).Groups;

        /// <summary>True for parts whose top face is a moving joint.</summary>
        public static bool IsJoint(PartDefinition definition)
        {
            if (definition == null) return false;
            switch (definition.Function)
            {
                case PartFunction.Hinge:
                case PartFunction.Motor:
                case PartFunction.Disconnector:
                case PartFunction.Piston:
                case PartFunction.Spring:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The grid direction a part's top face (+Y) points to after rotation.</summary>
        public static Vector3Int TopDirection(PlacedPart part)
        {
            return Vector3Int.RoundToInt(PartRotations.ToQuaternion(part.Rotation) * Vector3.up);
        }

        /// <summary>Groups plus the joints between them.</summary>
        public static WeldResult Weld(BuildModel model)
        {
            var result = new WeldResult();
            var groups = result.Groups;
            var visited = new HashSet<int>();
            var queue = new Queue<PlacedPart>();
            var cells = new List<Vector3Int>();

            foreach (PlacedPart start in model.Parts.OrderBy(p => p.Id))
            {
                // Ropes aren't solid: they belong to no group (VehicleSpawner ties the groups together with them).
                model.Catalog.TryGet(start.PartId, out PartDefinition startDefinition);
                if (RopeData.IsRope(startDefinition)) continue;
                if (!visited.Add(start.Id)) continue;

                // Breadth-first search: keep adding neighbours of parts already in the group.
                var group = new List<PlacedPart>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    PlacedPart part = queue.Dequeue();
                    group.Add(part);

                    model.Catalog.TryGet(part.PartId, out PartDefinition definition);
                    bool partIsJoint = IsJoint(definition);
                    BuildModel.GetCells(definition, part.Cell, part.Rotation, cells);
                    foreach (Vector3Int cell in cells)
                    {
                        foreach (Vector3Int direction in FaceDirections)
                        {
                            if (!model.TryGetPartAt(cell + direction, out PlacedPart neighbour) || neighbour.Id == part.Id) continue;
                            if (partIsJoint && direction == TopDirection(part)) continue; // our top face moves

                            model.Catalog.TryGet(neighbour.PartId, out PartDefinition neighbourDefinition);
                            if (IsJoint(neighbourDefinition) && -direction == TopDirection(neighbour)) continue; // its top face moves

                            if (visited.Add(neighbour.Id)) queue.Enqueue(neighbour);
                        }
                    }
                }

                group.Sort((a, b) => a.Id.CompareTo(b.Id));
                foreach (PlacedPart member in group) result.GroupOf[member.Id] = groups.Count;
                groups.Add(group);
            }

            // Joints: link each joint part's group to whatever group sits on its top face.
            foreach (PlacedPart part in model.Parts.OrderBy(p => p.Id))
            {
                model.Catalog.TryGet(part.PartId, out PartDefinition definition);
                if (!IsJoint(definition)) continue;
                if (!model.TryGetPartAt(part.Cell + TopDirection(part), out PlacedPart attached)) continue;

                int baseGroup = result.GroupOf[part.Id];
                int attachedGroup = result.GroupOf[attached.Id];
                if (baseGroup != attachedGroup) result.Joints.Add(new JointLink(part, baseGroup, attachedGroup));
            }
            return result;
        }
    }
}
