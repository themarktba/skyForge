using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Parts
{
    /// <summary>The list of every part players can build with, looked up by id.</summary>
    [CreateAssetMenu(fileName = "PartCatalog", menuName = "SkyForge/Part Catalog")]
    public class PartCatalog : ScriptableObject
    {
        [SerializeField] private List<PartDefinition> parts = new List<PartDefinition>();

        private Dictionary<string, PartDefinition> lookup;

        public IReadOnlyList<PartDefinition> Parts => parts;

        public bool TryGet(string id, out PartDefinition definition)
        {
            if (lookup == null) BuildLookup();
            return lookup.TryGetValue(id ?? string.Empty, out definition);
        }

        /// <summary>Used by the editor asset generator and unit tests.</summary>
        internal void SetParts(IEnumerable<PartDefinition> newParts)
        {
            parts = new List<PartDefinition>(newParts);
            lookup = null;
        }

        private void BuildLookup()
        {
            lookup = new Dictionary<string, PartDefinition>();
            foreach (PartDefinition part in parts)
            {
                if (part == null) continue;
                if (lookup.ContainsKey(part.Id))
                {
                    Debug.LogError($"PartCatalog: duplicate part id '{part.Id}' ({part.name}).", this);
                    continue;
                }
                lookup.Add(part.Id, part);
            }
        }

        private void OnEnable() => lookup = null;
        private void OnValidate() => lookup = null;
    }
}
