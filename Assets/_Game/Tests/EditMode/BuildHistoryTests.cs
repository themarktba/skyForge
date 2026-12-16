using NUnit.Framework;
using SkyForge.Building;
using UnityEngine;

namespace SkyForge.Tests
{
    public class BuildHistoryTests
    {
        [Test]
        public void UndoPlace_RemovesPart_RedoRestoresSameId()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            PlacedPart part = TestParts.NewPart(model, Vector3Int.zero);

            history.Execute(new PlacePartCommand(part));
            history.Undo();
            Assert.AreEqual(0, model.Count);

            history.Redo();
            Assert.IsTrue(model.TryGetPart(part.Id, out _));
        }

        [Test]
        public void UndoDelete_RestoresPartWithItsColour()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            PlacedPart part = TestParts.NewPart(model, Vector3Int.zero).WithColor(new Color32(10, 20, 30, 255));
            history.Execute(new PlacePartCommand(part));

            history.Execute(new RemovePartCommand(part.Id));
            Assert.AreEqual(0, model.Count);

            history.Undo();
            Assert.IsTrue(model.TryGetPart(part.Id, out PlacedPart restored));
            Assert.AreEqual(new Color32(10, 20, 30, 255), restored.Color);
        }

        [Test]
        public void UndoPaint_RestoresPreviousColour()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            PlacedPart part = TestParts.NewPart(model, Vector3Int.zero);
            history.Execute(new PlacePartCommand(part));

            history.Execute(new PaintPartCommand(part.Id, new Color32(255, 0, 0, 255)));
            history.Undo();
            model.TryGetPart(part.Id, out PlacedPart current);
            Assert.AreEqual(part.Color, current.Color);
        }

        [Test]
        public void NewAction_ClearsRedo()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            history.Execute(new PlacePartCommand(TestParts.NewPart(model, new Vector3Int(0, 0, 0))));
            history.Undo();
            Assert.IsTrue(history.CanRedo);

            history.Execute(new PlacePartCommand(TestParts.NewPart(model, new Vector3Int(1, 0, 0))));
            Assert.IsFalse(history.CanRedo);
        }

        [Test]
        public void InvalidCommand_IsNotRecorded()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            Assert.IsFalse(history.Execute(new RemovePartCommand(12345)));
            Assert.IsFalse(history.CanUndo);
        }

        [Test]
        public void History_KeepsOnlyCapacitySteps()
        {
            BuildModel model = TestParts.CreateModel(maxParts: 500);
            var history = new BuildHistory(model, capacity: 50);
            for (int i = 0; i < 60; i++)
            {
                var cell = new Vector3Int(i % 8 - 4, i / 64, (i / 8) % 8 - 4);
                Assert.IsTrue(history.Execute(new PlacePartCommand(TestParts.NewPart(model, cell))), $"step {i}");
            }
            Assert.AreEqual(50, history.UndoCount);

            int undone = 0;
            while (history.Undo()) undone++;
            Assert.AreEqual(50, undone);
            Assert.AreEqual(10, model.Count); // the 10 oldest steps can no longer be undone
        }
    }
}
