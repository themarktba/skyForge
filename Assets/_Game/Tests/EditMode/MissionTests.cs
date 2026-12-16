using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SkyForge.Missions;
using SkyForge.Parts;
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
        public void Catalog_HasFourMissions_WithDifferentIds()
        {
            Assert.AreEqual(4, MissionCatalog.All.Count);
            Assert.IsNotNull(MissionCatalog.Find("gap-jump"));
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

        // ---------- Gap Jump (levels, banned parts) ----------

        [Test]
        public void GapJump_EachLevelIsWider_AndPaysOnce()
        {
            MissionDefinition jump = MissionCatalog.Find("gap-jump");
            Assert.IsTrue(jump.HasLevels);
            Assert.AreEqual(4f, ObstacleCourseLayout.GapForLevel(1));
            Assert.AreEqual(7f, ObstacleCourseLayout.GapForLevel(2));
            Assert.AreEqual("7 m gap", jump.LevelText(2));

            var progress = new MissionProgress();
            Assert.AreEqual(0, progress.Level("gap-jump"));
            int first = progress.RecordLevel(jump, 1, 9f);
            Assert.AreEqual(jump.RewardFor(1), first);
            Assert.AreEqual(1, progress.Level("gap-jump"));
            Assert.AreEqual(0, progress.RecordLevel(jump, 1, 8f), "the same level again pays nothing");
            Assert.AreEqual(jump.RewardFor(2), progress.RecordLevel(jump, 2, 10f));
            Assert.AreEqual(2, progress.Level("gap-jump"));
            Assert.AreEqual(first + jump.RewardFor(2), progress.Coins);
            Assert.Greater(jump.RewardFor(2), jump.RewardFor(1), "harder levels pay more");
        }

        [Test]
        public void GapJump_TheGapIsBetweenTheRoads_AndTheFinishIsOnTheFarSide()
        {
            ObstacleCourseLayout layout = (ObstacleCourseLayout)MissionCatalog.Find("gap-jump").CourseFor(3);
            float gap = layout.Decks[1].StartZ - layout.Decks[0].EndZ;
            Assert.AreEqual(ObstacleCourseLayout.GapForLevel(3), gap, 0.01f);
            Assert.Greater(layout.FinishZ, layout.Decks[1].StartZ);
            Assert.Less(layout.FinishZ, layout.Decks[1].EndZ);
            Assert.IsTrue(ObstacleCourseLayout.HasFallen(new Vector3(0f, -layout.DeckHeight + 2f, layout.Decks[0].EndZ + 1f)),
                "a car sitting on the ground under the gap has fallen");
        }

        [Test]
        public void GapJump_ACarWedgedInTheGap_HasFallen()
        {
            var layout = (ObstacleCourseLayout)MissionCatalog.Find("gap-jump").CourseFor(1);
            float edge = layout.Decks[0].EndZ, landing = layout.Decks[1].StartZ;
            Vector3 wedged = new Vector3(0f, -2.3f, landing + 0.7f); // the seat stuck nose-down against the far wall
            Assert.IsFalse(ObstacleCourseLayout.HasFallen(wedged), "not deep enough for the old check");
            Assert.IsTrue(layout.IsBelowRoad(wedged));
            Assert.IsTrue(layout.IsBelowRoad(new Vector3(0f, -1f, (edge + landing) * 0.5f)), "sunk into the gap");
            Assert.IsFalse(layout.IsBelowRoad(new Vector3(0f, 1.2f, edge - 5f)), "driving on the run-up");
            Assert.IsFalse(layout.IsBelowRoad(new Vector3(0f, 0.5f, (edge + landing) * 0.5f)), "flying over the gap");
            Assert.IsFalse(layout.IsBelowRoad(new Vector3(0f, -0.3f, landing + 3f)), "landed on the lower road");
        }

        [Test]
        public void GapJump_SittingStillAtTheGap_FailsAfterThreeSeconds()
        {
            var layout = (ObstacleCourseLayout)MissionCatalog.Find("gap-jump").CourseFor(1);
            var run = new MissionRun();
            // Caught on the landing road's step: the seat looks fine, but the car doesn't move.
            Vector3 caught = layout.ToWorld(new Vector3(0f, 0f, layout.Decks[1].StartZ + 0.5f));
            Verdict verdict = Verdict.Going;
            for (int i = 0; i < 100; i++) verdict = layout.Check(run, At(caught, caught.y - 1f), 0.02f); // 2 s
            Assert.AreEqual(Verdict.Outcome.Going, verdict.Result, "2 s still is fine");
            for (int i = 0; i < 60 && verdict.Result == Verdict.Outcome.Going; i++) verdict = layout.Check(run, At(caught, caught.y - 1f), 0.02f);
            Assert.AreEqual(Verdict.Outcome.Failed, verdict.Result);
            Assert.AreEqual("You got stuck in the gap.", verdict.Reason);

            // Waiting still at the start of the run-up (far from the gap) is fine.
            var waiting = new MissionRun();
            Vector3 start = layout.StartWorld + Vector3.up;
            for (int i = 0; i < 500; i++) verdict = layout.Check(waiting, At(start, start.y - 1f), 0.02f);
            Assert.AreEqual(Verdict.Outcome.Going, verdict.Result);
        }

        [Test]
        public void GapJump_BansFlyingParts_Only()
        {
            MissionDefinition jump = MissionCatalog.Find("gap-jump");
            foreach (PartFunction flying in new[] { PartFunction.Propeller, PartFunction.Thruster, PartFunction.Helium, PartFunction.Wing, PartFunction.Flap })
                Assert.IsTrue(jump.Bans(flying), flying.ToString());
            foreach (PartFunction allowed in new[] { PartFunction.Wheel, PartFunction.Seat, PartFunction.Spring, PartFunction.Piston, PartFunction.None })
                Assert.IsFalse(jump.Bans(allowed), allowed.ToString());
            Assert.IsFalse(MissionCatalog.Find("obstacle-course").Bans(PartFunction.Propeller), "other missions ban nothing");
        }

        [Test]
        public void OldProgressFiles_LoadWithLevelZero()
        {
            MissionProgress progress = MissionProgress.FromJson("{\"coins\": 100, \"completed\": [{\"id\": \"gap-jump\", \"bestTime\": 5}]}");
            Assert.AreEqual(0, progress.Level("gap-jump"));
            Assert.AreEqual(100, progress.Coins);
        }
    }
}
