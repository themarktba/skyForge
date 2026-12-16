using System;
using System.Collections.Generic;
using System.Linq;
using SkyForge.Building;

namespace SkyForge.Networking
{
    /// <summary>
    /// The host's side of co-op building. The host's build is the real one ("host-authoritative"):
    ///   - changes from a client are checked against it; good ones are passed on to everyone else,
    ///     and if one doesn't fit (say two players placed a block in the same spot), that client
    ///     gets the whole build again so it's back in step,
    ///   - the host's own changes go to every client,
    ///   - every reply tells the client how far its changes have been handled.
    /// Messages are collected during a frame and sent together in <see cref="Flush"/>.
    /// Pure C#: <paramref name="send"/> does the actual sending, so tests can fake the network.
    /// </summary>
    public sealed class BuildSyncHost : IDisposable
    {
        /// <summary>More changes than this in one frame (e.g. loading a build): send the whole build instead.</summary>
        public const int SnapshotThreshold = 64;

        private sealed class Peer
        {
            public int LastHandled;          // number of the last change from this client we handled
            public bool AckPending;          // we handled something but haven't told the client yet
            public SnapshotReason? Snapshot; // set = send the whole build at the next Flush
            // Changes to send, each with how far this client had been handled at that moment.
            public readonly List<(BuildOp op, int handled)> Outbox = new List<(BuildOp, int)>();
        }

        private readonly BuildModel model;
        private readonly Action<ulong, byte[]> send;
        private readonly Dictionary<ulong, Peer> peers = new Dictionary<ulong, Peer>();
        private ulong? applyingFor; // while applying a client's change: that client (it already has it)

        public int PeerCount => peers.Count;

        public BuildSyncHost(BuildModel model, Action<ulong, byte[]> send)
        {
            this.model = model ?? throw new ArgumentNullException(nameof(model));
            this.send = send ?? throw new ArgumentNullException(nameof(send));
            model.PartAdded += OnAdded;
            model.PartRemoved += OnRemoved;
            model.PartChanged += OnChanged;
            model.Cleared += OnCleared;
        }

        public void Dispose()
        {
            model.PartAdded -= OnAdded;
            model.PartRemoved -= OnRemoved;
            model.PartChanged -= OnChanged;
            model.Cleared -= OnCleared;
        }

        /// <summary>A player joined: they get the whole build at the next Flush.</summary>
        public void AddPeer(ulong clientId)
        {
            peers[clientId] = new Peer { Snapshot = SnapshotReason.Join };
        }

        public void RemovePeer(ulong clientId) => peers.Remove(clientId);

        /// <summary>Handles a message from a client.</summary>
        public void Receive(ulong clientId, byte[] data)
        {
            if (!peers.TryGetValue(clientId, out Peer peer)) return;
            WireMessage message = BuildWire.Decode(data);
            if (message == null) return;

            switch (message.Type)
            {
                case WireType.ClientOps:
                    for (int i = 0; i < message.Ops.Count; i++)
                    {
                        int number = message.Number + i;
                        if (number <= peer.LastHandled) continue; // already handled (shouldn't happen, but harmless)
                        if (!ApplyFrom(clientId, message.Ops[i])) peer.Snapshot ??= SnapshotReason.Resync;
                        peer.LastHandled = number;
                        peer.AckPending = true;
                    }
                    break;
                case WireType.SnapshotRequest:
                    peer.Snapshot ??= SnapshotReason.Resync;
                    break;
            }
        }

        /// <summary>Sends everything collected since the last Flush (call once per frame).</summary>
        public void Flush()
        {
            foreach (var pair in peers)
            {
                Peer peer = pair.Value;
                if (peer.Snapshot.HasValue || peer.Outbox.Count > SnapshotThreshold)
                {
                    // The whole build includes everything in the outbox, so that is dropped.
                    SnapshotReason reason = peer.Snapshot ?? SnapshotReason.Resync;
                    List<PlacedPart> parts = model.Parts.OrderBy(p => p.Id).ToList();
                    foreach (byte[] chunk in BuildWire.EncodeSnapshot(peer.LastHandled, reason, parts)) send(pair.Key, chunk);
                }
                else if (peer.Outbox.Count > 0 || peer.AckPending)
                {
                    foreach (byte[] chunk in BuildWire.EncodeHostOps(peer.LastHandled, peer.Outbox)) send(pair.Key, chunk);
                }
                peer.Outbox.Clear();
                peer.Snapshot = null;
                peer.AckPending = false;
            }
        }

        private bool ApplyFrom(ulong clientId, BuildOp op)
        {
            applyingFor = clientId;
            try { return op.ApplyTo(model); }
            finally { applyingFor = null; }
        }

        // ---------- Every change to the build goes to every client (except the one it came from) ----------

        private void OnAdded(PlacedPart part) => Queue(BuildOp.Add(part));
        private void OnRemoved(PlacedPart part) => Queue(BuildOp.Remove(part.Id));
        private void OnChanged(PlacedPart part) => Queue(BuildOp.Update(part));

        private void Queue(BuildOp op)
        {
            foreach (var pair in peers)
            {
                if (applyingFor.HasValue && pair.Key == applyingFor.Value) continue;
                pair.Value.Outbox.Add((op, pair.Value.LastHandled));
            }
        }

        private void OnCleared()
        {
            // A new or loaded build: everyone starts over from the host's copy (and clears their undo).
            foreach (Peer peer in peers.Values) peer.Snapshot = SnapshotReason.NewBuild;
        }
    }
}
