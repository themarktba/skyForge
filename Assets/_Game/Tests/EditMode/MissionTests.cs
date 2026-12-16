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

        [Test]
        public void Catalog_HasThreeMissions_WithDifferentIds()
        {
            Assert.AreEqual(3, MissionCatalog.All.Count);
            Assert.IsNotNull(MissionCatalog.Find("hoop-run"));
            Assert.IsNotNull(MissionCatalog.Find("buoy-slalom"));
            var ids = new HashSet<string>();
            foreach (MissionDefinition mission in MissionCatalog.All) Assert.IsTrue(ids.Add(mission.Id), mission.Id);
        }

        // ---------- Gates (rings and buoys) ----------

        private static readonly GateCourseLayout.Gate Ring =
            new GateCourseLayout.Gate(new Vector3(0f, 20f, 100f), Vector3.forward, 5f, 5f, round: true);

        [Test]
        public void Ring_CountsOnlyWhenGoingThroughItsMiddleForwards()
        {
            Assert.IsTrue(GateCourseLayout.CrossesGate(new Vector3(0f, 20f, 99f), new Vector3(0f, 20f, 101f), Ring), "straight through");
            Assert.IsTrue(GateCourseLayout.CrossesGate(new Vector3(3f, 23f, 99f), new Vector3(3f, 23f, 101f), Ring), "near the edge");
            Assert.IsFalse(GateCourseLayout.CrossesGate(new Vector3(4f, 24f, 99f), new Vector3(4f, 24f, 101f), Ring), "the corner is outside a ring");
            Assert.IsFalse(GateCourseLayout.CrossesGate(new Vector3(0f, 20f, 101f), new Vector3(0f, 20f, 99f), Ring), "backwards");
            Assert.IsFalse(GateCourseLayout.CrossesGate(new Vector3(0f, 20f, 90f), new Vector3(0f, 20f, 95f), Ring), "not there yet");
        }

        [Test]
        public void SquareGate_UsesWidthAndHeight()
        {
            var gate = new GateCourseLayout.Gate(Vector3.zero, Vector3.right, 4f, 3f, round: false); // facing +X: sideways is Z
            Assert.IsTrue(GateCourseLayout.CrossesGate(new Vector3(-1f, 0f, -3.5f), new Vector3(1f, 0f, -3.5f), gate));
            Assert.IsFalse(GateCourseLayout.CrossesGate(new Vector3(-1f, 0f, 4.5f), new Vector3(1f, 0f, 4.5f), gate), "outside the buoys");
        }

        private static VehicleSnapshot At(Vector3 seat, float lowest)
        {
            var vehicle = new VehicleSnapshot { Seat = seat, Lowest = lowest };
            vehicle.Balls.Add((seat, 0.5f));
            return vehicle;
        }

        /// <summary>Flies the seat straight through every gate, one step before and after each.</summary>
        private static Verdict FlyThroughAll(GateCourseLayout layout, MissionRun run)
        {
            Verdict verdict = Verdict.Going;
            foreach (GateCourseLayout.Gate gate in layout.Gates)
            {
                foreach (float step in new[] { -1f, 1f })
                {
                    Vector3 point = gate.Centre + gate.Forward * step;
                    verdict = layout.Check(run, At(point, point.y - 1f), 0.02f);
                    if (verdict.Result != Verdict.Outcome.Going) return verdict;
                }
            }
            return verdict;
        }

        [Test]
        public void HoopRun_AllRingsInOrder_Wins()
        {
            GateCourseLayout layout = GateCourseLayout.HoopRun();
            var run = new MissionRun();
            Assert.AreEqual("Ring 1 of 8", layout.Status(run));
            Assert.AreEqual(Verdict.Outcome.Won, FlyThroughAll(layout, run).Result);
        }

        [Test]
        public void HoopRun_SkippingARing_DoesNotCount()
        {
            GateCourseLayout layout = GateCourseLayout.HoopRun();
            var run = new MissionRun();
            GateCourseLayout.Gate second = layout.Gates[1];
            layout.Check(run, At(second.Centre - second.Forward, 20f), 0.02f);
            layout.Check(run, At(second.Centre + second.Forward, 20f), 0.02f);
            Assert.AreEqual(0, run.NextGate, "ring 2 before ring 1 doesn't count");
        }

        [Test]
        public void HoopRun_GroundIsFineOnTheRunway_ButACrashElsewhere()
        {
            GateCourseLayout layout = GateCourseLayout.HoopRun();
            Assert.AreEqual(Verdict.Outcome.Going, layout.Check(new MissionRun(), At(layout.Start + Vector3.up, 0f), 0.02f).Result);
            Verdict crash = layout.Check(new MissionRun(), At(new Vector3(-150f, 1f, 0f), 0f), 0.02f);
            Assert.AreEqual(Verdict.Outcome.Failed, crash.Result);
            Assert.AreEqual(Verdict.Outcome.Going, layout.Check(new MissionRun(), At(new Vector3(-150f, 20f, 0f), 19f), 0.02f).Result, "flying");
        }

        [Test]
        public void HoopRun_RunningOutOfTime_Fails()
        {
            GateCourseLayout layout = GateCourseLayout.HoopRun();
            var run = new MissionRun { Time = layout.TimeLimit + 0.1f };
            Assert.AreEqual(Verdict.Outcome.Failed, layout.Check(run, At(new Vector3(-150f, 20f, 0f), 19f), 0.02f).Result);
        }

        [Test]
        public void HoopRun_RingsAreAboveTheGroundAndInsideTheWorld()
        {
            foreach (GateCourseLayout.Gate gate in GateCourseLayout.HoopRun().Gates)
            {
                Assert.Greater(gate.Centre.y - GateCourseLayout.RingRadius, 5f);
                Assert.Less(Mathf.Abs(gate.Centre.x), 480f);
                Assert.Less(Mathf.Abs(gate.Centre.z), 480f);
            }
        }

        [Test]
        public void BuoySlalom_AllGates_Wins_AndEveryBuoyIsInTheLake()
        {
            GateCourseLayout layout = GateCourseLayout.BuoySlalom();
            Assert.AreEqual(Verdict.Outcome.Won, FlyThroughAll(layout, new MissionRun()).Result);
            Assert.AreEqual(layout.Gates.Count * 2, layout.Buoys.Count);
            foreach (Vector3 buoy in layout.Buoys) Assert.IsTrue(layout.Lake.Contains(new Vector2(buoy.x, buoy.z)), buoy.ToString());
            Assert.IsTrue(layout.Lake.Contains(new Vector2(layout.Start.x, layout.Start.z)), "starts on the water");
        }

        [Test]
        public void BuoySlalom_SinkingForFiveSeconds_Fails()
        {
            GateCourseLayout layout = GateCourseLayout.BuoySlalom();
            var run = new MissionRun();
            Vector3 under = layout.Start + Vector3.down;
            Verdict verdict = Verdict.Going;
            for (int i = 0; i < 100 && verdict.Result == Verdict.Outcome.Going; i++) verdict = layout.Check(run, At(under, under.y), 0.02f); // 2 s
            Assert.AreEqual(Verdict.Outcome.Going, verdict.Result, "2 s under water is still fine");
            for (int i = 0; i < 200 && verdict.Result == Verdict.Outcome.Going; i++) verdict = layout.Check(run, At(under, under.y), 0.02f); // 4 s more
            Assert.AreEqual(Verdict.Outcome.Failed, verdict.Result);
            Assert.AreEqual("Your boat sank.", verdict.Reason);
        }

        [Test]
        public void BuoySlalom_HittingABuoyOrLeavingTheLake_Fails()
        {
            GateCourseLayout layout = GateCourseLayout.BuoySlalom();
            Vector3 buoy = layout.Buoys[0];
            Assert.AreEqual("You hit a buoy.", layout.Check(new MissionRun(), At(buoy + Vector3.right * 0.8f, buoy.y), 0.02f).Reason);
            Assert.AreEqual("You left the lake.", layout.Check(new MissionRun(), At(new Vector3(0f, 0.5f, 60f), 0f), 0.02f).Reason);
            Assert.AreEqual(Verdict.Outcome.Going, layout.Check(new MissionRun(), At(layout.Start + Vector3.up * 0.5f, layout.Start.y), 0.02f).Result);
        }
    }
}
