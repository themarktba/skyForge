using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// Marks the area players can build in. Place this object on the ground;
    /// the zone is centred on it horizontally and starts at its height.
    /// </summary>
    public class BuildZone : MonoBehaviour
    {
        [Tooltip("Zone size in cells (X = width, Y = height, Z = depth).")]
        [SerializeField] private Vector3Int sizeInCells = new Vector3Int(32, 32, 32);

        [Tooltip("Part limit on PC / consoles.")]
        [SerializeField] private int maxPartsDesktop = 500;
        [Tooltip("Part limit on phones and tablets.")]
        [SerializeField] private int maxPartsMobile = 250;

        public Vector3Int SizeInCells => sizeInCells;

        public BoundsInt Cells
        {
            get
            {
                Vector3Int centre = BuildGrid.WorldToCell(transform.position);
                var min = new Vector3Int(centre.x - sizeInCells.x / 2, centre.y, centre.z - sizeInCells.z / 2);
                return new BoundsInt(min, sizeInCells);
            }
        }

        public int MaxParts => Application.isMobilePlatform ? maxPartsMobile : maxPartsDesktop;

        public BuildRules CreateRules() => new BuildRules(Cells, MaxParts);

        private void OnValidate()
        {
            sizeInCells = Vector3Int.Max(sizeInCells, Vector3Int.one);
        }

        // Draws the zone's outline in the Scene view.
        private void OnDrawGizmos()
        {
            BoundsInt cells = Cells;
            Vector3 min = (Vector3)cells.min * BuildGrid.CellSize;
            Vector3 size = (Vector3)cells.size * BuildGrid.CellSize;
            Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.8f);
            Gizmos.DrawWireCube(min + size * 0.5f, size);
        }
    }
}
