using System.Collections.Generic;
using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Parts;
using SkyForge.Vehicles;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>Balloons in the centre of lift, and several keys on one part action.</summary>
    public class LiftAndKeysTests
    {
        // ---------- Balloons and the blue marker ----------

        private static BalanceInfo Compute(BuildModel model) => BalanceInfo.Compute(model.Parts, model.Catalog);

        private static void Add(BuildModel model, int x, int y, int z, string id, PartConfig config = null)
        {
            PlacedPart part = TestParts.NewPart(model, new Vector3Int(x, y, z), id);
            if (config != null) part = part.WithConfig(config);
            Assert.IsTrue(model.TryAdd(part));
        }

        [Test]
        public void Balloon_MovesTheCentreOfLift()
        {
            BuildModel model = TestParts.CreateModel();
            Add(model, 0, 0, 0, TestParts.Block);
            Add(model, 0, 1, 0, TestParts.Helium);
            BalanceInfo info = Compute(model);
            Assert.IsTrue(info.HasLift);
            Assert.IsFalse(info.HasWings);
            Assert.AreEqual(BuildGrid.CellToWorld(new Vector3Int(0, 1, 0)), info.CentreOfLift);
            Assert.AreEqual(LiftBalance.BalloonsAbove, info.Rating);
        }

        [Test]
        public void Balloons_AreWeighedByTheirLift()
        {
            BuildModel model = TestParts.CreateModel();
            Add(model, 0, 0, 0, TestParts.Block);
            Add(model, -2, 1, 0, TestParts.Helium, PartConfig.Empty.WithSetting("lift", 10f));
            Add(model, 2, 1, 0, TestParts.Helium, PartConfig.Empty.WithSetting("lift", 30f));
            // 10 kg at x = -1.5 and 30 kg at x = 2.5: (-15 + 75) / 40 = 1.5.
            Assert.AreEqual(1.5f, Compute(model).CentreOfLift.x, 1e-4f);
        }

        [Test]
        public void Balloons_BesideOrBelow_AreWarnedAbout()
        {
            BuildModel beside = TestParts.CreateModel();
            Add(beside, 0, 1, 0, TestParts.Block);
            Add(beside, 3, 1, 0, TestParts.Helium);
            Assert.AreEqual(LiftBalance.BalloonsBeside, Compute(beside).Rating);

            BuildModel below = TestParts.CreateModel();
            Add(below, 0, 0, 0, TestParts.Helium);
            Add(below, 0, 1, 0, TestParts.Block);
            Add(below, 0, 2, 0, TestParts.Block);
            Assert.AreEqual(LiftBalance.BalloonsBelow, Compute(below).Rating);
        }

        [Test]
        public void WingsAndBalloons_Together_UseThePlaneRating()
        {
            BuildModel model = TestParts.CreateModel();
            Add(model, 0, 1, 0, TestParts.Seat);
            Add(model, 1, 1, 0, TestParts.Wing);
            Add(model, 0, 2, 0, TestParts.Helium);
            BalanceInfo info = Compute(model);
            Assert.IsTrue(info.HasWings);
            CollectionAssert.Contains(new[] { LiftBalance.Ahead, LiftBalance.Good, LiftBalance.FarBehind }, info.Rating);
            // A wing at Lift 1x counts as WingKgAtFlyingSpeed kg, the balloon as its 20 kg.
            float wingKg = BalanceInfo.WingKgAtFlyingSpeed;
            float expectedX = (1.5f * wingKg + 0.5f * 20f) / (wingKg + 20f);
            Assert.AreEqual(expectedX, info.CentreOfLift.x, 1e-4f);
        }

        [Test]
        public void LiftTotals_SplitIntoBalloonsAndWings()
        {
            BuildModel model = TestParts.CreateModel();
            Add(model, 0, 1, 0, TestParts.Seat);
            Add(model, 1, 1, 0, TestParts.Wing);
            Add(model, -1, 1, 0, TestParts.Wing, PartConfig.Empty.WithSetting("lift", 2f));
            Add(model, 0, 2, 0, TestParts.Helium, PartConfig.Empty.WithSetting("lift", 45f));
            BalanceInfo info = Compute(model);
            Assert.AreEqual(45f, info.BalloonLiftKg, 1e-4f);
            Assert.AreEqual(3f * BalanceInfo.WingKgAtFlyingSpeed, info.WingLiftKg, 1e-4f);
            Assert.AreEqual(45f + 3f * BalanceInfo.WingKgAtFlyingSpeed, info.TotalLiftKg, 1e-4f);

            BuildModel empty = TestParts.CreateModel();
            Assert.AreEqual(0f, Compute(empty).TotalLiftKg);
        }

        // ---------- Several keys on one action ----------

        [Test]
        public void Keys_SplitAndJoin()
        {
            CollectionAssert.AreEqual(new[] { "<Keyboard>/e", "<Keyboard>/r" }, PartConfig.SplitBindings("<Keyboard>/e|<Keyboard>/r"));
            CollectionAssert.AreEqual(new[] { "<Keyboard>/e" }, PartConfig.SplitBindings("<Keyboard>/e"), "old saves: one key");
            CollectionAssert.IsEmpty(PartConfig.SplitBindings(""));
            CollectionAssert.AreEqual(new[] { "<Keyboard>/e" }, PartConfig.SplitBindings("<Keyboard>/e||<Keyboard>/e"), "no blanks or repeats");
            Assert.AreEqual(PartConfig.MaxKeysPerAction, PartConfig.SplitBindings("a|b|c|d|e|f").Count);
            Assert.AreEqual("a|b", PartConfig.JoinBindings(new[] { "a", "b" }));
        }

        [Test]
        public void Keys_SeveralPerAction_AndNoneAtAll()
        {
            PartDefinition hinge = TestParts.CreateCatalog().Parts[2];
            Assert.AreEqual(TestParts.Hinge, hinge.Id);
            PartConfig config = PartConfig.Empty;
            CollectionAssert.AreEqual(new[] { "<Keyboard>/e" }, config.GetBindings(hinge, "plus"), "the default key");

            config = config.WithKeybinds("plus", new List<string> { "<Keyboard>/e", "<Gamepad>/buttonSouth" });
            CollectionAssert.AreEqual(new[] { "<Keyboard>/e", "<Gamepad>/buttonSouth" }, config.GetBindings(hinge, "plus"));

            config = config.WithKeybinds("plus", new string[0]);
            CollectionAssert.IsEmpty(config.GetBindings(hinge, "plus"), "every key removed: stays without a key");
        }

        [Test]
        public void TouchButtons_AnyOfSeveralKeysCounts()
        {
            try
            {
                TouchDriveControls.SetButton("<Keyboard>/r", true);
                Assert.IsTrue(TouchDriveControls.IsDown("<Keyboard>/e|<Keyboard>/r"));
                TouchDriveControls.Release();
                TouchDriveControls.Throttle = 1f;
                Assert.IsTrue(TouchDriveControls.IsDown("<Keyboard>/e|<Keyboard>/w"), "W is on the stick");
                Assert.IsFalse(TouchDriveControls.IsDown("<Keyboard>/e|<Keyboard>/q"));
            }
            finally
            {
                TouchDriveControls.Release();
            }
        }
    }
}
