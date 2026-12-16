using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>The limits a build must stay within.</summary>
    public sealed class BuildRules
    {
        /// <summary>Cells parts may occupy. Min is inclusive, max is exclusive.</summary>
        public BoundsInt Zone { get; }
        public int MaxParts { get; }

        public BuildRules(BoundsInt zone, int maxParts)
        {
            Zone = zone;
            MaxParts = Mathf.Max(1, maxParts);
        }
    }

    /// <summary>Why a placement was allowed or refused.</summary>
    public enum PlacementResult
    {
        Ok,
        Overlap,
        OutsideZone,
        PartLimit,
        UnknownPart,
    }
}
