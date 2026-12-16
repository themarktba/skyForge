using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// Sits on each spawned part GameObject and remembers which <see cref="PlacedPart"/> it shows.
    /// When a raycast hits a collider, this is how we find out which part was clicked.
    /// </summary>
    public class PartInstance : MonoBehaviour
    {
        public int PartId { get; private set; }
        public string DefinitionId { get; private set; }

        public void Init(int partId, string definitionId)
        {
            PartId = partId;
            DefinitionId = definitionId;
        }
    }
}
