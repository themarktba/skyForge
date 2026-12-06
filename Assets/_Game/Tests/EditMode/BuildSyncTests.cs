using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Networking;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>
    /// Co-op building without a real network: a host and clients pass their messages through queues,
    /// so each test decides exactly when messages arrive (to create conflicts on purpose).
    /// </summary>
    public class BuildSyncTests
    {
        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Color32 Red = new Color32(220, 40, 40, 255);
        private static readonly Color32 Blue = new Color32(40, 80, 220, 255);

        private sealed class Client
        {
            public ulong Id;
            public BuildModel Model;
            public BuildHistory History;
            public BuildSyncClient Sync;
            public readonly Queue<byte[]> Inbox = new Queue<byte[]>();
            public int Replaced;
        }

        private sealed class FakeNetwork
        {
            public readonly BuildModel HostModel = TestParts.CreateModel(600);
            public readonly BuildHistory HostHistory;
            public readonly BuildSyncHost Host;
            public readonly List<Client> Clients = new List<Client>();
            private readonly Queue<(ulong from, byte[] data)> toHost = new Queue<(ulong, byte[])>();

            public FakeNetwork()
            {
                HostHistory = new BuildHistory(HostModel);
                Host = new BuildSyncHost(HostModel, (id, data) => Clients.First(c => c.Id == id).Inbox.Enqueue(data));
            }

            public Client Join(ulong id)
            {
                var client = new Client { Id = id, Model = TestParts.CreateModel(600) };
                client.Model.SetIdBlock((int)id);
                client.History = new BuildHistory(client.Model);
                client.Sync = new BuildSyncClient(client.Model, data => toHost.Enqueue((id, data)));
                client.Sync.BuildReplaced += () => { client.Replaced++; client.History.Clear(); };
                Clients.Add(client);
                Host.AddPeer(id);
                return client;
            }

            /// <summary>Everyone sends what they have (nothing is delivered yet).</summary>
            public void SendAll()
            {
                foreach (Client c in Clients) c.Sync.Flush();
                Host.Flush();
            }

            public void DeliverToHost()
            {
                while (toHost.Count > 0)
                {
                    var (from, data) = toHost.Dequeue();
                    Host.Receive(from, data);
                }
            }

            public void DeliverToClients()
            {
                foreach (Client c in Clients)
                {
                    while (c.Inbox.Count > 0) c.Sync.Receive(c.Inbox.Dequeue());
                }
            }

            /// <summary>Runs network "frames" until everything has arrived.</summary>
            public void Settle()
            {
                for (int i = 0; i < 10; i++)
                {
                    foreach (Client c in Clients) c.Sync.Flush();
                    DeliverToHost();
                    Host.Flush();
                    DeliverToClients();
                }
            }

            public void AssertAllMatch()
            {
                foreach (Client c in Clients) AssertSameBuild(HostModel, c.Model);
            }
        }

        private static void AssertSameBuild(BuildModel expected, BuildModel actual)
        {
            var a = expected.Parts.OrderBy(p => p.Id).ToList();
            var b = actual.Parts.OrderBy(p => p.Id).ToList();
            Assert.AreEqual(a.Count, b.Count, "part count");
            for (int i = 0; i < a.Count; i++)
            {
                Assert.IsTrue(BuildOp.SameShape(a[i], b[i]), $"part {a[i].Id} vs {b[i].Id}");
                Assert.AreEqual(a[i].Color, b[i].Color, $"colour of part {a[i].Id}");
                Assert.IsTrue(BuildOp.SameConfig(a[i].Config, b[i].Config), $"settings of part {a[i].Id}");
            }
        }

        private static PlacedPart Place(BuildModel model, BuildHistory history, Vector3Int cell, string partId = TestParts.Block)
        {
            var part = new PlacedPart(model.AllocateId(), partId, cell, 0, White);
            Assert.IsTrue(history.Execute(new PlacePartCommand(part)), $"place at {cell}");
            return part;
        }

        // ---------- Id blocks ----------

        [Test]
        public void IdBlocks_EachPlayerHandsOutTheirOwnIds()
        {
            BuildModel model = TestParts.CreateModel();
            model.SetIdBlock(2);
            Assert.AreEqual(2 * BuildModel.IdBlockSize, model.AllocateId());
            Assert.IsTrue(model.TryAdd(new PlacedPart(5, TestParts.Block, Vector3Int.zero, 0, White)));     // someone else's id
            Assert.AreEqual(2 * BuildModel.IdBlockSize + 1, model.AllocateId());                           // not affected
            Assert.IsTrue(model.TryAdd(new PlacedPart(2 * BuildModel.IdBlockSize + 9, TestParts.Block, Vector3Int.one, 0, White)));
            Assert.AreEqual(2 * BuildModel.IdBlockSize + 10, model.AllocateId());                          // our own: skipped past

            model.SetIdBlock(0);
            Assert.AreEqual(6, model.AllocateId()); // after the highest block-0 id (5)
            model.Clear();
            Assert.AreEqual(1, model.AllocateId());
        }

        // ---------- Joining ----------

        [Test]
        public void Join_ClientGetsTheHostsBuild_AndLosesItsOwn()
        {
            var net = new FakeNetwork();
            Place(net.HostModel, net.HostHistory, new Vector3Int(0, 0, 0));
            Place(net.HostModel, net.HostHistory, new Vector3Int(1, 0, 0));
            Client client = net.Join(1);
            // The client has something of its own (the host's build replaces it).
            client.Model.TryAdd(new PlacedPart(1, TestParts.Long, new Vector3Int(-2, 0, -2), 0, Red));

            Assert.IsFalse(client.Sync.HasJoined);
            net.Settle();

            Assert.IsTrue(client.Sync.HasJoined);
            Assert.AreEqual(1, client.Replaced);
            net.AssertAllMatch();
        }

        // ---------- Changes reach everyone ----------

        [Test]
        public void ClientChanges_ReachHostAndOtherClients()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1), b = net.Join(2);
            net.Settle();

            PlacedPart placed = Place(a.Model, a.History, new Vector3Int(0, 0, 0), TestParts.Hinge);
            Assert.AreEqual(BuildModel.IdBlockSize, placed.Id, "client 1 uses its own id block");
            a.History.Execute(new PaintPartCommand(placed.Id, Red));
            a.History.Execute(new ConfigurePartCommand(placed.Id, PartConfig.Empty.WithSetting("speed", 180f).WithKeybind("plus", "<Keyboard>/u")));
            net.Settle();

            net.AssertAllMatch();
            Assert.AreEqual(1, net.HostModel.Count);
            Assert.AreEqual(0, a.Sync.PendingCount, "the host confirmed everything");
            Assert.AreEqual(3, a.History.UndoCount, "a client's own undo steps stay");
        }

        [Test]
        public void HostChanges_ReachClients()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1);
            net.Settle();

            PlacedPart first = Place(net.HostModel, net.HostHistory, new Vector3Int(0, 0, 0));
            Place(net.HostModel, net.HostHistory, new Vector3Int(0, 1, 0));
            net.HostHistory.Execute(new PaintPartCommand(first.Id, Blue));
            net.HostHistory.Execute(new RemovePartCommand(first.Id));
            net.Settle();

            net.AssertAllMatch();
            Assert.AreEqual(1, a.Model.Count);
        }

        [Test]
        public void UndoAndRedo_OnAClient_Sync()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1);
            net.Settle();

            Place(a.Model, a.History, new Vector3Int(2, 0, 2));
            net.Settle();
            Assert.AreEqual(1, net.HostModel.Count);

            a.History.Undo();
            net.Settle();
            Assert.AreEqual(0, net.HostModel.Count);

            a.History.Redo();
            net.Settle();
            Assert.AreEqual(1, net.HostModel.Count);
            net.AssertAllMatch();
        }

        // ---------- Conflicts: the host decides ----------

        [Test]
        public void SameSpotAtTheSameTime_HostsPartWins()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1), b = net.Join(2);
            net.Settle();

            var cell = new Vector3Int(0, 0, 0);
            PlacedPart hostPart = Place(net.HostModel, net.HostHistory, cell);
            Place(a.Model, a.History, cell);          // before either knows about the other
            Place(b.Model, b.History, cell);
            net.Settle();

            net.AssertAllMatch();
            Assert.AreEqual(1, net.HostModel.Count);
            Assert.IsTrue(net.HostModel.TryGetPart(hostPart.Id, out _));
        }

        [Test]
        public void TwoClientsSameSpot_FirstHandledWins()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1), b = net.Join(2);
            net.Settle();

            var cell = new Vector3Int(1, 2, 3);
            PlacedPart fromA = Place(a.Model, a.History, cell);
            Place(b.Model, b.History, cell, TestParts.Wing);
            net.Settle();

            net.AssertAllMatch();
            Assert.IsTrue(net.HostModel.TryGetPart(fromA.Id, out _), "client 1's message reached the host first");
        }

        [Test]
        public void PaintingTheSamePart_LastOneTheHostHandlesWins()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1), b = net.Join(2);
            PlacedPart part = Place(net.HostModel, net.HostHistory, Vector3Int.zero);
            net.Settle();

            net.HostHistory.Execute(new PaintPartCommand(part.Id, Blue)); // host first...
            a.History.Execute(new PaintPartCommand(part.Id, Red));        // ...client 1's paint arrives later
            net.Settle();

            net.AssertAllMatch();
            net.HostModel.TryGetPart(part.Id, out PlacedPart result);
            Assert.AreEqual(Red, result.Color);
        }

        [Test]
        public void EditingAPartSomeoneDeleted_EveryoneEndsUpTheSame()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1), b = net.Join(2);
            PlacedPart part = Place(net.HostModel, net.HostHistory, Vector3Int.zero);
            net.Settle();

            net.HostHistory.Execute(new RemovePartCommand(part.Id));
            a.History.Execute(new PaintPartCommand(part.Id, Red));
            b.History.Execute(new RemovePartCommand(part.Id));
            net.Settle();

            net.AssertAllMatch();
            Assert.AreEqual(0, net.HostModel.Count);
        }

        [Test]
        public void ClientBuildsOnTopOfMessagesInFlight_StaysInStep()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1);
            net.Settle();

            // The host and the client both build several parts while messages are still travelling.
            for (int i = 0; i < 4; i++)
            {
                Place(net.HostModel, net.HostHistory, new Vector3Int(i, 0, 0));
                Place(a.Model, a.History, new Vector3Int(i, 0, 1));
                net.SendAll();
                net.DeliverToHost();
            }
            // One clash: the client places where the host just did.
            Place(net.HostModel, net.HostHistory, new Vector3Int(-1, 0, -1));
            Place(a.Model, a.History, new Vector3Int(-1, 0, -1));
            net.Settle();

            net.AssertAllMatch();
            Assert.AreEqual(9, net.HostModel.Count);
        }

        // ---------- The host replaces the build ----------

        [Test]
        public void HostLoadsABuild_ClientsGetIt_AndTheirUndoIsCleared()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1);
            net.Settle();
            Place(a.Model, a.History, new Vector3Int(0, 0, 0));
            net.Settle();
            Assert.AreEqual(1, a.History.UndoCount);

            // Like BuildLibrary.Load: clear, then add many parts with fresh ids.
            net.HostModel.Clear();
            for (int x = -4; x < 4; x++)
            for (int z = -4; z < 4; z++)
            {
                var config = PartConfig.Empty.WithSetting("speed", 45f).WithKeybind("plus", "<Keyboard>/numpad" + (x + 4));
                net.HostModel.TryAdd(new PlacedPart(net.HostModel.AllocateId(), TestParts.Hinge, new Vector3Int(x, 0, z), 0, Blue, config));
                net.HostModel.TryAdd(new PlacedPart(net.HostModel.AllocateId(), TestParts.Block, new Vector3Int(x, 1, z), 0, Red));
            }
            net.Settle();

            net.AssertAllMatch();
            Assert.AreEqual(128, a.Model.Count);
            Assert.AreEqual(2, a.Replaced, "joined + new build");
            Assert.AreEqual(0, a.History.UndoCount);
        }

        [Test]
        public void ALeftPlayer_GetsNoMoreMessages()
        {
            var net = new FakeNetwork();
            Client a = net.Join(1);
            net.Settle();
            net.Host.RemovePeer(1);
            Place(net.HostModel, net.HostHistory, Vector3Int.zero);
            net.Host.Flush();
            Assert.AreEqual(0, a.Inbox.Count);
        }

        // ---------- Message format ----------

        [Test]
        public void Wire_ChangesSurviveTheTrip()
        {
            var config = PartConfig.Empty.WithSetting("speed", 90f).WithKeybind("plus", "<Keyboard>/e");
            var part = new PlacedPart(1000042, TestParts.Hinge, new Vector3Int(-3, 5, 2), 17, new Color32(1, 2, 3, 200), config);
            var ops = new[] { BuildOp.Add(part), BuildOp.Remove(7), BuildOp.Update(part.WithColor(Red)) };

            List<byte[]> chunks = BuildWire.EncodeClientOps(5, ops);
            Assert.AreEqual(1, chunks.Count);
            WireMessage message = BuildWire.Decode(chunks[0]);

            Assert.AreEqual(WireType.ClientOps, message.Type);
            Assert.AreEqual(5, message.Number);
            Assert.AreEqual(3, message.Ops.Count);
            Assert.AreEqual(BuildOpKind.Add, message.Ops[0].Kind);
            Assert.IsTrue(BuildOp.SameShape(part, message.Ops[0].Part));
            Assert.AreEqual(part.Color, message.Ops[0].Part.Color);
            Assert.IsTrue(BuildOp.SameConfig(config, message.Ops[0].Part.Config));
            Assert.AreEqual(BuildOpKind.Remove, message.Ops[1].Kind);
            Assert.AreEqual(7, message.Ops[1].Id);
            Assert.AreEqual(Red, message.Ops[2].Part.Color);
        }

        [Test]
        public void Wire_BigBuildsAreSplitIntoSmallChunks()
        {
            var parts = new List<PlacedPart>();
            for (int i = 0; i < 500; i++)
            {
                var config = PartConfig.Empty.WithSetting("speed", i).WithSetting("centre", 1f)
                    .WithKeybind("plus", "<Keyboard>/leftBracket").WithKeybind("minus", "<Keyboard>/rightBracket");
                parts.Add(new PlacedPart(i + 1, TestParts.Hinge, new Vector3Int(i, 0, 0), 0, Blue, config));
            }

            List<byte[]> chunks = BuildWire.EncodeSnapshot(12, SnapshotReason.Resync, parts);
            Assert.Greater(chunks.Count, 1);
            var received = new List<PlacedPart>();
            for (int i = 0; i < chunks.Count; i++)
            {
                Assert.LessOrEqual(chunks[i].Length, BuildWire.MaxChunkBytes);
                WireMessage message = BuildWire.Decode(chunks[i]);
                Assert.AreEqual(i, message.ChunkIndex);
                Assert.AreEqual(chunks.Count, message.ChunkCount);
                Assert.AreEqual(12, message.Number);
                received.AddRange(message.Parts);
            }
            Assert.AreEqual(500, received.Count);
            Assert.AreEqual(500, received[499].Id);
        }

        [Test]
        public void Wire_BrokenMessagesAreIgnored()
        {
            Assert.IsNull(BuildWire.Decode(new byte[0]));
            Assert.IsNull(BuildWire.Decode(new byte[] { 99 }));
            byte[] good = BuildWire.EncodeHostOps(1, new[] { (BuildOp.Remove(3), 0) })[0];
            Assert.IsNull(BuildWire.Decode(good.Take(good.Length - 2).ToArray()));
        }
    }
}
