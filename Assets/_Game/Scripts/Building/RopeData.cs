using System.Collections.Generic;
using System.Globalization;
using SkyForge.Parts;
using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>One end of a rope: tied to the middle of one face of the part in <see cref="Cell"/>.</summary>
    public readonly struct RopeEnd
    {
        public readonly Vector3Int Cell;
        /// <summary>Which face: 0..5 = +X, -X, +Y, -Y, +Z, -Z.</summary>
        public readonly int Face;

        public RopeEnd(Vector3Int cell, int face)
        {
            Cell = cell;
            Face = Mathf.Clamp(face, 0, 5);
        }

        /// <summary>The face's outward direction.</summary>
        public Vector3Int Normal => RopeData.FaceDirections[Face];

        /// <summary>Where the rope is tied, in build space: the middle of the face.</summary>
        public Vector3 Anchor => BuildGrid.CellToWorld(Cell) + (Vector3)Normal * 0.5f;

        public bool Equals(RopeEnd other) => Cell == other.Cell && Face == other.Face;
    }

    /// <summary>
    /// A rope is stored as a special part (the "Rope" part) so saving, undo and co-op work exactly like
    /// for any other part. It fills no grid cells. Its settings hold:
    ///   "a", "b"   = its two ends, as "x,y,z,face" (the cell of the part it is tied to, and which face),
    ///   "length"   = how long the rope is (it can be slack, but never stretch further).
    /// Ends are stored by cell, not by part id, so they still match after loading a save.
    /// </summary>
    public static class RopeData
    {
        public const string RopePartId = "rope";
        public const float MinLength = 0.5f;
        public const float MaxLength = 60f;
        public const float LengthStep = 0.5f;

        internal static readonly Vector3Int[] FaceDirections =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down,
            new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        public static bool IsRope(PartDefinition definition) => definition != null && definition.Function == PartFunction.Rope;

        /// <summary>The face index closest to a direction (e.g. a raycast hit normal).</summary>
        public static int FaceOf(Vector3 normal)
        {
            int best = 0;
            float bestDot = float.MinValue;
            for (int i = 0; i < FaceDirections.Length; i++)
            {
                float dot = Vector3.Dot(normal, FaceDirections[i]);
                if (dot > bestDot) { bestDot = dot; best = i; }
            }
            return best;
        }

        /// <summary>The rope's settings for two ends; the length starts as the gap between them.</summary>
        public static PartConfig MakeConfig(RopeEnd a, RopeEnd b)
        {
            return PartConfig.Empty.WithSetting("a", Format(a)).WithSetting("b", Format(b))
                .WithSetting("length", StartLength(a, b));
        }

        /// <summary>The gap between two ends, rounded up to the next length step.</summary>
        public static float StartLength(RopeEnd a, RopeEnd b)
        {
            float distance = Vector3.Distance(a.Anchor, b.Anchor);
            return Mathf.Clamp(Mathf.Ceil(distance / LengthStep - 0.001f) * LengthStep, MinLength, MaxLength);
        }

        public static bool TryGetEnds(PlacedPart rope, out RopeEnd a, out RopeEnd b)
        {
            b = default;
            return TryParse(Get(rope, "a"), out a) & TryParse(Get(rope, "b"), out b);
        }

        public static float GetLength(PlacedPart rope, PartDefinition definition) => rope.Config.GetFloat(definition, "length");

        /// <summary>Every rope tied to <paramref name="part"/> (so deleting the part can delete them too).</summary>
        public static List<PlacedPart> FindRopesOn(BuildModel model, PlacedPart part)
        {
            var result = new List<PlacedPart>();
            if (!model.Catalog.TryGet(part.PartId, out PartDefinition definition) || IsRope(definition)) return result;
            var cells = new List<Vector3Int>();
            BuildModel.GetCells(definition, part.Cell, part.Rotation, cells);
            foreach (PlacedPart other in model.Parts)
            {
                if (!model.Catalog.TryGet(other.PartId, out PartDefinition otherDefinition) || !IsRope(otherDefinition)) continue;
                if (!TryGetEnds(other, out RopeEnd a, out RopeEnd b)) continue;
                if (cells.Contains(a.Cell) || cells.Contains(b.Cell)) result.Add(other);
            }
            result.Sort((x, y) => x.Id.CompareTo(y.Id));
            return result;
        }

        private static string Get(PlacedPart rope, string key) =>
            rope.Config.Settings.TryGetValue(key, out string value) ? value : "";

        public static string Format(RopeEnd end) =>
            string.Join(",", end.Cell.x.ToString(CultureInfo.InvariantCulture), end.Cell.y.ToString(CultureInfo.InvariantCulture),
                end.Cell.z.ToString(CultureInfo.InvariantCulture), end.Face.ToString(CultureInfo.InvariantCulture));

        public static bool TryParse(string text, out RopeEnd end)
        {
            end = default;
            if (string.IsNullOrEmpty(text)) return false;
            string[] bits = text.Split(',');
            if (bits.Length != 4) return false;
            var numbers = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (!int.TryParse(bits[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i])) return false;
            }
            if (numbers[3] < 0 || numbers[3] > 5) return false;
            end = new RopeEnd(new Vector3Int(numbers[0], numbers[1], numbers[2]), numbers[3]);
            return true;
        }
    }
}
