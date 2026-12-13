using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SkyForge.Missions;
using UnityEngine;

namespace SkyForge.Tests
{
    public class MissionTests
    {
        private static MissionDefinition Mission(string id = "test", int reward = 100) =>
            new MissionDefinition(id, "Test", "", reward, ObstacleCourseLayout.FirstCourse());

        [Test]
        public void Win_PaysTheFirstTimeOnly_AndKeepsTheBestTime()
        {
            var progress = new MissionProgress();
            MissionDefinition mission = Mission();

            Assert.AreEqual(100, progress.RecordWin(mission, 30f));
            Assert.AreEqual(100, progress.Coins);
            Assert.IsTrue(progress.IsCompleted("test"));

            Assert.AreEqual(0, progress.RecordWin(mission, 25f), "no coins for doing it again");
            Assert.AreEqual(100, progress.Coins);
            Assert.AreEqual(25f, progress.BestTime("test"), "a faster time is kept");
            progress.RecordWin(mission, 40f);
            Assert.AreEqual(25f, progress.BestTime("test"), "a slower one isn't");
        }

        [Test]
        public void Progress_SurvivesSavingAndLoading()
        {
            var progress = new MissionProgress();
            progress.RecordWin(Mission("a", 100), 12.5f);
            progress.RecordWin(Mission("b", 50), 40f);

            string path = Path.Combine(Path.GetTempPath(), $"skyforge-progress-{System.Guid.NewGuid():N}.json");
            try
            {
                var store = new MissionProgressStore(path);
                store.Save(progress);
                MissionProgress loaded = store.Load();
                Assert.AreEqual(150, loaded.Coins);
                Assert.IsTrue(loaded.IsCompleted("a") && loaded.IsCompleted("b"));
                Assert.AreEqual(12.5f, loaded.BestTime("a"), 0.001f);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void BrokenOrMissingProgress_StartsFresh()
        {
            Assert.AreEqual(0, MissionProgress.FromJson("").Coins);
            Assert.AreEqual(0, MissionProgress.FromJson("{ not json").Coins);
            Assert.AreEqual(0, MissionProgress.FromJson("{\"coins\": -50}").Coins, "never below zero");
            Assert.AreEqual(0, new MissionProgressStore(Path.Combine(Path.GetTempPath(), "no-such-file-skyforge.json")).Load().Coins);
        }

        [Test]
        public void Spike_TouchedFromTheSide_NotFromFarAwayOrHighAbove()
        {
            var spike = new Vector3(0f, 0f, 10f);
            Assert.IsTrue(ObstacleCourseLayout.TouchesSpike(new Vector3(0.8f, 0.5f, 10f), 0.5f, spike), "a wheel right next to it");
            Assert.IsFalse(ObstacleCourseLayout.TouchesSpike(new Vector3(1.5f, 0.5f, 10f), 0.5f, spike), "a wheel a hand's width away");
            Assert.IsFalse(ObstacleCourseLayout.TouchesSpike(new Vector3(0f, 2f, 10f), 0.5f, spike), "jumping over it");
        }

        [Test]
        public void Falling_AndFinishing()
        {
            ObstacleCourseLayout layout = ObstacleCourseLayout.FirstCourse();
            Assert.IsFalse(ObstacleCourseLayout.HasFallen(new Vector3(0f, 0.5f, 70f)), "flying over the gap is fine");
            Assert.IsTrue(ObstacleCourseLayout.HasFallen(new Vector3(0f, -3f, 70f)), "down in the gap");

            Assert.IsFalse(layout.IsPastFinish(new Vector3(0f, 0.5f, layout.FinishZ - 1f)));
            Assert.IsTrue(layout.IsPastFinish(new Vector3(0f, 0.5f, layout.FinishZ + 0.5f)));
        }

        [Test]
        public void FirstCourse_EveryRowOfSpikesLeavesAWayThrough()
        {
            ObstacleCourseLayout layout = ObstacleCourseLayout.FirstCourse();
            var rows = new Dictionary<float, List<float>>();
            foreach (Vector3 spike in layout.Spikes)
            {
                if (!rows.TryGetValue(spike.z, out List<float> xs)) rows[spike.z] = xs = new List<float>();
                xs.Add(spike.x);
            }
            Assert.GreaterOrEqual(rows.Count, 3, "three rows to steer through");

            float half = layout.Width * 0.5f;
            foreach (List<float> xs in rows.Values)
            {
                // Widest free stretch between the walls and the spikes (spikes are SpikeWidth wide).
                xs.Sort();
                float widest = 0f, left = -half;
                foreach (float x in xs)
                {
                    widest = Mathf.Max(widest, x - ObstacleCourseLayout.SpikeWidth * 0.5f - left);
                    left = x + ObstacleCourseLayout.SpikeWidth * 0.5f;
                }
                widest = Mathf.Max(widest, half - left);
                Assert.GreaterOrEqual(widest, 3.5f, "room for a 3 m wide car");
            }
        }

        [Test]
        public void Catalog_HasTheObstacleCourse()
        {
            MissionDefinition mission = MissionCatalog.Find("obstacle-course");
            Assert.IsNotNull(mission);
            Assert.Greater(mission.Reward, 0);
        }
    }
}
