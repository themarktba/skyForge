using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// Converts between world positions and grid cells.
    /// Cell (0,0,0) spans world (0,0,0) to (1,1,1); its centre is (0.5, 0.5, 0.5).
    /// So the ground (y = 0) is the bottom of the y = 0 layer of cells.
    /// </summary>
    public static class BuildGrid
    {
        public const float CellSize = 1f;

        public static Vector3 CellToWorld(Vector3Int cell)
        {
            return ((Vector3)cell + Vector3.one * 0.5f) * CellSize;
        }

        public static Vector3Int WorldToCell(Vector3 world)
        {
            return Vector3Int.FloorToInt(world / CellSize);
        }

        /// <summary>
        /// Snaps a surface normal to the closest grid direction (±X, ±Y or ±Z).
        /// Ties (e.g. a 45° wedge slope) prefer Y, then X, then Z, so you build "on top" of slopes.
        /// </summary>
        public static Vector3Int SnapToAxis(Vector3 direction)
        {
            const float tieTolerance = 0.01f;
            float ax = Mathf.Abs(direction.x), ay = Mathf.Abs(direction.y), az = Mathf.Abs(direction.z);

            if (ay + tieTolerance >= ax && ay + tieTolerance >= az)
                return new Vector3Int(0, direction.y >= 0f ? 1 : -1, 0);
            if (ax + tieTolerance >= az)
                return new Vector3Int(direction.x >= 0f ? 1 : -1, 0, 0);
            return new Vector3Int(0, 0, direction.z >= 0f ? 1 : -1);
        }
    }
}
