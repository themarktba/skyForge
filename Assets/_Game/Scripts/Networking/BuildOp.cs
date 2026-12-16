using System.Collections.Generic;
using SkyForge.Building;

namespace SkyForge.Networking
{
    public enum BuildOpKind : byte
    {
        Add = 1,     // a new part (with its colour and settings)
        Remove = 2,  // a part was deleted (only the id matters)
        Update = 3,  // a part's colour or settings changed (the part carries the new values)
    }

    /// <summary>
    /// One change to a build, as it travels over the network. Every change a player makes
    /// (placing, deleting, painting, configuring, and also undo / redo) turns into one of these.
    /// </summary>
    public readonly struct BuildOp
    {
        public readonly BuildOpKind Kind;
        public readonly PlacedPart Part;
        public int Id => Part.Id;

        private BuildOp(BuildOpKind kind, PlacedPart part)
        {
            Kind = kind;
            Part = part;
        }

        public static BuildOp Add(PlacedPart part) => new BuildOp(BuildOpKind.Add, part);
        public static BuildOp Update(PlacedPart part) => new BuildOp(BuildOpKind.Update, part);
        public static BuildOp Remove(int id) => new BuildOp(BuildOpKind.Remove, new PlacedPart(id, "", default, 0, default));

        /// <summary>Applies the change. Returns false (and changes nothing) if it doesn't fit the build anymore.</summary>
        public bool ApplyTo(BuildModel model)
        {
            switch (Kind)
            {
                case BuildOpKind.Add:
                    return model.TryAdd(Part);
                case BuildOpKind.Remove:
                    return model.TryRemove(Id, out _);
                case BuildOpKind.Update:
                    if (!model.TryGetPart(Id, out PlacedPart current) || current.PartId != Part.PartId) return false;
                    CopyLook(model, current, Part);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Gives <paramref name="current"/> the colour and settings of <paramref name="wanted"/> (only what differs).</summary>
        public static void CopyLook(BuildModel model, PlacedPart current, PlacedPart wanted)
        {
            if (!current.Color.Equals(wanted.Color)) model.TrySetColor(current.Id, wanted.Color, out _);
            if (!SameConfig(current.Config, wanted.Config)) model.TrySetConfig(current.Id, wanted.Config, out _);
        }

        /// <summary>True if two parts are the same piece in the same spot (colour and settings aside).</summary>
        public static bool SameShape(PlacedPart a, PlacedPart b) =>
            a.Id == b.Id && a.PartId == b.PartId && a.Cell == b.Cell && a.Rotation == b.Rotation;

        public static bool SameConfig(PartConfig a, PartConfig b)
        {
            if (ReferenceEquals(a, b)) return true;
            return SameEntries(a.Settings, b.Settings) && SameEntries(a.Keybinds, b.Keybinds);
        }

        private static bool SameEntries(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var pair in a)
            {
                if (!b.TryGetValue(pair.Key, out string value) || value != pair.Value) return false;
            }
            return true;
        }
    }
}
