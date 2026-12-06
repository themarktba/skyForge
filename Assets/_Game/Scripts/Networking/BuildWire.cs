using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SkyForge.Building;
using UnityEngine;

namespace SkyForge.Networking
{
    public enum WireType : byte
    {
        ClientOps = 1,        // client -> host: my changes (numbered, so the host can confirm them)
        HostOps = 2,          // host -> client: other players' changes + "I've handled your changes up to N"
        Snapshot = 3,         // host -> client: the whole build (in pieces), replaces the client's copy
        SnapshotRequest = 4,  // client -> host: "something didn't fit, please send me the whole build"
    }

    public enum SnapshotReason : byte
    {
        Join = 1,      // the first copy a new player gets
        Resync = 2,    // a change didn't fit somewhere: get back in step
        NewBuild = 3,  // the host loaded a build or started a new one
    }

    /// <summary>One decoded network message. Which fields are used depends on <see cref="Type"/>.</summary>
    public sealed class WireMessage
    {
        public WireType Type;
        /// <summary>ClientOps: number of the first change. HostOps / Snapshot: the last client change the host handled.</summary>
        public int Number;
        public readonly List<BuildOp> Ops = new List<BuildOp>();
        /// <summary>HostOps: for each op, how far the host had handled this client's changes when it made that op.</summary>
        public readonly List<int> OpHandled = new List<int>();
        public readonly List<PlacedPart> Parts = new List<PlacedPart>();
        public SnapshotReason Reason;
        public int ChunkIndex, ChunkCount;
    }

    /// <summary>
    /// Turns build messages into bytes and back. Big messages are split into chunks of at most
    /// <see cref="MaxChunkBytes"/>, because the network sends one message in one piece.
    /// Pure C# (no Netcode), so it can be tested on its own.
    /// </summary>
    public static class BuildWire
    {
        /// <summary>Below Unity Transport's default 6 KB payload limit, with room for Netcode's own headers.</summary>
        public const int MaxChunkBytes = 4000;

        // ---------- Encoding ----------

        /// <summary>Client changes, numbered from <paramref name="firstNumber"/>.</summary>
        public static List<byte[]> EncodeClientOps(int firstNumber, IReadOnlyList<BuildOp> ops)
        {
            var chunks = new List<byte[]>();
            int start = 0;
            foreach (List<byte[]> group in Group(ops, WriteOp))
            {
                chunks.Add(Pack(WireType.ClientOps, firstNumber + start, group));
                start += group.Count;
            }
            return chunks;
        }

        /// <summary>
        /// Changes for one client. Each carries how far that client's own changes had been handled when the
        /// host made it, so the client knows which came first (see <see cref="BuildSyncClient"/>).
        /// </summary>
        public static List<byte[]> EncodeHostOps(int ack, IReadOnlyList<(BuildOp op, int handled)> ops)
        {
            var chunks = new List<byte[]>();
            foreach (List<byte[]> group in Group(ops, WriteHostOp)) chunks.Add(Pack(WireType.HostOps, ack, group));
            if (chunks.Count == 0) chunks.Add(Pack(WireType.HostOps, ack, new List<byte[]>())); // just the "handled up to"
            return chunks;
        }

