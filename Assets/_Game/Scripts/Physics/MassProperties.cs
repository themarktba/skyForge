using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Parts;
using UnityEngine;

namespace SkyForge.VehiclePhysics
{
    /// <summary>Total mass and balance point (centre of mass) of a group of parts.</summary>
    public readonly struct MassProperties
    {
        public readonly float Mass;
        /// <summary>World position (in build space) of the centre of mass.</summary>
        public readonly Vector3 CenterOfMass;

        public MassProperties(float mass, Vector3 centerOfMass)
        {
            Mass = mass;
            CenterOfMass = centerOfMass;
        }

        /// <summary>
        /// Weighted average of every part's centre: heavy parts pull the balance point towards them.
        /// Unity would otherwise assume every collider has the same density, which is wrong for us.
        /// </summary>
        public static MassProperties Compute(IEnumerable<PlacedPart> parts, PartCatalog catalog)
        {
            float totalMass = 0f;
            Vector3 weighted = Vector3.zero;
            var cells = new List<Vector3Int>();

            foreach (PlacedPart part in parts)
            {
                if (!catalog.TryGet(part.PartId, out PartDefinition definition) || RopeData.IsRope(definition)) continue;
                float partMass = PartMass(definition, part);
                totalMass += partMass;
                weighted += PartCenter(definition, part, cells) * partMass;
            }

            return totalMass > 0f
                ? new MassProperties(totalMass, weighted / totalMass)
                : new MassProperties(0f, Vector3.zero);
        }

        /// <summary>
        /// A part's mass in kg: its "weight" setting if it has one (the Heavy block), otherwise the part's own mass.
        /// </summary>
        public static float PartMass(PartDefinition definition, PlacedPart part)
        {
            return definition.FindSetting("weight") != null ? part.Config.GetFloat(definition, "weight") : definition.Mass;
        }

        /// <summary>The middle of all the cells a part fills (for a 1x1x1 part, just its cell centre).</summary>
        public static Vector3 PartCenter(PartDefinition definition, PlacedPart part, List<Vector3Int> buffer)
        {
            BuildModel.GetCells(definition, part.Cell, part.Rotation, buffer);
            Vector3 sum = Vector3.zero;
            foreach (Vector3Int cell in buffer) sum += BuildGrid.CellToWorld(cell);
            return sum / buffer.Count;
        }
    }
}
