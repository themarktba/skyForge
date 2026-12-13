using UnityEngine;

namespace SkyForge.Missions
{
    /// <summary>
    /// Builds an <see cref="ObstacleCourseLayout"/> in the world from plain boxes and spike cones:
    /// the raised road (so the gap has a drop), low side walls, the ramp, the spikes, and the start and
    /// finish lines with an arch. Removed again when the mission ends.
    /// </summary>
    public class ObstacleCourse : MonoBehaviour
    {
        private const float WallHeight = 0.6f;
        private const float WallThickness = 0.4f;

        /// <summary>The materials to use (any of them may be null: a plain colour is made instead).</summary>
        public struct Look
        {
            public Material Road, Wall, Spike, Finish;
        }

        private static Mesh spikeMesh;

        public ObstacleCourseLayout Layout { get; private set; }

        public static ObstacleCourse Create(Transform parent, ObstacleCourseLayout layout, Look look)
        {
            var root = new GameObject("Obstacle Course");
            root.transform.SetParent(parent, false);
            var course = root.AddComponent<ObstacleCourse>();
            course.Build(layout, look);
            return course;
        }

        private void Build(ObstacleCourseLayout layout, Look look)
        {
            Layout = layout;
            Material road = look.Road != null ? look.Road : Plain(new Color(0.55f, 0.55f, 0.58f));
            Material wall = look.Wall != null ? look.Wall : Plain(new Color(0.85f, 0.8f, 0.7f));
            Material spike = look.Spike != null ? look.Spike : Plain(new Color(0.8f, 0.15f, 0.12f));
            Material finish = look.Finish != null ? look.Finish : Plain(new Color(1f, 0.8f, 0.2f));
            float halfWidth = layout.Width * 0.5f;
            float h = layout.DeckHeight;

            // Road pieces, standing on the ground, with a low wall along each side.
            foreach (ObstacleCourseLayout.Deck deck in layout.Decks)
            {
                float length = deck.EndZ - deck.StartZ;
                float middle = (deck.StartZ + deck.EndZ) * 0.5f;
                Box("Road", road, layout.ToWorld(new Vector3(0f, -h * 0.5f, middle)), new Vector3(layout.Width, h, length));
                foreach (float side in new[] { -1f, 1f })
                {
                    Box("Wall", wall, layout.ToWorld(new Vector3(side * (halfWidth + WallThickness * 0.5f), WallHeight * 0.5f - 0.1f, middle)),
                        new Vector3(WallThickness, WallHeight + 0.2f, length));
                }
            }

            // End walls: across the very start and the very end of the road, so nobody rolls off.
            if (layout.Decks.Count > 0)
            {
                float first = layout.Decks[0].StartZ, last = layout.Decks[layout.Decks.Count - 1].EndZ;
                foreach (float z in new[] { first, last })
                {
                    Box("End wall", wall, layout.ToWorld(new Vector3(0f, WallHeight * 0.5f - 0.1f, z)),
                        new Vector3(layout.Width + WallThickness * 2f, WallHeight + 0.2f, WallThickness));
                }
            }

            // Ramps: a tilted slab whose top goes from the road up to the ramp height.
            foreach (ObstacleCourseLayout.Ramp ramp in layout.Ramps)
            {
                float run = ramp.EndZ - ramp.StartZ;
                float slope = Mathf.Atan2(ramp.Height, run);
                const float thickness = 0.5f;
                Quaternion tilt = Quaternion.Euler(-slope * Mathf.Rad2Deg, 0f, 0f);
                Vector3 topMiddle = new Vector3(0f, ramp.Height * 0.5f, (ramp.StartZ + ramp.EndZ) * 0.5f);
                Vector3 centre = topMiddle - tilt * Vector3.up * (thickness * 0.5f);
                GameObject slab = Box("Ramp", wall, layout.ToWorld(centre), new Vector3(ramp.Width, thickness, Mathf.Sqrt(run * run + ramp.Height * ramp.Height)));
                slab.transform.rotation = tilt;
            }

            // Spikes: a cone to look at, with a box inside so cars bump into it.
            foreach (Vector3 point in layout.Spikes)
            {
                var spikeObject = new GameObject("Spike");
                spikeObject.transform.SetParent(transform, false);
                spikeObject.transform.position = layout.ToWorld(point);
                spikeObject.AddComponent<MeshFilter>().sharedMesh = SpikeMesh();
                spikeObject.AddComponent<MeshRenderer>().sharedMaterial = spike;
                var box = spikeObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, ObstacleCourseLayout.SpikeHeight * 0.4f, 0f);
                box.size = new Vector3(0.45f, ObstacleCourseLayout.SpikeHeight * 0.8f, 0.45f);
            }

            // Start and finish lines (flat, no collider) and the finish arch.
            Line("Start line", wall, layout, layout.Start.z + 2f);
            Line("Finish line", finish, layout, layout.FinishZ);
            foreach (float side in new[] { -1f, 1f })
            {
                Box("Finish post", finish, layout.ToWorld(new Vector3(side * (halfWidth + 0.8f), 2.5f, layout.FinishZ)), new Vector3(0.5f, 5f, 0.5f));
            }
            Box("Finish arch", finish, layout.ToWorld(new Vector3(0f, 5.2f, layout.FinishZ)), new Vector3(layout.Width + 2.1f, 0.6f, 0.5f));
        }

        private void Line(string name, Material material, ObstacleCourseLayout layout, float z)
        {
            GameObject line = Box(name, material, layout.ToWorld(new Vector3(0f, 0.01f, z)), new Vector3(layout.Width, 0.02f, 0.6f));
            Destroy(line.GetComponent<Collider>());
        }

        private GameObject Box(string name, Material material, Vector3 position, Vector3 size)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(transform, false);
            box.transform.position = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            return box;
        }

        private static Material Plain(Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            return material;
        }

        /// <summary>An 8-sided cone, base on y = 0, point at the spike height. Made once and shared.</summary>
        private static Mesh SpikeMesh()
        {
            if (spikeMesh != null) return spikeMesh;
            const int sides = 8;
            float radius = ObstacleCourseLayout.SpikeWidth * 0.5f;
            var tip = new Vector3(0f, ObstacleCourseLayout.SpikeHeight, 0f);
            var vertices = new Vector3[sides * 3];
            var triangles = new int[sides * 3];
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                // Each side has its own three corners, so the edges look sharp.
                vertices[i * 3] = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                vertices[i * 3 + 1] = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                vertices[i * 3 + 2] = tip;
                triangles[i * 3] = i * 3;
                triangles[i * 3 + 1] = i * 3 + 1;
                triangles[i * 3 + 2] = i * 3 + 2;
            }
            spikeMesh = new Mesh { name = "Spike", vertices = vertices, triangles = triangles };
            spikeMesh.RecalculateNormals();
            spikeMesh.RecalculateBounds();
            return spikeMesh;
        }
    }
}
