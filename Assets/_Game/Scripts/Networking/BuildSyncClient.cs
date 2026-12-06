using System;
using System.Collections.Generic;
using SkyForge.Building;

namespace SkyForge.Networking
{
    /// <summary>
    /// A client's side of co-op building.
    ///
    /// Your own changes show up at once (no waiting for the host) and are sent to the host, numbered.
    /// Until the host confirms them they are "pending". Changes from other players arrive from the host
    /// and are applied on top. If anything doesn't fit, the host sends the whole build ("snapshot"):
    /// the local copy is made to match it, and the still-pending changes are put back on top.
    /// Pure C#: <paramref name="send"/> does the actual sending, so tests can fake the network.
    /// </summary>
    public sealed class BuildSyncClient : IDisposable
    {
        private readonly BuildModel model;
        private readonly Action<byte[]> send;

        private readonly List<(int number, BuildOp op)> pending = new List<(int, BuildOp)>();
        private readonly List<BuildOp> outbox = new List<BuildOp>();
        private int lastNumber;          // number given to our latest change
        private int firstUnsent = 1;     // number of outbox[0]
        private bool applyingRemote;     // true while we change the model for the host (don't send it back)

        private bool wantSnapshot;       // something didn't fit: ask for the whole build
        private bool snapshotAsked;      // asked, waiting for it
        private readonly List<PlacedPart> snapshotParts = new List<PlacedPart>();

        /// <summary>True once the first copy of the host's build has arrived.</summary>
        public bool HasJoined { get; private set; }
        /// <summary>Changes sent but not yet confirmed by the host.</summary>
        public int PendingCount => pending.Count;

        /// <summary>The build was replaced (joined a game, or the host loaded / started a build): undo steps no longer apply.</summary>
        public event Action BuildReplaced;

        public BuildSyncClient(BuildModel model, Action<byte[]> send)
        {
            this.model = model ?? throw new ArgumentNullException(nameof(model));
            this.send = send ?? throw new ArgumentNullException(nameof(send));
            model.PartAdded += OnAdded;
            model.PartRemoved += OnRemoved;
            model.PartChanged += OnChanged;
        }

        public void Dispose()
        {
            model.PartAdded -= OnAdded;
            model.PartRemoved -= OnRemoved;
            model.PartChanged -= OnChanged;
        }

        // ---------- Our own changes ----------

        private void OnAdded(PlacedPart part) => Record(BuildOp.Add(part));
        private void OnRemoved(PlacedPart part) => Record(BuildOp.Remove(part.Id));
        private void OnChanged(PlacedPart part) => Record(BuildOp.Update(part));

        private void Record(BuildOp op)
        {
            if (applyingRemote) return;
            lastNumber++;
            if (outbox.Count == 0) firstUnsent = lastNumber;
            pending.Add((lastNumber, op));
            outbox.Add(op);
        }

        /// <summary>Sends what was collected since the last Flush (call once per frame).</summary>
        public void Flush()
        {
            if (outbox.Count > 0)
            {
                foreach (byte[] chunk in BuildWire.EncodeClientOps(firstUnsent, outbox)) send(chunk);
                outbox.Clear();
            }
            // After our changes, so the host's copy will already include them.
            if (wantSnapshot && !snapshotAsked)
            {
                send(BuildWire.EncodeSnapshotRequest());
                snapshotAsked = true;
            }
            wantSnapshot = false;
        }

        // ---------- Messages from the host ----------

        public void Receive(byte[] data)
        {
            WireMessage message = BuildWire.Decode(data);
            if (message == null) return;

            switch (message.Type)
            {
                case WireType.HostOps:
                    applyingRemote = true;
                    for (int i = 0; i < message.Ops.Count; i++)
                    {
                        BuildOp op = message.Ops[i];
                        // Our changes the host had handled before making this one came first...
                        DropConfirmed(message.OpHandled[i]);
                        // ...and the ones still pending come after it on the host, so they win on the same part.
                        if (op.Kind != BuildOpKind.Add && IsPending(op.Id)) continue;
                        if (!op.ApplyTo(model)) wantSnapshot = true;
                    }
                    applyingRemote = false;
                    DropConfirmed(message.Number);
                    break;

                case WireType.Snapshot:
                    if (message.ChunkIndex == 0) snapshotParts.Clear();
                    snapshotParts.AddRange(message.Parts);
                    if (message.ChunkIndex >= message.ChunkCount - 1) ApplySnapshot(message.Number, message.Reason);
                    break;
            }
        }

        private void ApplySnapshot(int confirmedUpTo, SnapshotReason reason)
        {
            DropConfirmed(confirmedUpTo);
            snapshotAsked = false;
            wantSnapshot = false; // this copy already covers whatever went wrong before it

            var target = new Dictionary<int, PlacedPart>(snapshotParts.Count);
            foreach (PlacedPart part in snapshotParts) target[part.Id] = part;
            snapshotParts.Clear();

            applyingRemote = true;
            // Remove what the host doesn't have (or has in another spot)...
            var remove = new List<int>();
            foreach (PlacedPart part in model.Parts)
            {
                if (!target.TryGetValue(part.Id, out PlacedPart wanted) || !BuildOp.SameShape(part, wanted)) remove.Add(part.Id);
            }
            foreach (int id in remove) model.TryRemove(id, out _);
            // ...then add what's missing and fix colours / settings. Unchanged parts aren't touched.
            foreach (PlacedPart wanted in target.Values)
            {
                if (model.TryGetPart(wanted.Id, out PlacedPart current)) BuildOp.CopyLook(model, current, wanted);
                else model.TryAdd(wanted);
            }
            // Our changes the host hasn't seen yet go back on top.
            foreach (var (_, op) in pending)
            {
                if (!op.ApplyTo(model)) wantSnapshot = true;
            }
            applyingRemote = false;

            bool joined = !HasJoined;
            HasJoined = true;
            if (joined || reason == SnapshotReason.NewBuild) BuildReplaced?.Invoke();
        }

        private void DropConfirmed(int confirmedUpTo)
        {
            pending.RemoveAll(entry => entry.number <= confirmedUpTo);
        }

        private bool IsPending(int id)
        {
            foreach (var (_, op) in pending)
            {
                if (op.Id == id) return true;
            }
            return false;
        }
    }
}
