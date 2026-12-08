using System;
using System.Collections.Generic;
using SkyForge.Parts;
using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// The build itself, as pure data: which parts exist and which grid cells they fill.
    /// It validates every change and raises events so views (and later, the network) can follow along.
    /// Nothing here touches GameObjects, which also makes it easy to unit test.
    /// </summary>
    public sealed class BuildModel
    {
        public event Action<PlacedPart> PartAdded;
        public event Action<PlacedPart> PartRemoved;
        public event Action<PlacedPart> PartChanged;
        /// <summary>Raised after <see cref="Clear"/> (a new build or a loaded one replaces everything).</summary>
        public event Action Cleared;
        /// <summary>Raised when the part limit changes (co-op: everyone uses the host's limit).</summary>
        public event Action RulesChanged;

        /// <summary>
        /// In co-op every player hands out ids from their own block, so two players placing a part at the
        /// same moment never pick the same id. Block 0 (the host, or playing alone) uses 1..999999,
        /// block 1 uses 1000000..1999999, and so on.
        /// </summary>
        public const int IdBlockSize = 1000000;

        private readonly PartCatalog catalog;
        private readonly Dictionary<int, PlacedPart> parts = new Dictionary<int, PlacedPart>();
        private readonly Dictionary<Vector3Int, int> occupiedCells = new Dictionary<Vector3Int, int>();
        private readonly List<Vector3Int> cellBuffer = new List<Vector3Int>(); // reused to avoid garbage
        private int nextId = 1;
        private int firstId = 1; // first id of our block

        public BuildRules Rules { get; private set; }
        public PartCatalog Catalog => catalog;
        public int Count => parts.Count;
        public IEnumerable<PlacedPart> Parts => parts.Values;

        public BuildModel(PartCatalog catalog, BuildRules rules)
        {
            this.catalog = catalog ? catalog : throw new ArgumentNullException(nameof(catalog));
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        public int AllocateId() => nextId++;

        /// <summary>
        /// Changes how many parts the build may have. Parts already placed stay, even above the new limit:
        /// only new ones are refused.
        /// </summary>
        public void SetPartLimit(int maxParts)
        {
            if (maxParts == Rules.MaxParts) return;
            Rules = new BuildRules(Rules.Zone, maxParts);
            RulesChanged?.Invoke();
        }

        /// <summary>Switches to another id block (see <see cref="IdBlockSize"/>). New ids continue after the
        /// highest id already used in that block.</summary>
        public void SetIdBlock(int block)
        {
            firstId = Mathf.Max(1, Mathf.Max(0, block) * IdBlockSize);
            nextId = firstId;
            foreach (int id in parts.Keys)
            {
                if (IsInOwnBlock(id)) nextId = Mathf.Max(nextId, id + 1);
            }
        }

        private bool IsInOwnBlock(int id) => id >= firstId && id / IdBlockSize == firstId / IdBlockSize;

        public bool TryGetPart(int id, out PlacedPart part) => parts.TryGetValue(id, out part);

        public bool TryGetPartAt(Vector3Int cell, out PlacedPart part)
        {
            if (occupiedCells.TryGetValue(cell, out int id)) return parts.TryGetValue(id, out part);
            part = default;
            return false;
        }

        public PlacementResult CanPlace(string partId, Vector3Int cell, byte rotation)
        {
            if (!catalog.TryGet(partId, out PartDefinition definition)) return PlacementResult.UnknownPart;
            if (parts.Count >= Rules.MaxParts) return PlacementResult.PartLimit;

            GetCells(definition, cell, rotation, cellBuffer);
            BoundsInt zone = Rules.Zone;
            foreach (Vector3Int c in cellBuffer)
            {
                if (!zone.Contains(c)) return PlacementResult.OutsideZone;
            }
            foreach (Vector3Int c in cellBuffer)
            {
                if (occupiedCells.ContainsKey(c)) return PlacementResult.Overlap;
            }
            return PlacementResult.Ok;
        }

        /// <summary>Adds a part if it is valid. The part's Id must not already be in use.</summary>
        public bool TryAdd(PlacedPart part)
        {
            if (parts.ContainsKey(part.Id)) return false;
            if (CanPlace(part.PartId, part.Cell, part.Rotation) != PlacementResult.Ok) return false;

            // CanPlace just filled cellBuffer with this part's cells.
            foreach (Vector3Int c in cellBuffer) occupiedCells[c] = part.Id;
            parts.Add(part.Id, part);
            // Keep our own ids unique after undo/redo or loading (other players' ids don't affect ours).
            if (IsInOwnBlock(part.Id)) nextId = Mathf.Max(nextId, part.Id + 1);
            PartAdded?.Invoke(part);
            return true;
        }

        public bool TryRemove(int id, out PlacedPart removed)
        {
            if (!parts.TryGetValue(id, out removed)) return false;

            catalog.TryGet(removed.PartId, out PartDefinition definition);
            GetCells(definition, removed.Cell, removed.Rotation, cellBuffer);
            foreach (Vector3Int c in cellBuffer) occupiedCells.Remove(c);
            parts.Remove(id);
            PartRemoved?.Invoke(removed);
            return true;
        }

        public bool TrySetColor(int id, Color32 color, out Color32 previous)
        {
            previous = default;
            if (!parts.TryGetValue(id, out PlacedPart part)) return false;

            previous = part.Color;
            PlacedPart changed = part.WithColor(color);
            parts[id] = changed;
            PartChanged?.Invoke(changed);
            return true;
        }

        public bool TrySetConfig(int id, PartConfig config, out PartConfig previous)
        {
            previous = null;
            if (!parts.TryGetValue(id, out PlacedPart part)) return false;

            previous = part.Config;
            PlacedPart changed = part.WithConfig(config ?? PartConfig.Empty);
            parts[id] = changed;
            PartChanged?.Invoke(changed);
            return true;
        }

        /// <summary>Removes every part (used when loading a build).</summary>
        public void Clear()
        {
            var ids = new List<int>(parts.Keys);
            foreach (int id in ids) TryRemove(id, out _);
            nextId = firstId;
            Cleared?.Invoke();
        }

        /// <summary>Fills <paramref name="results"/> with every cell a part covers.</summary>
        public static void GetCells(PartDefinition definition, Vector3Int origin, byte rotation, List<Vector3Int> results)
        {
            results.Clear();
            if (RopeData.IsRope(definition)) return; // a rope hangs between parts and fills no cells
            Vector3Int size = definition != null ? definition.Size : Vector3Int.one;
            Quaternion q = PartRotations.ToQuaternion(rotation);

            for (int x = 0; x < size.x; x++)
            for (int y = 0; y < size.y; y++)
            for (int z = 0; z < size.z; z++)
            {
                // Rotate the offset around the pivot cell, then round back onto the grid.
                Vector3Int offset = Vector3Int.RoundToInt(q * new Vector3(x, y, z));
                results.Add(origin + offset);
            }
        }
    }
}