        public static List<byte[]> EncodeSnapshot(int ack, SnapshotReason reason, IReadOnlyList<PlacedPart> parts)
        {
            List<List<byte[]>> groups = Group(parts, WritePart);
            if (groups.Count == 0) groups.Add(new List<byte[]>()); // an empty build is still one chunk
            var chunks = new List<byte[]>();
            for (int i = 0; i < groups.Count; i++)
            {
                var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream, Encoding.UTF8))
                {
                    writer.Write((byte)WireType.Snapshot);
                    writer.Write(ack);
                    writer.Write((byte)reason);
                    writer.Write((ushort)i);
                    writer.Write((ushort)groups.Count);
                    WriteGroup(writer, groups[i]);
                }
                chunks.Add(stream.ToArray());
            }
            return chunks;
        }

        public static byte[] EncodeSnapshotRequest() => new[] { (byte)WireType.SnapshotRequest };

        // ---------- Decoding ----------

        /// <summary>Reads a message. Returns null for anything broken (it is then ignored).</summary>
        public static WireMessage Decode(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
                {
                    var message = new WireMessage { Type = (WireType)reader.ReadByte() };
                    switch (message.Type)
                    {
                        case WireType.ClientOps:
                        case WireType.HostOps:
                            message.Number = reader.ReadInt32();
                            int opCount = reader.ReadUInt16();
                            for (int i = 0; i < opCount; i++)
                            {
                                message.Ops.Add(ReadOp(reader));
                                if (message.Type == WireType.HostOps) message.OpHandled.Add(reader.ReadInt32());
                            }
                            break;
                        case WireType.Snapshot:
                            message.Number = reader.ReadInt32();
                            message.Reason = (SnapshotReason)reader.ReadByte();
                            message.ChunkIndex = reader.ReadUInt16();
                            message.ChunkCount = reader.ReadUInt16();
                            int partCount = reader.ReadUInt16();
                            for (int i = 0; i < partCount; i++) message.Parts.Add(ReadPart(reader));
                            break;
                        case WireType.SnapshotRequest:
                            break;
                        default:
                            return null;
                    }
                    return message;
                }
            }
            catch (Exception)
            {
                return null; // cut short or garbled
            }
        }

        // ---------- Pieces ----------

        private static void WriteOp(BinaryWriter writer, BuildOp op)
        {
            writer.Write((byte)op.Kind);
            if (op.Kind == BuildOpKind.Remove) writer.Write(op.Id);
            else WritePart(writer, op.Part);
        }

        private static void WriteHostOp(BinaryWriter writer, (BuildOp op, int handled) entry)
        {
            WriteOp(writer, entry.op);
            writer.Write(entry.handled);
        }

        private static BuildOp ReadOp(BinaryReader reader)
        {
            var kind = (BuildOpKind)reader.ReadByte();
            switch (kind)
            {
                case BuildOpKind.Remove: return BuildOp.Remove(reader.ReadInt32());
                case BuildOpKind.Add: return BuildOp.Add(ReadPart(reader));
                case BuildOpKind.Update: return BuildOp.Update(ReadPart(reader));
                default: throw new InvalidDataException($"Unknown change {kind}");
            }
        }

        private static void WritePart(BinaryWriter writer, PlacedPart part)
        {
            writer.Write(part.Id);
            writer.Write(part.PartId ?? "");
            writer.Write(part.Cell.x);
            writer.Write(part.Cell.y);
            writer.Write(part.Cell.z);
            writer.Write(part.Rotation);
            writer.Write(part.Color.r);
            writer.Write(part.Color.g);
            writer.Write(part.Color.b);
            writer.Write(part.Color.a);
            WritePairs(writer, part.Config.Settings);
            WritePairs(writer, part.Config.Keybinds);
        }

        private static PlacedPart ReadPart(BinaryReader reader)
        {
            int id = reader.ReadInt32();
            string partId = reader.ReadString();
            var cell = new Vector3Int(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            byte rotation = reader.ReadByte();
            var color = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            List<KeyValuePair<string, string>> settings = ReadPairs(reader);
            List<KeyValuePair<string, string>> keybinds = ReadPairs(reader);
            return new PlacedPart(id, partId, cell, rotation, color, PartConfig.From(settings, keybinds));
        }

        private static void WritePairs(BinaryWriter writer, IReadOnlyDictionary<string, string> pairs)
        {
            writer.Write((byte)Mathf.Min(pairs.Count, 255));
            int written = 0;
            foreach (var pair in pairs)
            {
                if (written++ == 255) break;
                writer.Write(pair.Key ?? "");
                writer.Write(pair.Value ?? "");
            }
        }

        private static List<KeyValuePair<string, string>> ReadPairs(BinaryReader reader)
        {
            int count = reader.ReadByte();
            var pairs = new List<KeyValuePair<string, string>>(count);
            for (int i = 0; i < count; i++) pairs.Add(new KeyValuePair<string, string>(reader.ReadString(), reader.ReadString()));
            return pairs;
        }

        /// <summary>Writes each item to bytes, then groups them so each group fits in one chunk.</summary>
        private static List<List<byte[]>> Group<T>(IReadOnlyList<T> items, Action<BinaryWriter, T> write)
        {
            var groups = new List<List<byte[]>>();
            List<byte[]> current = null;
            int size = 0;
            const int headerRoom = 16;
            foreach (T item in items)
            {
                var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream, Encoding.UTF8)) write(writer, item);
                byte[] bytes = stream.ToArray();

                if (current == null || size + bytes.Length > MaxChunkBytes - headerRoom || current.Count == ushort.MaxValue)
                {
                    current = new List<byte[]>();
                    groups.Add(current);
                    size = 0;
                }
                current.Add(bytes);
                size += bytes.Length;
            }
            return groups;
        }

        private static byte[] Pack(WireType type, int number, List<byte[]> group)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write((byte)type);
                writer.Write(number);
                WriteGroup(writer, group);
            }
            return stream.ToArray();
        }

        private static void WriteGroup(BinaryWriter writer, List<byte[]> group)
        {
            writer.Write((ushort)group.Count);
            foreach (byte[] item in group) writer.Write(item);
        }
    }
}
