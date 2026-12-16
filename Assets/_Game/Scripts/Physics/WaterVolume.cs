using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.VehiclePhysics
{
    /// <summary>
    /// A box of water: everything inside its X/Z area and below <see cref="SurfaceHeight"/> is wet.
    /// Floating parts ask <see cref="TryGetSurface"/> where the water surface is.
    /// It has no collider: things sink into it, and buoyancy pushes them back up.
    /// </summary>
    public class WaterVolume : MonoBehaviour
    {
        [Tooltip("Size of the water area on X and Z, centred on this object.")]
        [SerializeField] private Vector2 size = new Vector2(100f, 100f);
        [Tooltip("How deep the water is below its surface (this object's height).")]
        [SerializeField] private float depth = 10f;

        private static readonly List<WaterVolume> Active = new List<WaterVolume>();

        public float SurfaceHeight => transform.position.y;

        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);

        public bool Contains(Vector3 point)
        {
            Vector3 centre = transform.position;
            return Mathf.Abs(point.x - centre.x) <= size.x * 0.5f &&
                   Mathf.Abs(point.z - centre.z) <= size.y * 0.5f &&
                   point.y >= centre.y - depth;
        }

        /// <summary>Finds the water surface above (or around) a point. False if the point isn't over any water.</summary>
        public static bool TryGetSurface(Vector3 point, out float surfaceHeight)
        {
            foreach (WaterVolume water in Active)
            {
                if (water.Contains(point))
                {
                    surfaceHeight = water.SurfaceHeight;
                    return true;
                }
            }
            surfaceHeight = 0f;
            return false;
        }

        /// <summary>
        /// How much of a 1 m tall part is under water: 0 = dry, 1 = fully under.
        /// <paramref name="centreY"/> is the part's middle; it reaches 0.5 m above and below.
        /// </summary>
        public static float SubmergedFraction(float centreY, float surfaceHeight)
        {
            return Mathf.Clamp01(surfaceHeight - (centreY - 0.5f));
        }

        /// <summary>Called by the scene builder.</summary>
        public void Configure(Vector2 newSize, float newDepth)
        {
            size = newSize;
            depth = newDepth;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.5f, 1f, 0.6f);
            Vector3 centre = transform.position + Vector3.down * depth * 0.5f;
            Gizmos.DrawWireCube(centre, new Vector3(size.x, depth, size.y));
        }
    }
}
