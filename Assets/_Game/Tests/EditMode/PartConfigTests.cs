using System.Linq;
using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Parts;
using SkyForge.Saving;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    public class PartConfigTests
    {
        private static PartDefinition HingeDefinition()
        {
            TestParts.CreateCatalog().TryGet(TestParts.Hinge, out PartDefinition definition);
            return definition;
        }

        [Test]
        public void UnsetValues_UseDefaults()
        {
            PartDefinition hinge = HingeDefinition();
            Assert.AreEqual(90f, PartConfig.Empty.GetFloat(hinge, "speed"));
            Assert.IsTrue(PartConfig.Empty.GetBool(hinge, "centre"));
            Assert.AreEqual("<Keyboard>/e", PartConfig.Empty.GetBinding(hinge, "plus"));
        }

        [Test]
        public void ChangedValues_AreReturned_AndClampedToRange()
        {
            PartDefinition hinge = HingeDefinition();
            PartConfig config = PartConfig.Empty.WithSetting("speed", 180f).WithKeybind("plus", "<Keyboard>/k");
            Assert.AreEqual(180f, config.GetFloat(hinge, "speed"));
            Assert.AreEqual("<Keyboard>/k", config.GetBinding(hinge, "plus"));

            Assert.AreEqual(360f, PartConfig.Empty.WithSetting("speed", 9999f).GetFloat(hinge, "speed"));
            Assert.AreEqual(90f, PartConfig.Empty.WithSetting("speed", "not a number").GetFloat(hinge, "speed"));
        }

        [Test]
        public void WithSetting_DoesNotChangeTheOriginal()
        {
            PartConfig original = PartConfig.Empty.WithSetting("speed", 30f);
            original.WithSetting("speed", 60f);
            Assert.AreEqual("30", original.Settings["speed"]);
            Assert.IsTrue(PartConfig.Empty.IsEmpty);
        }

        [Test]
        public void ConfigureCommand_CanBeUndoneAndRedone()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            PlacedPart hinge = TestParts.NewPart(model, Vector3Int.zero, TestParts.Hinge);
            history.Execute(new PlacePartCommand(hinge));

            history.Execute(new ConfigurePartCommand(hinge.Id, PartConfig.Empty.WithSetting("speed", 45f)));
            model.TryGetPart(hinge.Id, out PlacedPart changed);
            Assert.AreEqual(45f, changed.Config.GetFloat(HingeDefinition(), "speed"));

            history.Undo();
            model.TryGetPart(hinge.Id, out PlacedPart undone);
            Assert.IsTrue(undone.Config.IsEmpty);

            history.Redo();
            model.TryGetPart(hinge.Id, out PlacedPart redone);
            Assert.AreEqual("45", redone.Config.Settings["speed"]);
        }

        [Test]
        public void UndoDelete_RestoresConfig()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            var part = new PlacedPart(model.AllocateId(), TestParts.Hinge, Vector3Int.zero, 0, new Color32(255, 255, 255, 255),
                PartConfig.Empty.WithKeybind("plus", "<Keyboard>/k"));
            history.Execute(new PlacePartCommand(part));
            history.Execute(new RemovePartCommand(part.Id));
            history.Undo();
            model.TryGetPart(part.Id, out PlacedPart restored);
            Assert.AreEqual("<Keyboard>/k", restored.Config.Keybinds["plus"]);
        }

        [Test]
        public void Config_SurvivesSaveAndLoad()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(new PlacedPart(model.AllocateId(), TestParts.Hinge, Vector3Int.zero, 0, new Color32(255, 255, 255, 255),
                PartConfig.Empty.WithSetting("speed", 120f).WithSetting("centre", 0f).WithKeybind("plus", "<Gamepad>/buttonEast")));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 0, 0))); // a plain block: nothing extra saved

            string json = BuildSerializer.ToJson(BuildSerializer.CreateSave(model, "Config"));
            StringAssert.Contains("\"key\": \"speed\"", json);
            StringAssert.Contains("<Gamepad>/buttonEast", json);

            BuildModel loaded = TestParts.CreateModel();
            BuildSerializer.ApplyTo(loaded, BuildSerializer.FromJson(json).File);
            PlacedPart hinge = loaded.Parts.First(p => p.PartId == TestParts.Hinge);
            PartDefinition definition = HingeDefinition();
            Assert.AreEqual(120f, hinge.Config.GetFloat(definition, "speed"));
            Assert.IsFalse(hinge.Config.GetBool(definition, "centre"));
            Assert.AreEqual("<Gamepad>/buttonEast", hinge.Config.GetBinding(definition, "plus"));
            Assert.IsTrue(loaded.Parts.First(p => p.PartId == TestParts.Block).Config.IsEmpty);
        }
    }

    public class JointWeldingTests
    {
        [Test]
        public void PartOnHingeTop_IsSeparateGroup_JoinedByAJoint()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));                   // base block
            PlacedPart hinge = TestParts.NewPart(model, new Vector3Int(0, 1, 0), TestParts.Hinge); // top face points up
            model.TryAdd(hinge);
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 2, 0)));                   // swinging block

            WeldResult weld = PartConnectivity.Weld(model);
            Assert.AreEqual(2, weld.Groups.Count);
            Assert.AreEqual(1, weld.Joints.Count);
            Assert.AreEqual(hinge.Id, weld.Joints[0].Joint.Id);
            Assert.AreEqual(weld.GroupOf[hinge.Id], weld.Joints[0].BaseGroup);
            Assert.AreNotEqual(weld.Joints[0].BaseGroup, weld.Joints[0].AttachedGroup);
        }

        [Test]
        public void HingeSides_StillWeld()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 1, 0), TestParts.Hinge));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 1, 0))); // beside it
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0))); // below it
            Assert.AreEqual(1, PartConnectivity.Weld(model).Groups.Count);
        }

        [Test]
        public void RotatedHinge_MovesThroughItsRotatedTop()
        {
            BuildModel model = TestParts.CreateModel();
            byte sideways = PartRotations.Rotate(PartRotations.Identity, new Vector3(0, 0, 1)); // top now points along X
            PlacedPart hinge = TestParts.NewPart(model, new Vector3Int(0, 0, 0), TestParts.Hinge, sideways);
            model.TryAdd(hinge);
            Vector3Int top = PartConnectivity.TopDirection(hinge);
            Assert.AreEqual(1, Mathf.Abs(top.x));

            model.TryAdd(TestParts.NewPart(model, top));               // on the moving face
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 1, 0))); // on a fixed face
            WeldResult weld = PartConnectivity.Weld(model);
            Assert.AreEqual(2, weld.Groups.Count);
            Assert.AreEqual(1, weld.Joints.Count);
        }

        [Test]
        public void JointLockedByAnotherConnection_IsIgnored()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0), TestParts.Hinge));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 1, 0))); // on top
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 0, 0))); // beside the hinge...
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(1, 1, 0))); // ...and up to the top block: a rigid loop

            WeldResult weld = PartConnectivity.Weld(model);
            Assert.AreEqual(1, weld.Groups.Count);
            Assert.AreEqual(0, weld.Joints.Count);
        }
    }
}
