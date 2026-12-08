using System.Collections.Generic;
using SkyForge.Parts;
using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// Shows a <see cref="BuildModel"/> in the world: spawns, recolours and destroys part GameObjects
    /// whenever the model changes. The model is the truth; this just follows it.
    /// </summary>
    public class BuildView : MonoBehaviour
    {
        [SerializeField] private PartCatalog catalog;

        private readonly Dictionary<int, GameObject> spawned = new Dictionary<int, GameObject>();
        private BuildModel model;

        public void Bind(BuildModel newModel)
        {
            Unbind();
            model = newModel;
            model.PartAdded += OnPartAdded;
            model.PartRemoved += OnPartRemoved;
            model.PartChanged += OnPartChanged;
            foreach (PlacedPart part in model.Parts) OnPartAdded(part);
            GetComponent<BalanceMarkers>()?.Bind(model); // centre of mass / lift markers, if present
        }

        /// <summary>Finds which part a collider belongs to (e.g. from a raycast hit).</summary>
        public static bool TryGetPartId(Collider collider, out int partId)
        {
            PartInstance instance = collider != null ? collider.GetComponentInParent<PartInstance>() : null;
            partId = instance != null ? instance.PartId : 0;
            return instance != null;
        }

        public static Vector3 PartWorldPosition(PlacedPart part) => BuildGrid.CellToWorld(part.Cell);
        public static Quaternion PartWorldRotation(PlacedPart part) => PartRotations.ToQuaternion(part.Rotation);

        private void OnDestroy() => Unbind();

        private void Unbind()
        {
            if (model == null) return;
            model.PartAdded -= OnPartAdded;
            model.PartRemoved -= OnPartRemoved;
            model.PartChanged -= OnPartChanged;
            foreach (GameObject go in spawned.Values)
            {
                if (go != null) Destroy(go);
            }
            spawned.Clear();
            model = null;
        }

        private void OnPartAdded(PlacedPart part)
        {
            if (!catalog.TryGet(part.PartId, out PartDefinition definition) || definition.Prefab == null)
            {
                Debug.LogError($"BuildView: no prefab for part '{part.PartId}'.", this);
                return;
            }

            bool isRope = RopeData.IsRope(definition);
            GameObject go = isRope
                ? Instantiate(definition.Prefab, Vector3.zero, Quaternion.identity, transform)
                : Instantiate(definition.Prefab, PartWorldPosition(part), PartWorldRotation(part), transform);
            go.name = $"{definition.DisplayName} #{part.Id}";
            if (isRope && RopeData.TryGetEnds(part, out RopeEnd a, out RopeEnd b))
                go.GetComponent<RopeVisual>()?.SetEnds(a.Anchor, b.Anchor);
            go.AddComponent<PartInstance>().Init(part.Id, part.PartId);
            PartColorizer.Apply(go, part.Color);
            spawned[part.Id] = go;
        }

        private void OnPartRemoved(PlacedPart part)
        {
            if (spawned.TryGetValue(part.Id, out GameObject go))
            {
                // Disable first: Destroy() only happens at the end of the frame, and we don't
                // want raycasts later this frame to still hit the deleted part.
                go.SetActive(false);
                Destroy(go);
                spawned.Remove(part.Id);
            }
        }

        private void OnPartChanged(PlacedPart part)
        {
            if (spawned.TryGetValue(part.Id, out GameObject go)) PartColorizer.Apply(go, part.Color);
        }
    }
}
