using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Vehicles;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>Phone controls and the co-op part limit.</summary>
    public class MobileTests
    {
        [TearDown]
        public void LetGo() => TouchDriveControls.Release();

        [Test]
        public void TouchStick_PressesTheUsualDrivingKeys()
        {
            TouchDriveControls.Throttle = 1f;
            Assert.IsTrue(TouchDriveControls.IsDown("<Keyboard>/w"));
            Assert.IsTrue(TouchDriveControls.IsDown("<Keyboard>/upArrow"));
            Assert.IsFalse(TouchDriveControls.IsDown("<Keyboard>/s"));

            TouchDriveControls.Throttle = 0f;
            TouchDriveControls.Steer = -0.8f;
            Assert.IsTrue(TouchDriveControls.IsDown("<Keyboard>/a"));
            Assert.IsFalse(TouchDriveControls.IsDown("<Keyboard>/d"));

            TouchDriveControls.Brake = 1f;
            Assert.IsTrue(TouchDriveControls.IsDown("<Keyboard>/space"));
        }

        [Test]
        public void TouchButtons_HoldTheirOwnKey()
        {
            Assert.IsFalse(TouchDriveControls.IsDown("<Keyboard>/e"));
            TouchDriveControls.SetButton("<Keyboard>/e", true);
            Assert.IsTrue(TouchDriveControls.IsDown("<Keyboard>/e"));
            TouchDriveControls.SetButton("<Keyboard>/e", false);
            Assert.IsFalse(TouchDriveControls.IsDown("<Keyboard>/e"));
            Assert.IsFalse(TouchDriveControls.IsDown(null));
        }

        [Test]
        public void TouchButtons_OnlyForKeysTheStickDoesNotCover()
        {
            Assert.AreEqual(TouchDriveControls.StickDirection.None, TouchDriveControls.StickDirectionOf("<Keyboard>/e"));
            Assert.AreEqual(TouchDriveControls.StickDirection.Brake, TouchDriveControls.StickDirectionOf("<Keyboard>/space"));
        }

        [Test]
        public void PartLimit_CanChange_PartsAlreadyPlacedStay()
        {
            BuildModel model = TestParts.CreateModel(maxParts: 3);
            int changes = 0;
            model.RulesChanged += () => changes++;
            for (int x = 0; x < 3; x++) Assert.IsTrue(model.TryAdd(TestParts.NewPart(model, new Vector3Int(x, 0, 0))));

            model.SetPartLimit(2);
            Assert.AreEqual(1, changes);
            Assert.AreEqual(3, model.Count, "nothing is removed");
            Assert.AreEqual(PlacementResult.PartLimit, model.CanPlace(TestParts.Block, new Vector3Int(0, 2, 0), 0));

            model.SetPartLimit(10);
            Assert.AreEqual(PlacementResult.Ok, model.CanPlace(TestParts.Block, new Vector3Int(0, 2, 0), 0));
        }
    }
}
