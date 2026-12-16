using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Saving;
using UnityEngine;

namespace SkyForge.Tests
{
    public class BuildSerializerTests
    {
        /// <summary>A small build with different parts, rotations and colours (incl. a transparent one).</summary>
        private static BuildModel CreateSampleBuild()
        {
            BuildModel model = TestParts.CreateModel();
            byte turned = PartRotations.Rotate(PartRotations.Identity, Vector3.up);
            byte upsideDown = PartRotations.Rotate(PartRotations.Identity, Vector3.right, 2);

            model.TryAdd(new PlacedPart(model.AllocateId(), TestParts.Block, new Vector3Int(0, 0, 0), 0, new Color32(230, 230, 230, 255)));
            model.TryAdd(new PlacedPart(model.AllocateId(), TestParts.Block, new Vector3Int(0, 1, 0), turned, new Color32(214, 64, 56, 255)));
            model.TryAdd(new PlacedPart(model.AllocateId(), TestParts.Block, new Vector3Int(-4, 7, 3), upsideDown, new Color32(1, 2, 3, 128)));
            model.TryAdd(new PlacedPart(model.AllocateId(), TestParts.Long, new Vector3Int(2, 0, -3), 0, new Color32(70, 140, 220, 255)));
            return model;
        }

        /// <summary>Everything that matters about a part, minus its runtime id.</summary>
        private static List<(string, Vector3Int, byte, Color32)> Snapshot(BuildModel model)
        {
            return model.Parts
                .OrderBy(p => p.Cell.x).ThenBy(p => p.Cell.y).ThenBy(p => p.Cell.z)
                .Select(p => (p.PartId, p.Cell, p.Rotation, p.Color))
                .ToList();
        }

        private static BuildSaveFile RoundTrip(BuildModel source, BuildModel target, out List<SkippedPart> skipped)
        {
            string json = BuildSerializer.ToJson(BuildSerializer.CreateSave(source, "Test"));
            ParseResult parsed = BuildSerializer.FromJson(json);
            Assert.IsTrue(parsed.Success, parsed.Error);
            skipped = BuildSerializer.ApplyTo(target, parsed.File);
            return parsed.File;
        }

        [Test]
        public void SaveThenLoad_RestoresIdenticalBuild()
        {
            BuildModel original = CreateSampleBuild();
            BuildModel loaded = TestParts.CreateModel();

            RoundTrip(original, loaded, out List<SkippedPart> skipped);

            Assert.IsEmpty(skipped);
            CollectionAssert.AreEqual(Snapshot(original), Snapshot(loaded));
        }

        [Test]
        public void SaveLoadSave_ProducesSamePartData()
        {
            BuildModel original = CreateSampleBuild();
            BuildModel loaded = TestParts.CreateModel();
            RoundTrip(original, loaded, out _);

            // Compare the parts JSON only (the timestamp differs between saves).
            string first = JsonUtility.ToJson(new PartsOnly { parts = BuildSerializer.CreateSave(original, "A").parts });
            string second = JsonUtility.ToJson(new PartsOnly { parts = BuildSerializer.CreateSave(loaded, "A").parts });
            Assert.AreEqual(first, second);
        }

        [System.Serializable]
        private class PartsOnly
        {
            public List<PartSave> parts;
        }

        [Test]
        public void EmptyBuild_RoundTrips()
        {
            BuildModel loaded = TestParts.CreateModel();
            BuildSaveFile file = RoundTrip(TestParts.CreateModel(), loaded, out _);
            Assert.AreEqual(0, file.parts.Count);
            Assert.AreEqual(0, loaded.Count);
        }

        [Test]
        public void Json_ContainsVersionAndReadableFields()
        {
            string json = BuildSerializer.ToJson(BuildSerializer.CreateSave(CreateSampleBuild(), "My Car"));
            StringAssert.Contains("\"formatVersion\": 1", json);
            StringAssert.Contains("\"name\": \"My Car\"", json);
            StringAssert.Contains("\"partId\": \"block\"", json);
            StringAssert.Contains("\"gridPosition\"", json);
            StringAssert.Contains("\"color\": \"#D64038\"", json);
            StringAssert.Contains("\"settings\"", json);
            StringAssert.Contains("\"keybinds\"", json);
        }

        [Test]
        public void Load_ReplacesExistingParts()
        {
            BuildModel target = TestParts.CreateModel();
            target.TryAdd(TestParts.NewPart(target, new Vector3Int(3, 3, 3)));

            RoundTrip(CreateSampleBuild(), target, out _);

            Assert.IsFalse(target.TryGetPartAt(new Vector3Int(3, 3, 3), out _));
            Assert.AreEqual(4, target.Count);
        }

