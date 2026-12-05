using System.IO;
using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Saving;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>Real file round-trips, in a throwaway temp folder.</summary>
    public class BuildStorageTests
    {
        private string folder;
        private BuildStorage storage;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "SkyForgeTests_" + System.Guid.NewGuid().ToString("N"));
            storage = new BuildStorage(folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        [Test]
        public void WriteReadListDelete()
        {
            Assert.IsEmpty(storage.List()); // folder doesn't even exist yet

            storage.Write("Car", "{\"a\":1}");
            storage.Write("Plane", "{\"b\":2}");
            CollectionAssert.AreEquivalent(new[] { "Car", "Plane" }, storage.List());
            Assert.AreEqual("{\"a\":1}", storage.Read("Car"));

            storage.Write("Car", "{\"a\":2}"); // overwrite
            Assert.AreEqual("{\"a\":2}", storage.Read("Car"));
            Assert.AreEqual(2, storage.List().Count);
            Assert.IsFalse(File.Exists(storage.PathFor("Car") + ".tmp"));

            Assert.IsTrue(storage.Delete("Car"));
            Assert.IsFalse(storage.Delete("Car"));
            CollectionAssert.AreEqual(new[] { "Plane" }, storage.List());
        }

        [TestCase("My Car", "My Car")]
        [TestCase("  spaced  ", "spaced")]
        [TestCase("a/b\\c:d*e?f", "a_b_c_d_e_f")]
        [TestCase("dots...", "dots")]
        [TestCase("", "Untitled")]
        [TestCase("///", "___")]
        [TestCase("Árvíztűrő tükörfúrógép", "Árvíztűrő tükörfúrógép")]
        public void Names_AreMadeSafe(string input, string expected)
        {
            Assert.AreEqual(expected, BuildStorage.MakeSafeName(input));
        }

        [Test]
        public void LongNames_AreShortened()
        {
            Assert.AreEqual(60, BuildStorage.MakeSafeName(new string('x', 200)).Length);
        }

        [Test]
        public void Library_SaveClearLoad_RestoresBuild_AndClearsUndo()
        {
            BuildModel model = TestParts.CreateModel();
            var history = new BuildHistory(model);
            var library = new BuildLibrary(model, history, storage);

            history.Execute(new PlacePartCommand(TestParts.NewPart(model, new Vector3Int(0, 0, 0))));
            history.Execute(new PlacePartCommand(TestParts.NewPart(model, new Vector3Int(0, 1, 0))));

            BuildLibrary.Result saved = library.Save("Tower");
            Assert.IsTrue(saved.Success, saved.Message);
            Assert.AreEqual("Tower", saved.Name);

            library.NewBuild();
            Assert.AreEqual(0, model.Count);

            BuildLibrary.Result loaded = library.Load("Tower");
            Assert.IsTrue(loaded.Success, loaded.Message);
            Assert.AreEqual(2, model.Count);
            Assert.IsTrue(model.TryGetPartAt(new Vector3Int(0, 1, 0), out _));
            Assert.IsFalse(history.CanUndo);
        }

        [Test]
        public void Library_EmptyBuild_IsNotSaved()
        {
            var library = new BuildLibrary(TestParts.CreateModel(), null, storage);
            Assert.IsFalse(library.Save("Nothing").Success);
            Assert.IsEmpty(storage.List());
        }

        [Test]
        public void Library_MissingOrCorruptFile_ReportsError_AndKeepsCurrentBuild()
        {
            BuildModel model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, Vector3Int.zero));
            var library = new BuildLibrary(model, null, storage);

            Assert.IsFalse(library.Load("does not exist").Success);

            storage.Write("Broken", "{ not json");
            BuildLibrary.Result result = library.Load("Broken");
            Assert.IsFalse(result.Success);
            Assert.AreEqual(1, model.Count); // a bad file must not wipe what you were building
        }
    }
}
