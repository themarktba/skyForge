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
        public const string Seat = "seat";   // its facing is the build's forward
        public const string Wing = "wing";   // lifts; has a "lift" setting
        public const string Helium = "helium"; // a balloon; its "lift" setting is in kg
        public const string Rope = "rope";     // ties two parts together (see RopeData)
        public const string Disconnector = "disconnector"; // a joint that lets go of its top face
        public const string Piston = "piston";             // a joint whose top face slides out
        public const string Spring = "spring";             // a joint whose top face is sprung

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

            var seat = ScriptableObject.CreateInstance<PartDefinition>();
            seat.Configure(Seat, "Seat", PartCategory.Control, null, 15f, Vector3Int.one, false, PartFunction.Seat);
            var wing = ScriptableObject.CreateInstance<PartDefinition>();
            wing.Configure(Wing, "Wing", PartCategory.Aero, null, 3f, Vector3Int.one, false, PartFunction.Wing);
            wing.SetControls(new[] { new PartSettingDefinition("lift", "Lift", 1f, 0.25f, 3f, 0.25f) }, new PartKeyDefinition[0]);

            var helium = ScriptableObject.CreateInstance<PartDefinition>();
            helium.Configure(Helium, "Helium", PartCategory.Aero, null, 1f, Vector3Int.one, false, PartFunction.Helium);
            helium.SetControls(new[] { new PartSettingDefinition("lift", "Lift", 20f, 5f, 300f, 5f) }, new PartKeyDefinition[0]);

            var rope = ScriptableObject.CreateInstance<PartDefinition>();
            rope.Configure(Rope, "Rope", PartCategory.Structure, null, 1f, Vector3Int.one, false, PartFunction.Rope);
            rope.SetControls(new[] { new PartSettingDefinition("length", "Length", 5f, 0.5f, 60f, 0.5f) }, new PartKeyDefinition[0]);

            var disconnector = ScriptableObject.CreateInstance<PartDefinition>();
            disconnector.Configure(Disconnector, "Disconnector", PartCategory.Movement, null, 4f, Vector3Int.one, true, PartFunction.Disconnector);
            var piston = ScriptableObject.CreateInstance<PartDefinition>();
            piston.Configure(Piston, "Piston", PartCategory.Movement, null, 10f, Vector3Int.one, true, PartFunction.Piston);
            var spring = ScriptableObject.CreateInstance<PartDefinition>();
            spring.Configure(Spring, "Spring", PartCategory.Movement, null, 4f, Vector3Int.one, false, PartFunction.Spring);

            var catalog = ScriptableObject.CreateInstance<PartCatalog>();
            catalog.SetParts(new[] { block, longPart, hinge, seat, wing, helium, rope, disconnector, piston, spring });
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