        [Test]
        public void Load_AssignsFreshUniqueIds()
        {
            BuildModel target = TestParts.CreateModel();
            RoundTrip(CreateSampleBuild(), target, out _);
            var ids = target.Parts.Select(p => p.Id).ToList();
            Assert.AreEqual(ids.Count, ids.Distinct().Count());
            Assert.IsTrue(target.TryAdd(TestParts.NewPart(target, new Vector3Int(1, 1, 1)))); // next id still free
        }

        [Test]
        public void UnknownAndInvalidParts_AreSkipped_RestStillLoads()
        {
            var file = new BuildSaveFile { formatVersion = 1 };
            file.parts.Add(new PartSave { partId = "block", gridPosition = new Vector3Int(0, 0, 0) });
            file.parts.Add(new PartSave { partId = "laser-shark", gridPosition = new Vector3Int(1, 0, 0) });
            file.parts.Add(new PartSave { partId = "block", gridPosition = new Vector3Int(0, 0, 0) });  // overlap
            file.parts.Add(new PartSave { partId = "block", gridPosition = new Vector3Int(99, 0, 0) }); // outside
            file.parts.Add(new PartSave { partId = "block", gridPosition = new Vector3Int(2, 0, 0), rotation = 40 });

            BuildModel target = TestParts.CreateModel();
            List<SkippedPart> skipped = BuildSerializer.ApplyTo(target, file);

            Assert.AreEqual(1, target.Count);
            Assert.AreEqual(4, skipped.Count);
            StringAssert.Contains("unknown", skipped[0].Reason);
            StringAssert.Contains("overlaps", skipped[1].Reason);
            StringAssert.Contains("outside", skipped[2].Reason);
            StringAssert.Contains("rotation", skipped[3].Reason);
        }

        [Test]
        public void PartLimit_IsRespectedWhenLoading()
        {
            BuildModel small = TestParts.CreateModel(maxParts: 2);
            BuildSerializer.ApplyTo(small, BuildSerializer.CreateSave(CreateSampleBuild(), "Big"));
            Assert.AreEqual(2, small.Count);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("this is not json")]
        [TestCase("{\"hello\": 1}")]
        [TestCase("{\"formatVersion\": 0, \"parts\": []}")]
        public void BadFiles_FailWithMessage_InsteadOfThrowing(string json)
        {
            ParseResult result = BuildSerializer.FromJson(json);
            Assert.IsFalse(result.Success);
            Assert.IsNotEmpty(result.Error);
        }

        [Test]
        public void NewerFormat_IsRefused()
        {
            ParseResult result = BuildSerializer.FromJson("{\"formatVersion\": 999, \"parts\": []}");
            Assert.IsFalse(result.Success);
            StringAssert.Contains("newer version", result.Error);
        }

        [Test]
        public void MissingOptionalFields_GetDefaults()
        {
            ParseResult result = BuildSerializer.FromJson(
                "{\"formatVersion\": 1, \"parts\": [{\"partId\": \"block\", \"gridPosition\": {\"x\": 1, \"y\": 0, \"z\": 1}}]}");
            Assert.IsTrue(result.Success, result.Error);

            BuildModel target = TestParts.CreateModel();
            BuildSerializer.ApplyTo(target, result.File);
            Assert.IsTrue(target.TryGetPartAt(new Vector3Int(1, 0, 1), out PlacedPart part));
            Assert.AreEqual(0, part.Rotation);
        }

        [TestCase("#E6E6E6", 230, 230, 230, 255)]
        [TestCase("#01020380", 1, 2, 3, 128)]
        [TestCase("nonsense", 255, 255, 255, 255)]
        [TestCase(null, 255, 255, 255, 255)]
        public void HexColours_Parse(string hex, int r, int g, int b, int a)
        {
            Assert.AreEqual(new Color32((byte)r, (byte)g, (byte)b, (byte)a), BuildSerializer.HexToColor(hex));
        }

        [Test]
        public void SettingsAndKeybinds_SurviveJson()
        {
            var file = new BuildSaveFile { formatVersion = 1 };
            var part = new PartSave { partId = "block" };
            part.settings.Add(new SettingSave { key = "power", value = "2.5" });
            part.keybinds.Add(new KeybindSave { action = "thrust", binding = "<Keyboard>/space" });
            file.parts.Add(part);

            ParseResult parsed = BuildSerializer.FromJson(BuildSerializer.ToJson(file));
            Assert.IsTrue(parsed.Success, parsed.Error);
            PartSave loaded = parsed.File.parts[0];
            Assert.AreEqual("power", loaded.settings[0].key);
            Assert.AreEqual("2.5", loaded.settings[0].value);
            Assert.AreEqual("<Keyboard>/space", loaded.keybinds[0].binding);
        }
    }
}
