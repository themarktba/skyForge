using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// One undoable change to a build. Commands carry only plain data, so in Milestone 7
    /// the same objects can be sent to the host as "build actions".
    /// </summary>
    public interface IBuildCommand
    {
        /// <summary>Applies the change. Returns false (and changes nothing) if it isn't valid anymore.</summary>
        bool Execute(BuildModel model);

        /// <summary>Reverts a change that Execute applied.</summary>
        bool Undo(BuildModel model);
    }

    public sealed class PlacePartCommand : IBuildCommand
    {
        private readonly PlacedPart part;

        public PlacePartCommand(PlacedPart part) => this.part = part;

        public bool Execute(BuildModel model) => model.TryAdd(part);
        public bool Undo(BuildModel model) => model.TryRemove(part.Id, out _);
    }

    /// <summary>Deletes a part, and every rope tied to it (undo brings them all back).</summary>
    public sealed class RemovePartCommand : IBuildCommand
    {
        private readonly int partId;
        private PlacedPart removed; // remembered so Undo can put it back exactly (same id, colour...)
        private List<PlacedPart> removedRopes = new List<PlacedPart>();

        public RemovePartCommand(int partId) => this.partId = partId;

        public bool Execute(BuildModel model)
        {
            if (!model.TryGetPart(partId, out PlacedPart part)) return false;
            removedRopes = RopeData.FindRopesOn(model, part);
            foreach (PlacedPart rope in removedRopes) model.TryRemove(rope.Id, out _);
            return model.TryRemove(partId, out removed);
        }

        public bool Undo(BuildModel model)
        {
            if (!model.TryAdd(removed)) return false;
            foreach (PlacedPart rope in removedRopes) model.TryAdd(rope);
            return true;
        }
    }

    public sealed class PaintPartCommand : IBuildCommand
    {
        private readonly int partId;
        private readonly Color32 color;
        private Color32 previousColor;

        public PaintPartCommand(int partId, Color32 color)
        {
            this.partId = partId;
            this.color = color;
        }

        public bool Execute(BuildModel model) => model.TrySetColor(partId, color, out previousColor);
        public bool Undo(BuildModel model) => model.TrySetColor(partId, previousColor, out _);
    }

    /// <summary>Changes a part's settings / key bindings (Configure tool).</summary>
    public sealed class ConfigurePartCommand : IBuildCommand
    {
        private readonly int partId;
        private readonly PartConfig config;
        private PartConfig previous;

        public ConfigurePartCommand(int partId, PartConfig config)
        {
            this.partId = partId;
            this.config = config;
        }

        public bool Execute(BuildModel model) => model.TrySetConfig(partId, config, out previous);
        public bool Undo(BuildModel model) => model.TrySetConfig(partId, previous, out _);
    }
}
