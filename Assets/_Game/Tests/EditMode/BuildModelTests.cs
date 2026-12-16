using NUnit.Framework;
using SkyForge.Building;
using UnityEngine;

namespace SkyForge.Tests
{
    public class BuildModelTests
    {
        [Test]
        public void Place_OnEmptyCell_Succeeds()
        {
            BuildModel model = TestParts.CreateModel();
            Assert.IsTrue(model.TryAdd(TestParts.NewPart(model, Vector3Int.zero)));
            Assert.AreEqual(1, model.Count);
            Assert.IsTrue(model.TryGetPartAt(Vector3Int.zero, out _));
        }

        [Test]
        public void Place_OnOccupiedCell_IsRejected()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, Vector3Int.zero));
            Assert.AreEqual(PlacementResult.Overlap, model.CanPlace(TestParts.Block, Vector3Int.zero, 0));
            Assert.IsFalse(model.TryAdd(TestParts.NewPart(model, Vector3Int.zero)));
            Assert.AreEqual(1, model.Count);
        }

        [Test]
        public void Place_OutsideZone_IsRejected()
        {
            BuildModel model = TestParts.CreateModel();
            Assert.AreEqual(PlacementResult.OutsideZone, model.CanPlace(TestParts.Block, new Vector3Int(4, 0, 0), 0));
            Assert.AreEqual(PlacementResult.OutsideZone, model.CanPlace(TestParts.Block, new Vector3Int(0, -1, 0), 0));
            Assert.AreEqual(PlacementResult.Ok, model.CanPlace(TestParts.Block, new Vector3Int(3, 7, -4), 0));
        }

        [Test]
        public void Place_OverLimit_IsRejected()
        {
            BuildModel model = TestParts.CreateModel(maxParts: 2);
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 0, 0)));
            Assert.AreEqual(PlacementResult.PartLimit, model.CanPlace(TestParts.Block, new Vector3Int(2, 0, 0), 0));
        }

        [Test]
        public void UnknownPart_IsRejected()
        {
            BuildModel model = TestParts.CreateModel();
            Assert.AreEqual(PlacementResult.UnknownPart, model.CanPlace("nope", Vector3Int.zero, 0));
        }

        [Test]
        public void Remove_FreesTheCell()
        {
            BuildModel model = TestParts.CreateModel();
            PlacedPart part = TestParts.NewPart(model, Vector3Int.zero);
            model.TryAdd(part);
            Assert.IsTrue(model.TryRemove(part.Id, out _));
            Assert.AreEqual(PlacementResult.Ok, model.CanPlace(TestParts.Block, Vector3Int.zero, 0));
        }

        [Test]
        public void MultiCellPart_FillsAllItsCells_AndRespectsRotation()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, Vector3Int.zero, TestParts.Long)); // fills z = 0,1,2
            Assert.IsTrue(model.TryGetPartAt(new Vector3Int(0, 0, 2), out _));
            Assert.IsFalse(model.TryGetPartAt(new Vector3Int(0, 0, 3), out _));

            // Turned 90° around Y, the same part runs along X instead.
            byte turned = PartRotations.Rotate(PartRotations.Identity, Vector3.up);
            Assert.AreEqual(PlacementResult.Ok, model.CanPlace(TestParts.Long, new Vector3Int(0, 1, 0), turned));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 1, 0), TestParts.Long, turned));
            Assert.IsTrue(model.TryGetPartAt(new Vector3Int(2, 1, 0), out _));
        }

        [Test]
        public void MultiCellPart_PokingOutOfZone_IsRejected()
        {
            BuildModel model = TestParts.CreateModel();
            // Starts inside (z = 2) but the 3-long part would reach z = 4, outside the zone.
            Assert.AreEqual(PlacementResult.OutsideZone, model.CanPlace(TestParts.Long, new Vector3Int(0, 0, 2), 0));
        }

        [Test]
        public void SetColor_ChangesColour_AndReportsPrevious()
        {
            BuildModel model = TestParts.CreateModel();
            PlacedPart part = TestParts.NewPart(model, Vector3Int.zero);
            model.TryAdd(part);
            var red = new Color32(255, 0, 0, 255);
            Assert.IsTrue(model.TrySetColor(part.Id, red, out Color32 previous));
            Assert.AreEqual(part.Color, previous);
            model.TryGetPart(part.Id, out PlacedPart updated);
            Assert.AreEqual(red, updated.Color);
        }

        [Test]
        public void Events_AreRaised()
        {
            BuildModel model = TestParts.CreateModel();
            int added = 0, removed = 0, changed = 0;
            model.PartAdded += _ => added++;
            model.PartRemoved += _ => removed++;
            model.PartChanged += _ => changed++;

            PlacedPart part = TestParts.NewPart(model, Vector3Int.zero);
            model.TryAdd(part);
            model.TrySetColor(part.Id, new Color32(1, 2, 3, 255), out _);
            model.TryRemove(part.Id, out _);
            Assert.AreEqual((1, 1, 1), (added, changed, removed));
        }
    }
}
