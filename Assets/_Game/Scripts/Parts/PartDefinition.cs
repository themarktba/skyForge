using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Parts
{
    /// <summary>
    /// Describes one kind of part (Block, Wedge, Wheel...). One asset per part type.
    /// Placed parts only store this definition's <see cref="Id"/>, so the id must never change
    /// once builds have been saved with it.
    /// </summary>
    [CreateAssetMenu(fileName = "P_NewPart", menuName = "SkyForge/Part Definition")]
    public class PartDefinition : ScriptableObject
    {
        [Tooltip("Permanent id stored in save files and network messages. Lowercase, never rename.")]
        [SerializeField] private string id = "";
        [SerializeField] private string displayName = "";
        [SerializeField] private PartCategory category = PartCategory.Structure;

        [Tooltip("Visual + collider. Pivot must be at the centre of the part's first cell.")]
        [SerializeField] private GameObject prefab;

        [Tooltip("Mass in kg (the vehicle's total mass and balance come from this).")]
        [SerializeField] private float mass = 10f;

        [Tooltip("Lift in water, in kg, when fully under the surface. More than the mass = it floats.")]
        [SerializeField] private float buoyancy = 8f;

        [Tooltip("How many grid cells the part fills, before rotation. Extends from the first cell towards +X/+Y/+Z.")]
        [SerializeField] private Vector3Int size = Vector3Int.one;

        [Tooltip("Powered parts need key bindings (thrusters, hinges, wheels...).")]
        [SerializeField] private bool isPowered;

        [Tooltip("What the part does in Drive mode (seat, wheel...). None = plain structure.")]
        [SerializeField] private PartFunction function = PartFunction.None;

        [Tooltip("Numbers the player can change with the Configure tool.")]
        [SerializeField] private List<PartSettingDefinition> settings = new List<PartSettingDefinition>();

        [Tooltip("Keys the player can bind with the Configure tool.")]
        [SerializeField] private List<PartKeyDefinition> keys = new List<PartKeyDefinition>();

        public string Id => id;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? id : displayName;
        public PartCategory Category => category;
        public GameObject Prefab => prefab;
        public float Mass => mass;
        public float Buoyancy => buoyancy;
        public Vector3Int Size => Vector3Int.Max(size, Vector3Int.one);
        public bool IsPowered => isPowered;
        public PartFunction Function => function;
        public IReadOnlyList<PartSettingDefinition> Settings => settings;
        public IReadOnlyList<PartKeyDefinition> Keys => keys;
        public bool IsConfigurable => settings.Count > 0 || keys.Count > 0;

        public PartSettingDefinition FindSetting(string key) => settings.Find(s => s.key == key);
        public PartKeyDefinition FindKey(string action) => keys.Find(k => k.action == action);

        /// <summary>Used by the editor asset generator and unit tests.</summary>
        internal void Configure(string newId, string newDisplayName, PartCategory newCategory,
            GameObject newPrefab, float newMass, Vector3Int newSize, bool powered = false,
            PartFunction newFunction = PartFunction.None)
        {
            id = newId;
            displayName = newDisplayName;
            category = newCategory;
            prefab = newPrefab;
            mass = newMass;
            size = newSize;
            isPowered = powered;
            function = newFunction;
        }

        /// <summary>Used by the editor asset generator and unit tests.</summary>
        internal void SetBuoyancy(float kilograms) => buoyancy = Mathf.Max(0f, kilograms);

        /// <summary>Used by the editor asset generator and unit tests.</summary>
        internal void SetControls(IEnumerable<PartSettingDefinition> newSettings, IEnumerable<PartKeyDefinition> newKeys)
        {
            settings = new List<PartSettingDefinition>(newSettings ?? new PartSettingDefinition[0]);
            keys = new List<PartKeyDefinition>(newKeys ?? new PartKeyDefinition[0]);
        }

        private void OnValidate()
        {
            size = Vector3Int.Max(size, Vector3Int.one);
            mass = Mathf.Max(0.01f, mass);
        }
    }
}
