using NUnit.Framework;
using SkyForge.Building;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    public class BalanceTests
    {
        private BuildModel model;

        [SetUp]
        public void SetUp() => model = TestParts.CreateModel();

        private PlacedPart Add(int x, int y, int z, string id, byte rotation = 0)
        {
            PlacedPart part = TestParts.NewPart(model, new Vector3Int(x, y, z), id, rotation);
            Assert.IsTrue(model.TryAdd(part));
            return part;
        }

        private BalanceInfo Compute() => BalanceInfo.Compute(model.Parts, model.Catalog);

        /// <summary>A fuselage of blocks along Z with the seat at the front, facing +Z.</summary>
        private void Fuselage()
        {
            for (int z = -3; z <= 1; z++) Add(0, 1, z, TestParts.Block);
            Add(0, 2, 1, TestParts.Seat);
        }

        [Test]
        public void EmptyBuild_HasNoParts()
        {
            BalanceInfo info = Compute();
            Assert.IsFalse(info.HasParts);
            Assert.AreEqual(LiftBalance.NoLift, info.Rating);
        }

        [Test]
        public void NoWings_NoLift()
        {
            Fuselage();
            BalanceInfo info = Compute();
            Assert.IsTrue(info.HasParts);
            Assert.IsFalse(info.HasLift);
            Assert.AreEqual(LiftBalance.NoLift, info.Rating);
        }

        [Test]
        public void CentreOfLift_IsTheAverageWingPosition()
        {
            Fuselage();
            Add(1, 1, -1, TestParts.Wing);
            Add(-1, 1, -2, TestParts.Wing);
            BalanceInfo info = Compute();
            Assert.IsTrue(info.HasLift);
            // Halfway between the two wings' cell centres (cell centres sit half a cell off the grid numbers).
            Vector3 expected = (BuildGrid.CellToWorld(new Vector3Int(1, 1, -1)) + BuildGrid.CellToWorld(new Vector3Int(-1, 1, -2))) / 2f;
            Assert.AreEqual(expected.z, info.CentreOfLift.z, 1e-4f);
            Assert.AreEqual(expected.x, info.CentreOfLift.x, 1e-4f);
        }

        [Test]
        public void WingsInFront_AreRatedAhead()
        {
            Fuselage();
            foreach (int x in new[] { -2, -1, 1, 2 }) Add(x, 1, 1, TestParts.Wing);
            BalanceInfo info = Compute();
            Assert.Less(info.LiftBehind, 0f);
            Assert.AreEqual(LiftBalance.Ahead, info.Rating);
        }

        [Test]
        public void WingsJustBehind_AreRatedGood()
        {
            Fuselage();
            foreach (int x in new[] { -2, -1, 1, 2 }) Add(x, 1, -1, TestParts.Wing);
            BalanceInfo info = Compute();
            Assert.Greater(info.LiftBehind, BalanceInfo.MinBehindDistance);
            Assert.Less(info.LiftBehind, BalanceInfo.FarBehindDistance);
            Assert.AreEqual(LiftBalance.Good, info.Rating);
        }

        [Test]
        public void WingsAtTheTail_AreRatedFarBehind()
        {
            Fuselage();
            foreach (int x in new[] { -2, -1, 1, 2 }) Add(x, 1, -3, TestParts.Wing);
            Assert.AreEqual(LiftBalance.FarBehind, Compute().Rating);
        }

        [Test]
        public void SeatFacingBackwards_FlipsWhatCountsAsBehind()
        {
            byte backwards = PartRotations.FromQuaternion(Quaternion.Euler(0f, 180f, 0f));
            for (int z = -1; z <= 3; z++) Add(0, 1, z, TestParts.Block);
            Add(0, 2, -1, TestParts.Seat, backwards);
            // Wings turned the same way as the seat, at +Z (behind, for a plane facing -Z).
            foreach (int x in new[] { -2, -1, 1, 2 }) Add(x, 1, 1, TestParts.Wing, backwards);
            BalanceInfo info = Compute();
            Assert.AreEqual(-1f, info.Forward.z, 1e-4f);
            Assert.Greater(info.LiftBehind, 0f);
        }

        [Test]
        public void UpsideDownOrBackwardWings_DontCountAsLift()
        {
            Fuselage();
            Add(1, 1, 0, TestParts.Wing, PartRotations.FromQuaternion(Quaternion.Euler(0f, 0f, 180f)));
            Add(-1, 1, 0, TestParts.Wing, PartRotations.FromQuaternion(Quaternion.Euler(0f, 180f, 0f)));
            Assert.IsFalse(Compute().HasLift);
        }

        [Test]
        public void LiftSetting_WeighsTheWing()
        {
            Fuselage();
            Add(1, 1, 0, TestParts.Wing);
            PlacedPart strong = Add(-1, 1, -3, TestParts.Wing);
            model.TrySetConfig(strong.Id, strong.Config.WithSetting("lift", 3f), out _);
            float expected = (BuildGrid.CellToWorld(new Vector3Int(0, 0, 0)).z * 1f + BuildGrid.CellToWorld(new Vector3Int(0, 0, -3)).z * 3f) / 4f;
            Assert.AreEqual(expected, Compute().CentreOfLift.z, 1e-4f); // weighted 1 : 3
        }
    }
}
