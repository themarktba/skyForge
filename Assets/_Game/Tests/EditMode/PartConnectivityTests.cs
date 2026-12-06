using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkyForge.Building;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    public class PartConnectivityTests
    {
        private static List<List<PlacedPart>> Groups(BuildModel model) => PartConnectivity.FindGroups(model);

        [Test]
        public void EmptyBuild_HasNoGroups()
        {
            Assert.IsEmpty(Groups(TestParts.CreateModel()));
        }

        [Test]
        public void TouchingFaces_AreOneGroup()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 0, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 1, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 1, -1)));

            var groups = Groups(model);
            Assert.AreEqual(1, groups.Count);
            Assert.AreEqual(4, groups[0].Count);
        }

        [Test]
        public void SeparateParts_AreSeparateGroups()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(3, 0, 0)));
            Assert.AreEqual(2, Groups(model).Count);
        }

        [Test]
        public void OnlyEdgeOrCornerTouching_IsNotWelded()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 1, 0)));  // shares an edge
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(-1, 1, 1))); // shares a corner
            Assert.AreEqual(3, Groups(model).Count);
        }

        [Test]
        public void LongPart_ConnectsThroughItsWholeLength()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0), TestParts.Long)); // fills z = 0..2
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 1, 2)));                 // sits on its far end
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 3)));                 // touches its tip
            Assert.AreEqual(1, Groups(model).Count);
        }

        [Test]
        public void RemovingTheBridge_SplitsTheGroup()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));
            PlacedPart bridge = TestParts.NewPart(model, new Vector3Int(1, 0, 0));
            model.TryAdd(bridge);
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(2, 0, 0)));
            Assert.AreEqual(1, Groups(model).Count);

            model.TryRemove(bridge.Id, out _);
            Assert.AreEqual(2, Groups(model).Count);
        }

        [Test]
        public void Groups_AreSortedAndStable()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(3, 0, 0)));  // id 1
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(-3, 0, 0))); // id 2
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(2, 0, 0)));  // id 3, joins id 1

            var groups = Groups(model);
            CollectionAssert.AreEqual(new[] { 1, 3 }, groups[0].Select(p => p.Id));
            CollectionAssert.AreEqual(new[] { 2 }, groups[1].Select(p => p.Id));
        }
    }

    public class MassPropertiesTests
    {
        [Test]
        public void TwoEqualBlocks_BalanceInTheMiddle()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(2, 0, 0)));

            MassProperties mass = MassProperties.Compute(model.Parts, model.Catalog);
            Assert.AreEqual(20f, mass.Mass, 1e-4f);
            // Cell centres are at x = 0.5 and 2.5.
            Assert.AreEqual(new Vector3(1.5f, 0.5f, 0.5f), mass.CenterOfMass);
        }

        [Test]
        public void HeavyPart_PullsTheBalancePoint()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(-2, 0, 0)));                  // 10 kg at x = -1.5
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(2, 0, 0), TestParts.Long));   // 30 kg, centre z = 1.5

            MassProperties mass = MassProperties.Compute(model.Parts, model.Catalog);
            Assert.AreEqual(40f, mass.Mass, 1e-4f);
            Vector3 expected = (new Vector3(-1.5f, 0.5f, 0.5f) * 10f + new Vector3(2.5f, 0.5f, 1.5f) * 30f) / 40f;
            Assert.Less(Vector3.Distance(expected, mass.CenterOfMass), 1e-4f);
        }

        [Test]
        public void NoParts_IsZero()
        {
            MassProperties mass = MassProperties.Compute(new PlacedPart[0], TestParts.CreateCatalog());
            Assert.AreEqual(0f, mass.Mass);
        }
    }
}
