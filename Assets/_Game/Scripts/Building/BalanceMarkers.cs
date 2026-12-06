using System;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// Build mode helpers: shows where the build's weight and lift act.
    ///   - Yellow ball, arrow down: centre of mass (the balance point, where gravity pulls).
    ///   - Blue ball, arrow up: centre of lift (where the wings and flaps push up). Only when there are some.
    /// Both stay visible through parts (faintly when hidden). They live on the Build object,
    /// so they disappear in Drive mode together with the build.
    /// </summary>
    public class BalanceMarkers : MonoBehaviour
    {
        [SerializeField] private Material massMaterial;
        [SerializeField] private Material liftMaterial;

        private const float BallSize = 0.55f;
        private const float ArrowLength = 1.6f;

        private BuildModel model;
        private Transform massMarker, liftMarker;
        private bool dirty;

        /// <summary>The latest numbers (for the HUD).</summary>
        public BalanceInfo Info { get; private set; }
        /// <summary>Raised after <see cref="Info"/> changes.</summary>
        public event Action Changed;

        public void Bind(BuildModel newModel)
        {
            Unbind();
            model = newModel;
            model.PartAdded += MarkDirty;
            model.PartRemoved += MarkDirty;
            model.PartChanged += MarkDirty;
            if (massMarker == null) massMarker = CreateMarker("Centre of mass", massMaterial, pointsUp: false);
            if (liftMarker == null) liftMarker = CreateMarker("Centre of lift", liftMaterial, pointsUp: true);
            dirty = true;
        }

        private void OnDestroy() => Unbind();

        private void Unbind()
        {
            if (model == null) return;
            model.PartAdded -= MarkDirty;
            model.PartRemoved -= MarkDirty;
            model.PartChanged -= MarkDirty;
            model = null;
        }

        private void MarkDirty(PlacedPart _) => dirty = true;

        // Recalculated at most once per frame, however many parts changed (e.g. loading a build).
        private void LateUpdate()
        {
            if (!dirty || model == null) return;
            dirty = false;

            Info = BalanceInfo.Compute(model.Parts, model.Catalog);
            massMarker.gameObject.SetActive(Info.HasParts);
            liftMarker.gameObject.SetActive(Info.HasLift);
            if (Info.HasParts) massMarker.position = Info.CentreOfMass;
            if (Info.HasLift) liftMarker.position = Info.CentreOfLift;
            Changed?.Invoke();
        }

        // ---------- Visuals ----------

        /// <summary>A ball with an arrow: down for weight, up for lift.</summary>
        private Transform CreateMarker(string markerName, Material material, bool pointsUp)
        {
            var root = new GameObject(markerName).transform;
            root.SetParent(transform, false);

            AddPiece(PrimitiveType.Sphere, root, material, Vector3.zero, Vector3.one * BallSize);

            float direction = pointsUp ? 1f : -1f;
            float shaftLength = ArrowLength - 0.35f;
            // Unity's cylinder is 2 units tall, so a Y scale of half the length gives the right size.
            AddPiece(PrimitiveType.Cylinder, root, material,
                Vector3.up * direction * (BallSize / 2f + shaftLength / 2f), new Vector3(0.14f, shaftLength / 2f, 0.14f));

            var head = new GameObject("Head");
            head.transform.SetParent(root, false);
            head.transform.localPosition = Vector3.up * direction * (BallSize / 2f + shaftLength);
            head.transform.localRotation = pointsUp ? Quaternion.identity : Quaternion.Euler(180f, 0f, 0f);
            head.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
            head.AddComponent<MeshRenderer>().sharedMaterial = material;
            return root;
        }

        private static void AddPiece(PrimitiveType type, Transform parent, Material material, Vector3 position, Vector3 scale)
        {
            GameObject piece = GameObject.CreatePrimitive(type);
            // No collider: the markers must never get in the way of placing or picking parts.
            Destroy(piece.GetComponent<Collider>());
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = position;
            piece.transform.localScale = scale;
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static Mesh cone;

        /// <summary>An arrow head: a cone 0.35 tall pointing up from its base at y = 0.</summary>
        private static Mesh ConeMesh()
        {
            if (cone != null) return cone;
            const int sides = 16;
            const float radius = 0.2f, height = 0.35f;
            // Vertices: a ring for the sides, a second ring for the base (so it gets its own flat normals),
            // then the base centre and the tip.
            var vertices = new Vector3[sides * 2 + 2];
            int centre = sides * 2, tip = sides * 2 + 1;
            vertices[centre] = Vector3.zero;
            vertices[tip] = Vector3.up * height;
            var triangles = new int[sides * 6];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                var rim = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                vertices[i] = rim;
                vertices[sides + i] = rim;
                int next = (i + 1) % sides;
                // Clockwise as seen from outside (Unity only draws that side).
                triangles[i * 6 + 0] = i;
                triangles[i * 6 + 1] = tip;
                triangles[i * 6 + 2] = next;
                triangles[i * 6 + 3] = sides + i;
                triangles[i * 6 + 4] = sides + next;
                triangles[i * 6 + 5] = centre;
            }

            cone = new Mesh { name = "Arrow Head", vertices = vertices, triangles = triangles };
            cone.RecalculateNormals();
            cone.RecalculateBounds();
            return cone;
        }
    }
}
