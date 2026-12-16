using System;
using System.Collections.Generic;
using SkyForge.Building;

namespace SkyForge.Saving
{
    /// <summary>
    /// Save / load / delete for the current build. Glues together the model, the serializer
    /// and the storage, and turns any problem into a friendly message instead of an exception.
    /// </summary>
    public sealed class BuildLibrary
    {
        public readonly struct Result
        {
            public readonly bool Success;
            public readonly string Message;
            /// <summary>The name actually used (saving may clean up the name).</summary>
            public readonly string Name;
            /// <summary>For loads: parts that couldn't be placed.</summary>
            public readonly IReadOnlyList<SkippedPart> Skipped;

            public Result(bool success, string message, string name = null, IReadOnlyList<SkippedPart> skipped = null)
            {
                Success = success;
                Message = message;
                Name = name;
                Skipped = skipped ?? Array.Empty<SkippedPart>();
            }
        }

        private readonly BuildModel model;
        private readonly BuildHistory history;
        private readonly BuildStorage storage;

        public BuildLibrary(BuildModel model, BuildHistory history, BuildStorage storage)
        {
            this.model = model ?? throw new ArgumentNullException(nameof(model));
            this.history = history;
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public List<string> ListBuilds()
        {
            try { return storage.List(); }
            catch (Exception) { return new List<string>(); }
        }

        public bool Exists(string name) => storage.Exists(name);

        public Result Save(string name)
        {
            if (model.Count == 0) return new Result(false, "Nothing to save yet.");
            try
            {
                string safeName = BuildStorage.MakeSafeName(name);
                BuildSaveFile file = BuildSerializer.CreateSave(model, safeName);
                string savedAs = storage.Write(safeName, BuildSerializer.ToJson(file));
                return new Result(true, $"Saved \"{savedAs}\" ({model.Count} parts).", savedAs);
            }
            catch (Exception e)
            {
                return new Result(false, $"Couldn't save: {e.Message}");
            }
        }

        public Result Load(string name)
        {
            string json;
            try { json = storage.Read(name); }
            catch (Exception e) { return new Result(false, $"Couldn't open \"{name}\": {e.Message}"); }

            ParseResult parsed = BuildSerializer.FromJson(json);
            if (!parsed.Success) return new Result(false, $"Couldn't load \"{name}\": {parsed.Error}");

            List<SkippedPart> skipped = BuildSerializer.ApplyTo(model, parsed.File);
            // Undo steps refer to the old build, so they no longer make sense.
            history?.Clear();

            string message = skipped.Count == 0
                ? $"Loaded \"{name}\" ({model.Count} parts)."
                : $"Loaded \"{name}\" ({model.Count} parts, {skipped.Count} skipped).";
            return new Result(true, message, name, skipped);
        }

        public Result Delete(string name)
        {
            try
            {
                return storage.Delete(name)
                    ? new Result(true, $"Deleted \"{name}\".", name)
                    : new Result(false, $"\"{name}\" doesn't exist.");
            }
            catch (Exception e)
            {
                return new Result(false, $"Couldn't delete: {e.Message}");
            }
        }

        /// <summary>Removes every part (after which the build can't be undone back).</summary>
        public void NewBuild()
        {
            model.Clear();
            history?.Clear();
        }
    }
}
