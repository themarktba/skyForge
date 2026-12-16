using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// A block on a grid can face exactly 24 different ways (6 faces can point up × 4 turns each).
    /// We store a part's rotation as an index 0-23 into this table: small for save files and network
    /// messages, and never drifts like floating-point angles would.
    ///
    /// IMPORTANT: saved builds store these indices, so the table order must never change.
    /// </summary>
    public static class PartRotations
    {
        public const int Count = 24;
        public const byte Identity = 0;

        private static readonly Quaternion[] Table = BuildTable();

        public static Quaternion ToQuaternion(byte index)
        {
            return Table[index % Count];
        }

        /// <summary>Returns the table entry closest to <paramref name="rotation"/>.</summary>
        public static byte FromQuaternion(Quaternion rotation)
        {
            int best = 0;
            float bestDot = -1f;
            for (int i = 0; i < Count; i++)
            {
                // |dot| is 1 for identical rotations (q and -q are the same rotation).
                float dot = Mathf.Abs(Quaternion.Dot(Table[i], rotation));
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = i;
                }
            }
            return (byte)best;
        }

        /// <summary>Rotates by quarter turns around a world axis (must be ±X, ±Y or ±Z).</summary>
        public static byte Rotate(byte index, Vector3 worldAxis, int quarterTurns = 1)
        {
            Quaternion turn = Quaternion.AngleAxis(90f * quarterTurns, worldAxis);
            return FromQuaternion(turn * ToQuaternion(index));
        }

        private static Quaternion[] BuildTable()
        {
            // Try every combination of 90° steps on X, Y and Z (64 combos) and keep the unique ones.
            // Loop order is fixed, so the table (and therefore saved indices) is always the same.
            var unique = new List<Quaternion>(Count);
            for (int x = 0; x < 4; x++)
            for (int y = 0; y < 4; y++)
            for (int z = 0; z < 4; z++)
            {
                Quaternion q = Quaternion.Euler(x * 90f, y * 90f, z * 90f);
                bool isNew = true;
                foreach (Quaternion existing in unique)
                {
                    if (Mathf.Abs(Quaternion.Dot(existing, q)) > 0.999f)
                    {
                        isNew = false;
                        break;
                    }
                }
                if (isNew) unique.Add(q);
            }
            return unique.ToArray();
        }
    }
}
