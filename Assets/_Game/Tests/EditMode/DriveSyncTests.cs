using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkyForge.Networking;
using SkyForge.Vehicles;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>Co-op driving: the message format, the smoothing on guests, and who sits where.</summary>
    public class DriveSyncTests
    {
        // ---------- Controls ----------

        [Test]
        public void DriveInput_KeysAreBits()
        {
            var input = new DriveInput();
            input.SetKey(0, true);
            input.SetKey(63, true);
            input.SetKey(64, true); // out of range: ignored
            Assert.IsTrue(input.IsKeyDown(0));
            Assert.IsTrue(input.IsKeyDown(63));
            Assert.IsFalse(input.IsKeyDown(1));
            Assert.IsFalse(input.IsKeyDown(-1));
            input.SetKey(0, false);
            Assert.IsFalse(input.IsKeyDown(0));
        }

        [Test]
        public void Wire_InputSurvivesTheTrip()
        {
            var input = new DriveInput { Throttle = 1f, Steer = -0.5f, Brake = 1f, ResetCount = 7 };
            input.SetKey(3, true);
            input.SetKey(40, true);
            Assert.IsTrue(DriveWire.DecodeInput(DriveWire.EncodeInput(12, input), out int spawn, out DriveInput back));
            Assert.AreEqual(12, spawn);
            Assert.AreEqual(1f, back.Throttle, 0.01f);
            Assert.AreEqual(-0.5f, back.Steer, 0.01f);
            Assert.AreEqual(1f, back.Brake, 0.01f);
            Assert.AreEqual(7, back.ResetCount);
            Assert.AreEqual(input.Keys, back.Keys);
        }

        // ---------- State messages ----------

        private static DriveState MakeState(int bodies, int tick = 5)
        {
            var state = new DriveState { SpawnId = 3, Tick = tick, Time = 12.5f, TotalBodies = bodies };
            for (int i = 0; i < bodies; i++)
                state.Poses.Add(new BodyPose(new Vector3(i, i * 0.5f, -i), Quaternion.Euler(i * 7f, i * 13f, i * 3f)));
            state.Inputs.Add(new DriveInput { Throttle = 0.5f, ResetCount = 2 });
            state.Inputs.Add(new DriveInput { Steer = -1f });
            state.Seats.Add((17, 0UL));
            state.Seats.Add((1000003, 2UL));
            return state;
        }

        [Test]
        public void Wire_StateSurvivesTheTrip()
        {
            DriveState sent = MakeState(10);
            List<byte[]> chunks = DriveWire.EncodeState(sent);
            Assert.AreEqual(1, chunks.Count);
            DriveState got = DriveWire.DecodeState(chunks[0]);

            Assert.AreEqual(3, got.SpawnId);
            Assert.AreEqual(5, got.Tick);
            Assert.AreEqual(12.5f, got.Time);
            Assert.AreEqual(10, got.TotalBodies);
            Assert.AreEqual(10, got.Poses.Count);
            for (int i = 0; i < 10; i++)
            {
                Assert.AreEqual(sent.Poses[i].Position, got.Poses[i].Position);
                Assert.Less(Quaternion.Angle(sent.Poses[i].Rotation, got.Poses[i].Rotation), 0.1f, "rotation packed into 16 bits stays accurate");
            }
            Assert.AreEqual(2, got.Inputs.Count);
            Assert.AreEqual(0.5f, got.Inputs[0].Throttle, 0.01f);
            Assert.AreEqual(2, got.Inputs[0].ResetCount);
            CollectionAssert.AreEqual(sent.Seats, got.Seats);
        }

        [Test]
        public void Wire_BigVehiclesAreSplit()
        {
            DriveState sent = MakeState(500);
            List<byte[]> chunks = DriveWire.EncodeState(sent);
            Assert.Greater(chunks.Count, 1);
            var bodies = new List<BodyPose>();
            foreach (byte[] chunk in chunks)
            {
                Assert.LessOrEqual(chunk.Length, BuildWire.MaxChunkBytes);
                DriveState part = DriveWire.DecodeState(chunk);
                Assert.AreEqual(bodies.Count, part.FirstBody);
                bodies.AddRange(part.Poses);
            }
            Assert.AreEqual(500, bodies.Count);
            Assert.AreEqual(sent.Poses[499].Position, bodies[499].Position);
            Assert.AreEqual(2, DriveWire.DecodeState(chunks[0]).Inputs.Count, "controls come with the first piece");
            Assert.AreEqual(0, DriveWire.DecodeState(chunks[1]).Inputs.Count);
        }

        [Test]
        public void Wire_BrokenStateIsIgnored()
        {
            byte[] good = DriveWire.EncodeState(MakeState(3))[0];
            Assert.IsNull(DriveWire.DecodeState(good.Take(10).ToArray()));
            Assert.IsNull(DriveWire.DecodeState(new byte[0]));
        }

        // ---------- Smoothing ----------

        private static BodyPose[] One(Vector3 position) => new[] { new BodyPose(position, Quaternion.identity) };

        [Test]
        public void Interpolator_BlendsBetweenMessages()
        {
            var smooth = new PoseInterpolator { Delay = 0.1f };
            var poses = new BodyPose[1];
            var velocity = new Vector3[1];
            var spin = new Vector3[1];
            Assert.IsFalse(smooth.Sample(0.02f, poses, velocity, spin), "nothing yet");

            // The body moves 1 m every 0.04 s along x (25 m/s).
            for (int tick = 0; tick <= 5; tick++) smooth.Add(tick, tick * 0.04f, 0, One(new Vector3(tick, 0, 0)), 1);

            Assert.IsTrue(smooth.Sample(0.02f, poses, velocity, spin));
            // Shows 0.1 s behind the newest message (0.2 s): x = 0.1 / 0.04 = 2.5.
            Assert.AreEqual(0.1f, smooth.RenderTime, 0.001f);
            Assert.AreEqual(2.5f, poses[0].Position.x, 0.01f);
            Assert.AreEqual(25f, velocity[0].x, 0.01f);
        }

        [Test]
        public void Interpolator_HoldsTheLastPositionWhenMessagesStop()
        {
            var smooth = new PoseInterpolator { Delay = 0.1f };
            var poses = new BodyPose[1];
            var velocity = new Vector3[1];
            var spin = new Vector3[1];
            smooth.Add(0, 0f, 0, One(Vector3.zero), 1);
            smooth.Add(1, 0.04f, 0, One(Vector3.right), 1);
            smooth.Sample(0.02f, poses, velocity, spin);
            for (int i = 0; i < 10; i++) smooth.Sample(0.02f, poses, velocity, spin); // 0.2 s with no news
            Assert.AreEqual(1f, poses[0].Position.x, 0.001f);
        }

        [Test]
        public void Interpolator_JumpsIfFarBehind()
        {
            var smooth = new PoseInterpolator { Delay = 0.1f };
            var poses = new BodyPose[1];
            var velocity = new Vector3[1];
            var spin = new Vector3[1];
            smooth.Add(0, 0f, 0, One(Vector3.zero), 1);
            smooth.Sample(0.02f, poses, velocity, spin);
            smooth.Add(1, 5f, 0, One(Vector3.up), 1); // e.g. the window was in the background
            smooth.Sample(0.02f, poses, velocity, spin);
            Assert.AreEqual(4.9f, smooth.RenderTime, 0.001f);
        }

        [Test]
        public void Interpolator_FillsBodiesFromSplitMessages_AndGivesSpin()
        {
            var smooth = new PoseInterpolator { Delay = 0f };
            var poses = new BodyPose[2];
            var velocity = new Vector3[2];
            var spin = new Vector3[2];
            smooth.Add(0, 0f, 0, new[] { new BodyPose(Vector3.zero, Quaternion.identity) }, 2);
            smooth.Add(0, 0f, 1, new[] { new BodyPose(Vector3.one, Quaternion.identity) }, 2);
            smooth.Add(1, 0.5f, 0, new[] { new BodyPose(Vector3.zero, Quaternion.Euler(0, 90, 0)) }, 2);
            smooth.Add(1, 0.5f, 1, new[] { new BodyPose(Vector3.one, Quaternion.identity) }, 2);

            smooth.Sample(0f, poses, velocity, spin);
            Assert.AreEqual(Vector3.one, poses[1].Position);
            // 90 degrees in 0.5 s around +Y = pi radians per second.
            Assert.AreEqual(Mathf.PI, spin[0].y, 0.01f);
        }

        // ---------- Seats ----------

        [Test]
        public void Seats_FillInOrder_ExtraPlayersWatch()
        {
            var plan = new SeatPlan();
            plan.Reset(new[] { 30, 10, 20 }, new ulong[] { 0, 5, 2, 9 });
            Assert.AreEqual(10, plan.SeatOf(0), "the host gets the first seat placed");
            Assert.AreEqual(20, plan.SeatOf(5));
            Assert.AreEqual(30, plan.SeatOf(2));
            Assert.AreEqual(0, plan.SeatOf(9), "no seat left: watching");
        }

        [Test]
        public void Seats_LeavingFreesTheSeat_ForTheNextPlayer()
        {
            var plan = new SeatPlan();
            plan.Reset(new[] { 1, 2 }, new ulong[] { 0, 1 });
            plan.RemovePlayer(1);
            Assert.AreEqual(0, plan.SeatOf(1));
            Assert.AreEqual(2, plan.AddPlayer(7));
        }

        [Test]
        public void Seats_ChangeSeat_SkipsTakenOnes_AndWraps()
        {
            var plan = new SeatPlan();
            plan.Reset(new[] { 1, 2, 3, 4 }, new ulong[] { 0, 1 }); // 0 in seat 1, player 1 in seat 2
            Assert.AreEqual(3, plan.NextSeat(0), "seat 2 is taken");
            Assert.AreEqual(4, plan.NextSeat(0));
            Assert.AreEqual(1, plan.NextSeat(0), "wraps round");
            Assert.IsTrue(plan.TryGetOwner(2, out ulong owner) && owner == 1);
            Assert.IsFalse(plan.TryGetOwner(3, out _), "the old seat is free again");

            var full = new SeatPlan();
            full.Reset(new[] { 1, 2 }, new ulong[] { 0, 1 });
            Assert.AreEqual(1, full.NextSeat(0), "every other seat taken: stay");
        }
    }
}
