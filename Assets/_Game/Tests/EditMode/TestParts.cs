using SkyForge.Building;
using SkyForge.Parts;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>Creates a small in-memory catalog and model for tests (no assets needed).</summary>
    internal static class TestParts
    {
        public const string Block = "block";
        public const string Long = "long"; // a 1x1x3 part, to test multi-cell footprints
        public const string Hinge = "hinge"; // a joint: doesn't weld through its top face

        public static PartCatalog CreateCatalog()
        {
            var block = ScriptableObject.CreateInstance<PartDefinition>();
            block.Configure(Block, "Block", PartCategory.Structure, null, 10f, Vector3Int.one);
            var longPart = ScriptableObject.CreateInstance<PartDefinition>();
            longPart.Configure(Long, "Long", PartCategory.Structure, null, 30f, new Vector3Int(1, 1, 3));

            var hinge = ScriptableObject.CreateInstance<PartDefinition>();
            hinge.Configure(Hinge, "Hinge", PartCategory.Movement, null, 8f, Vector3Int.one, true, PartFunction.Hinge);
            hinge.SetControls(
                new[] { new PartSettingDefinition("speed", "Speed", 90f, 15f, 360f, 15f), PartSettingDefinition.Toggle("centre", "Centre", true) },
                new[] { new PartKeyDefinition("plus", "Turn +", "<Keyboard>/e") });

            var catalog = ScriptableObject.CreateInstance<PartCatalog>();
            catalog.SetParts(new[] { block, longPart, hinge });
            return catalog;
        }

        /// <summary>Zone from (-4,0,-4) to (3,7,3) inclusive, i.e. 8x8x8 cells.</summary>
        public static BuildModel CreateModel(int maxParts = 100)
        {
            var zone = new BoundsInt(new Vector3Int(-4, 0, -4), new Vector3Int(8, 8, 8));
            return new BuildModel(CreateCatalog(), new BuildRules(zone, maxParts));
        }

        public static PlacedPart NewPart(BuildModel model, Vector3Int cell, string partId = Block, byte rotation = 0)
        {
            return new PlacedPart(model.AllocateId(), partId, cell, rotation, new Color32(255, 255, 255, 255));
        }
    }
}
