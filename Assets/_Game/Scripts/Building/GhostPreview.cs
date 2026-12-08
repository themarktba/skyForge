using SkyForge.Parts;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkyForge.Building
{
    /// <summary>
    /// The see-through preview of a part: green where it can be placed, red where it can't,
    /// and used as a highlight for the Delete/Paint tools.
    /// </summary>
    public class GhostPreview : MonoBehaviour
    {
        [Tooltip("A transparent material (M_Ghost). Its colour is set per frame.")]
        [SerializeField] private Material ghostMaterial;

        private GameObject ghost;
        private PartDefinition ghostDefinition;

        public void Show(PartDefinition definition, Vector3 position, Quaternion rotation, Color color, float scale = 1f)
        {
            if (definition != ghostDefinition || ghost == null) Rebuild(definition);
            if (ghost == null) return;

            ghost.transform.SetPositionAndRotation(position, rotation);
            ghost.transform.localScale = Vector3.one * scale;
            PartColorizer.Apply(ghost, color, includeUnpainted: true);
            if (!ghost.activeSelf) ghost.SetActive(true);
        }

        /// <summary>The rope ghost: the cord stretched from <paramref name="a"/> to <paramref name="b"/>.</summary>
        public void ShowRope(PartDefinition rope, Vector3 a, Vector3 b, Color color, float thickness = 1f)
        {
            Show(rope, Vector3.zero, Quaternion.identity, color);
            if (ghost == null) return;
            var visual = ghost.GetComponent<RopeVisual>();
            if (visual != null) visual.SetEnds(a, b, thickness);
        }

        public void Hide()
        {
            if (ghost != null && ghost.activeSelf) ghost.SetActive(false);
        }

        private void Rebuild(PartDefinition definition)
        {
            if (ghost != null) Destroy(ghost);
            ghost = null;
            ghostDefinition = definition;
            if (definition == null || definition.Prefab == null) return;

            ghost = Instantiate(definition.Prefab, transform);
            ghost.name = $"Ghost ({definition.DisplayName})";

            // The ghost must never be hit by our own placement raycasts.
            foreach (Collider c in ghost.GetComponentsInChildren<Collider>())
            {
                c.enabled = false;
                Destroy(c);
            }
            foreach (Transform t in ghost.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = 2; // built-in "Ignore Raycast" layer
            }

            foreach (Renderer r in ghost.GetComponentsInChildren<Renderer>())
            {
                var materials = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++) materials[i] = ghostMaterial;
                r.sharedMaterials = materials;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
    }
}
