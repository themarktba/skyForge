using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Saving;
using SkyForge.Vehicles;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>Ropes: their data, deleting, undo, saving, welding and how they hang.</summary>
    public class RopeTests
    {
        private static PlacedPart AddBlock(BuildModel model, int x, int y, int z)
        {
            PlacedPart part = TestParts.NewPart(model, new Vector3Int(x, y, z));
            Assert.IsTrue(model.TryAdd(part));
            return part;
        }

        /// <summary>Ties a rope from the top of the block at <paramref name="a"/> to the top of the one at <paramref name="b"/>.</summary>
        private static PlacedPart AddRope(BuildModel model, Vector3Int a, Vector3Int b, BuildHistory history = null)
        {
            var endA = new RopeEnd(a, RopeData.FaceOf(Vector3.up));
            var endB = new RopeEnd(b, RopeData.FaceOf(Vector3.up));
            var rope = new PlacedPart(model.AllocateId(), TestParts.Rope, a, 0, new Color32(200, 150, 80, 255), RopeData.MakeConfig(endA, endB));
            if (history != null) Assert.IsTrue(history.Execute(new PlacePartCommand(rope)));
            else Assert.IsTrue(model.TryAdd(rope));
            return rope;
        }

        [Test]
        public void Ends_SurviveTheTripThroughText()
        {
            var end = new RopeEnd(new Vector3Int(-3, 2, 7), 4);
            Assert.IsTrue(RopeData.TryParse(RopeData.Format(end), out RopeEnd back));
            Assert.IsTrue(end.Equals(back));
            Assert.IsFalse(RopeData.TryParse("1,2,3", out _));
            Assert.IsFalse(RopeData.TryParse("1,2,3,9", out _), "only 6 faces");
            Assert.IsFalse(RopeData.TryParse("", out _));
        }

        [Test]
        public void Anchor_IsTheMiddleOfTheFace()
        {
            var top = new RopeEnd(Vector3Int.zero, RopeData.FaceOf(Vector3.up));
            Assert.AreEqual(BuildGrid.CellToWorld(Vector3Int.zero) + Vector3.up * 0.5f, top.Anchor);
            Assert.AreEqual(Vector3Int.left, new RopeEnd(Vector3Int.zero, RopeData.FaceOf(new Vector3(-0.9f, 0.1f, 0f))).Normal);
        }

        [Test]
        public void Rope_FillsNoCells_AndStartsAsLongAsTheGap()
        {
            BuildModel model = TestParts.CreateModel();
            AddBlock(model, 0, 0, 0);
            AddBlock(model, 3, 0, 0);
            PlacedPart rope = AddRope(model, new Vector3Int(0, 0, 0), new Vector3Int(3, 0, 0));
            model.Catalog.TryGet(TestParts.Rope, out var definition);
            Assert.AreEqual(3f, RopeData.GetLength(rope, definition), 1e-4f);
            Assert.AreEqual(PlacementResult.Ok, model.CanPlace(TestParts.Block, new Vector3Int(1, 1, 0), 0), "nothing under the rope is blocked");
            Assert.IsTrue(model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 1, 0))));
        }

        [Test]
        public void DeletingAPart_DeletesItsRopes_AndUndoBringsThemBack()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model, 50);
            PlacedPart a = AddBlock(model, 0, 0, 0);
            AddBlock(model, 3, 0, 0);
            PlacedPart rope = AddRope(model, new Vector3Int(0, 0, 0), new Vector3Int(3, 0, 0), history);
            Assert.AreEqual(3, model.Count);

            Assert.IsTrue(history.Execute(new RemovePartCommand(a.Id)));
            Assert.AreEqual(1, model.Count, "the block and its rope are gone");
            Assert.IsFalse(model.TryGetPart(rope.Id, out _));

            history.Undo();
            Assert.AreEqual(3, model.Count);
            Assert.IsTrue(model.TryGetPart(rope.Id, out _), "the rope is back");
        }

        [Test]
        public void Weld_LeavesRopesOut()
        {
            BuildModel model = TestParts.CreateModel();
            AddBlock(model, 0, 0, 0);
            AddBlock(model, 3, 0, 0);
            PlacedPart rope = AddRope(model, new Vector3Int(0, 0, 0), new Vector3Int(3, 0, 0));
            WeldResult weld = PartConnectivity.Weld(model);
            Assert.AreEqual(2, weld.Groups.Count, "two separate blocks; the rope is not a body");
            Assert.IsFalse(weld.GroupOf.ContainsKey(rope.Id));
            Assert.AreEqual(20f, MassProperties.Compute(model.Parts, model.Catalog).Mass, 1e-4f, "ropes weigh nothing");
        }

        [Test]
        public void Ropes_AreSaved_AndLoadBack()
        {
            BuildModel model = TestParts.CreateModel();
            AddBlock(model, 0, 0, 0);
            AddBlock(model, 3, 0, 0);
            PlacedPart rope = AddRope(model, new Vector3Int(0, 0, 0), new Vector3Int(3, 0, 0));
            model.TrySetConfig(rope.Id, rope.Config.WithSetting("length", 7.5f), out _);

            string json = BuildSerializer.ToJson(BuildSerializer.CreateSave(model, "towing"));
            BuildModel loaded = TestParts.CreateModel();
            BuildSerializer.ApplyTo(loaded, BuildSerializer.FromJson(json).File);

            Assert.AreEqual(3, loaded.Count);
            PlacedPart back = default;
            foreach (PlacedPart part in loaded.Parts) if (part.PartId == TestParts.Rope) back = part;
            Assert.IsTrue(RopeData.TryGetEnds(back, out RopeEnd a, out RopeEnd b));
            Assert.AreEqual(new Vector3Int(3, 0, 0), b.Cell);
            loaded.Catalog.TryGet(TestParts.Rope, out var definition);
            Assert.AreEqual(7.5f, RopeData.GetLength(back, definition), 1e-4f);
            Assert.AreEqual(1, RopeData.FindRopesOn(loaded, FindAt(loaded, 0)).Count, "still tied to the same blocks");
        }

        private static PlacedPart FindAt(BuildModel model, int x)
        {
            model.TryGetPartAt(new Vector3Int(x, 0, 0), out PlacedPart part);
            return part;
        }

        [Test]
        public void SlackRope_Sags_TightRopeIsStraight()
        {
            Assert.AreEqual(0f, RopeLine.Sag(5f, 5f));
            Assert.AreEqual(0f, RopeLine.Sag(5f, 6f), "pulled tight");
            Assert.Greater(RopeLine.Sag(6f, 5f), 0f);
            Assert.Greater(RopeLine.Sag(10f, 5f), RopeLine.Sag(6f, 5f), "more slack, more sag");
        }
    }
}
