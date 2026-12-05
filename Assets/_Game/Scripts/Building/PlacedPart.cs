using System;
using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// One part in a build: plain data, no GameObject. This is what gets saved,
    /// sent over the network and stored in undo history.
    /// </summary>
    [Serializable]
    public struct PlacedPart
    {
        /// <summary>Unique within this build. Assigned by <see cref="BuildModel.AllocateId"/>.</summary>
        public int Id;
        /// <summary>Which <see cref="Parts.PartDefinition"/> this is.</summary>
        public string PartId;
        /// <summary>The part's first (pivot) cell.</summary>
        public Vector3Int Cell;
        /// <summary>Index into <see cref="PartRotations"/>.</summary>
        public byte Rotation;
        public Color32 Color;

        public PlacedPart(int id, string partId, Vector3Int cell, byte rotation, Color32 color)
        {
            Id = id;
            PartId = partId;
            Cell = cell;
            Rotation = rotation;
            Color = color;
        }

        public PlacedPart WithColor(Color32 color)
        {
            PlacedPart copy = this;
            copy.Color = color;
            return copy;
        }
    }
}
