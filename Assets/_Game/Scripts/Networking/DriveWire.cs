using System;
using System.Collections.Generic;
using System.IO;
using SkyForge.Vehicles;
using UnityEngine;

namespace SkyForge.Networking
{
    /// <summary>Where one vehicle body is.</summary>
    public struct BodyPose
    {
        public Vector3 Position;
        public Quaternion Rotation;

        public BodyPose(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
        }
    }

    /// <summary>
    /// One moment of a co-op drive, sent by the host about 25 times a second:
    /// where every body is, what every machine's driver is pressing (so flaps tilt and propellers spin
    /// on every screen), and who sits where.
    /// A big vehicle is split into several messages; <see cref="FirstBody"/> says where each one starts.
    /// </summary>
    public sealed class DriveState
    {
        /// <summary>Which drive this belongs to (it goes up each time the host presses Drive).</summary>
        public int SpawnId;
        /// <summary>Counts up with every state the host sends.</summary>
        public int Tick;
        /// <summary>The host's clock (seconds) at this moment.</summary>
        public float Time;
        public int FirstBody;
        public int TotalBodies;
        public readonly List<BodyPose> Poses = new List<BodyPose>();
        /// <summary>One per machine (only in the first message of a tick).</summary>
        public readonly List<DriveInput> Inputs = new List<DriveInput>();
        /// <summary>Who sits where: seat part id and the player's network id (only in the first message).</summary>
        public readonly List<(int seatId, ulong clientId)> Seats = new List<(int, ulong)>();
    }

    /// <summary>
    /// Turns drive messages into bytes and back. Positions are full floats; rotations are packed into
    /// four 16-bit numbers (plenty for a smooth picture), so one body takes 20 bytes.
    /// Pure C# (no Netcode), so it can be tested on its own.
    /// </summary>
    public static class DriveWire
    {
        private const int BytesPerPose = 20;
        private const int HeaderBytes = 64;

        public static List<byte[]> EncodeState(DriveState state)
        {
            var chunks = new List<byte[]>();
            int perChunk = Mathf.Max(1, (BuildWire.MaxChunkBytes - HeaderBytes - InputsAndSeatsBytes(state)) / BytesPerPose);
            int first = 0;
            do
            {
                int count = Mathf.Min(perChunk, state.Poses.Count - first);
                var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(state.SpawnId);
                    writer.Write(state.Tick);
                    writer.Write(state.Time);
                    writer.Write((ushort)(state.FirstBody + first));
                    writer.Write((ushort)state.TotalBodies);
                    writer.Write((ushort)count);
                    for (int i = 0; i < count; i++) WritePose(writer, state.Poses[first + i]);

                    // Inputs and seats only once per tick (they are small, but there's no need to repeat them).
                    bool firstChunk = first == 0;
                    writer.Write((byte)(firstChunk ? Mathf.Min(state.Inputs.Count, 255) : 0));
                    if (firstChunk) for (int i = 0; i < state.Inputs.Count && i < 255; i++) WriteInput(writer, state.Inputs[i]);
                    writer.Write((byte)(firstChunk ? Mathf.Min(state.Seats.Count, 255) : 0));
                    if (firstChunk)
                    {
                        for (int i = 0; i < state.Seats.Count && i < 255; i++)
                        {
                            writer.Write(state.Seats[i].seatId);
                            writer.Write(state.Seats[i].clientId);
                        }
                    }
                }
                chunks.Add(stream.ToArray());
                first += count;
            } while (first < state.Poses.Count);
            return chunks;
        }

        /// <summary>Reads a state message. Returns null if it is broken.</summary>
        public static DriveState DecodeState(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(data)))
                {
                    var state = new DriveState
                    {
                        SpawnId = reader.ReadInt32(),
                        Tick = reader.ReadInt32(),
                        Time = reader.ReadSingle(),
                        FirstBody = reader.ReadUInt16(),
                        TotalBodies = reader.ReadUInt16(),
                    };
                    int count = reader.ReadUInt16();
                    for (int i = 0; i < count; i++) state.Poses.Add(ReadPose(reader));
                    int inputs = reader.ReadByte();
                    for (int i = 0; i < inputs; i++) state.Inputs.Add(ReadInput(reader));
                    int seats = reader.ReadByte();
                    for (int i = 0; i < seats; i++) state.Seats.Add((reader.ReadInt32(), reader.ReadUInt64()));
                    return state;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>A guest's controls for the machine they drive.</summary>
        public static byte[] EncodeInput(int spawnId, DriveInput input)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(spawnId);
                WriteInput(writer, input);
            }
            return stream.ToArray();
        }

        public static bool DecodeInput(byte[] data, out int spawnId, out DriveInput input)
        {
            spawnId = 0;
            input = default;
            if (data == null) return false;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(data)))
                {
                    spawnId = reader.ReadInt32();
                    input = ReadInput(reader);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ---------- Pieces ----------

        private static int InputsAndSeatsBytes(DriveState state) => 2 + state.Inputs.Count * 12 + state.Seats.Count * 12;

        private static void WritePose(BinaryWriter writer, BodyPose pose)
        {
            writer.Write(pose.Position.x);
            writer.Write(pose.Position.y);
            writer.Write(pose.Position.z);
            Quaternion q = pose.Rotation;
            writer.Write(PackUnit(q.x));
            writer.Write(PackUnit(q.y));
            writer.Write(PackUnit(q.z));
            writer.Write(PackUnit(q.w));
        }

        private static BodyPose ReadPose(BinaryReader reader)
        {
            var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var q = new Quaternion(UnpackUnit(reader.ReadInt16()), UnpackUnit(reader.ReadInt16()),
                UnpackUnit(reader.ReadInt16()), UnpackUnit(reader.ReadInt16()));
            float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            q = length > 0.0001f ? new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length) : Quaternion.identity;
            return new BodyPose(position, q);
        }

        private static short PackUnit(float value) => (short)Mathf.RoundToInt(Mathf.Clamp(value, -1f, 1f) * short.MaxValue);
        private static float UnpackUnit(short value) => value / (float)short.MaxValue;

        private static void WriteInput(BinaryWriter writer, DriveInput input)
        {
            writer.Write((sbyte)Mathf.RoundToInt(Mathf.Clamp(input.Throttle, -1f, 1f) * 127f));
            writer.Write((sbyte)Mathf.RoundToInt(Mathf.Clamp(input.Steer, -1f, 1f) * 127f));
            writer.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(input.Brake) * 255f));
            writer.Write(input.ResetCount);
            writer.Write(input.Keys);
        }

        private static DriveInput ReadInput(BinaryReader reader)
        {
            return new DriveInput
            {
                Throttle = reader.ReadSByte() / 127f,
                Steer = reader.ReadSByte() / 127f,
                Brake = reader.ReadByte() / 255f,
                ResetCount = reader.ReadByte(),
                Keys = reader.ReadUInt64(),
            };
        }
    }
}
