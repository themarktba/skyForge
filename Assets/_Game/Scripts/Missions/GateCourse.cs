using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Missions
{
    /// <summary>
    /// Builds a <see cref="GateCourseLayout"/> in the world:
    ///   Air:   a runway with a centre line, and a ring for every gate (no colliders: brushing a ring is fine).
    ///   Water: a dock to start from, and a red and a green buoy for every gate (solid: you bump into them).
    /// The next gate is lit up yellow; gates you went through are hidden (rings) or go dark (buoy tops).
    /// </summary>
    public class GateCourse : MissionCourse
    {
        private const float RingThickness = 0.35f;
        private const float TopSize = 0.7f; // the ball on top of a buoy

        private static Mesh ringMesh;

        // For each gate: the things that light up when it is next (a ring, or the two buoy tops).
        private readonly List<Renderer[]> gateMarks = new List<Renderer[]>();
        private Material nextMaterial, laterMaterial, doneMaterial;
        private int shownNext = -1;

        public static GateCourse Create(Transform parent, GateCourseLayout layout, CourseLook look)
        {
            var root = new GameObject(layout.Type == GateCourseLayout.Kind.Air ? "Hoop Course" : "Buoy Course");
            root.transform.SetParent(parent, false);
            var course = root.AddComponent<GateCourse>();
            course.Build(layout, look);
            return course;
        }

        private void Build(GateCourseLayout layout, CourseLook look)
        {
            Layout = layout;
            nextMaterial = OrPlain(look.Finish, new Color(1f, 0.8f, 0.2f));
            laterMaterial = Plain(new Color(0.95f, 0.95f, 0.95f));
            doneMaterial = Plain(new Color(0.35f, 0.38f, 0.4f));
            Material road = OrPlain(look.Road, new Color(0.46f, 0.47f, 0.5f));
            Material wall = OrPlain(look.Wall, new Color(0.85f, 0.8f, 0.7f));

            if (layout.Type == GateCourseLayout.Kind.Air) BuildAir(layout, road);
            else BuildWater(layout, wall, OrPlain(look.Spike, new Color(0.8f, 0.15f, 0.12f)));
            ShowProgress(new MissionRun());
        }

        private void BuildAir(GateCourseLayout layout, Material road)
        {
            // The runway: a flat strip on the ground (the ground itself is what you roll on).
            Rect runway = layout.Runway;
            var middle = new Vector3(runway.center.x, 0.02f, runway.center.y);
            Box("Runway", road, middle, new Vector3(runway.width, 0.04f, runway.height), solid: false);
            for (float z = runway.yMin + 10f; z < runway.yMax - 5f; z += 20f)
            {
                Box("Centre line", laterMaterial, new Vector3(runway.center.x, 0.05f, z), new Vector3(0.6f, 0.02f, 8f), solid: false);
            }
            Box("Start line", nextMaterial, new Vector3(runway.center.x, 0.05f, layout.Start.z + 3f), new Vector3(runway.width, 0.02f, 0.6f), solid: false);

            foreach (GateCourseLayout.Gate gate in layout.Gates)
            {
                var ring = new GameObject("Ring");
                ring.transform.SetParent(transform, false);
                ring.transform.SetPositionAndRotation(gate.Centre, Quaternion.LookRotation(gate.Forward));
                ring.AddComponent<MeshFilter>().sharedMesh = RingMesh();
                gateMarks.Add(new Renderer[] { ring.AddComponent<MeshRenderer>() });
            }
        }

        private void BuildWater(GateCourseLayout layout, Material wall, Material red)
        {
            // The dock: a wooden-looking platform against the south wall, with two posts.
            Rect dock = layout.Dock;
            float top = 0.1f;
            Box("Dock", wall, new Vector3(dock.center.x, top - 0.2f, dock.center.y), new Vector3(dock.width, 0.4f, dock.height));
            foreach (float side in new[] { -1f, 1f })
            {
                Box("Dock post", wall, new Vector3(dock.center.x + side * (dock.width * 0.5f - 0.3f), -2f, dock.yMax - 0.3f), new Vector3(0.4f, 4.4f, 0.4f));
            }

            Material green = Plain(new Color(0.15f, 0.65f, 0.25f));
            float height = GateCourseLayout.BuoyAbove + GateCourseLayout.BuoyBelow;
            for (int i = 0; i < layout.Gates.Count; i++)
            {
                var tops = new Renderer[2];
                for (int side = 0; side < 2; side++)
                {
                    Vector3 foot = layout.Buoys[i * 2 + side]; // left (red), then right (green)
                    GameObject buoy = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    buoy.name = side == 0 ? "Buoy (red)" : "Buoy (green)";
                    buoy.transform.SetParent(transform, false);
                    buoy.transform.position = foot + Vector3.up * (GateCourseLayout.BuoyAbove - height * 0.5f);
                    buoy.transform.localScale = new Vector3(GateCourseLayout.BuoyRadius * 2f, height * 0.5f, GateCourseLayout.BuoyRadius * 2f);
                    buoy.GetComponent<MeshRenderer>().sharedMaterial = side == 0 ? red : green;

                    GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    ball.name = "Buoy top";
                    Destroy(ball.GetComponent<Collider>());
                    ball.transform.SetParent(transform, false);
                    ball.transform.position = foot + Vector3.up * (GateCourseLayout.BuoyAbove + TopSize * 0.4f);
                    ball.transform.localScale = Vector3.one * TopSize;
                    tops[side] = ball.GetComponent<MeshRenderer>();
                }
                gateMarks.Add(tops);
            }
        }

        /// <summary>Lights up the next gate; gates already passed are hidden (rings) or dark (buoy tops).</summary>
        public override void ShowProgress(MissionRun run)
        {
            if (run.NextGate == shownNext) return;
            shownNext = run.NextGate;
            bool air = ((GateCourseLayout)Layout).Type == GateCourseLayout.Kind.Air;
            for (int i = 0; i < gateMarks.Count; i++)
            {
                foreach (Renderer mark in gateMarks[i])
                {
                    bool done = i < run.NextGate;
                    mark.enabled = !(air && done);
                    mark.sharedMaterial = done ? doneMaterial : i == run.NextGate ? nextMaterial : laterMaterial;
                }
            }
        }

        /// <summary>A ring (a torus) of <see cref="GateCourseLayout.RingRadius"/>, facing +Z. Made once and shared.</summary>
        private static Mesh RingMesh()
        {
            if (ringMesh != null) return ringMesh;
            const int around = 40, tube = 8;
            float radius = GateCourseLayout.RingRadius;
            var vertices = new Vector3[(around + 1) * (tube + 1)];
            var triangles = new int[around * tube * 6];
            for (int i = 0; i <= around; i++)
            {
                float a = i * Mathf.PI * 2f / around;
                var outward = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int j = 0; j <= tube; j++)
                {
                    float b = j * Mathf.PI * 2f / tube;
                    vertices[i * (tube + 1) + j] = outward * (radius + Mathf.Cos(b) * RingThickness) + Vector3.forward * (Mathf.Sin(b) * RingThickness);
                }
            }
            int t = 0;
            for (int i = 0; i < around; i++)
            {
                for (int j = 0; j < tube; j++)
                {
                    int a = i * (tube + 1) + j, b = a + tube + 1;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = a + 1;
                    triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b + 1;
                }
            }
            ringMesh = new Mesh { name = "Ring", vertices = vertices, triangles = triangles };
            ringMesh.RecalculateNormals();
            ringMesh.RecalculateBounds();
            return ringMesh;
        }
    }
}
