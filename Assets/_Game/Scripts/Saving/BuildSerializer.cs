using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SkyForge.Building;
using UnityEngine;

namespace SkyForge.Saving
{
    /// <summary>Why a saved part could not be loaded.</summary>
    public readonly struct SkippedPart
    {
        public readonly string PartId;
        public readonly Vector3Int Cell;
        public readonly string Reason;

        public SkippedPart(string partId, Vector3Int cell, string reason)
        {
            PartId = partId;
            Cell = cell;
            Reason = reason;
        }

        public override string ToString() => $"{PartId} at {Cell}: {Reason}";
    }

    /// <summary>Result of reading a JSON file. Never throws: problems end up in <see cref="Error"/>.</summary>
    public readonly struct ParseResult
    {
        public readonly BuildSaveFile File;
        public readonly string Error;
        public bool Success => Error == null;

        private ParseResult(BuildSaveFile file, string error)
        {
            File = file;
            Error = error;
        }

        public static ParseResult Ok(BuildSaveFile file) => new ParseResult(file, null);
        public static ParseResult Fail(string error) => new ParseResult(null, error);
    }

    /// <summary>
    /// Converts between the live <see cref="BuildModel"/> and the save-file classes / JSON text.
    /// Pure logic with no file access, so it's easy to unit test.
    /// </summary>
    public static class BuildSerializer
    {
        /// <summary>Bump this when the file format changes, and add an upgrade step below.</summary>
        public const int CurrentFormatVersion = 1;

        // ---------- Model -> file ----------

        public static BuildSaveFile CreateSave(BuildModel model, string name)
        {
            var file = new BuildSaveFile
            {
                formatVersion = CurrentFormatVersion,
                name = name ?? "",
                savedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                gameVersion = Application.version,
            };

            // Sorted by id = the order parts were placed, so the same build always saves the same way.
            foreach (PlacedPart part in model.Parts.OrderBy(p => p.Id))
            {
                var save = new PartSave
                {
                    partId = part.PartId,
                    gridPosition = part.Cell,
                    rotation = part.Rotation,
                    color = ColorToHex(part.Color),
                };
                // Only values the player changed are stored; the rest come from the part's defaults.
                foreach (var pair in part.Config.Settings) save.settings.Add(new SettingSave { key = pair.Key, value = pair.Value });
                foreach (var pair in part.Config.Keybinds) save.keybinds.Add(new KeybindSave { action = pair.Key, binding = pair.Value });
                file.parts.Add(save);
            }
            return file;
        }

        public static string ToJson(BuildSaveFile file, bool pretty = true) => JsonUtility.ToJson(file, pretty);

        // ---------- JSON -> file ----------

        public static ParseResult FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return ParseResult.Fail("The file is empty.");

            BuildSaveFile file;
            try
            {
                file = JsonUtility.FromJson<BuildSaveFile>(json);
            }
            catch (Exception e)
            {
                return ParseResult.Fail($"The file isn't valid build data ({e.Message}).");
            }

            if (file == null || file.formatVersion <= 0)
                return ParseResult.Fail("The file isn't a SkyForge build.");
            if (file.formatVersion > CurrentFormatVersion)
                return ParseResult.Fail($"This build was saved by a newer version of the game (format {file.formatVersion}). Please update.");

            Upgrade(file);
            file.parts ??= new List<PartSave>();
            return ParseResult.Ok(file);
        }

        /// <summary>
        /// Brings an older file up to <see cref="CurrentFormatVersion"/>, one version at a time.
        /// Example for the future:  if (file.formatVersion == 1) { ...change data...; file.formatVersion = 2; }
        /// </summary>
        private static void Upgrade(BuildSaveFile file)
        {
            // No older formats exist yet.
            file.formatVersion = CurrentFormatVersion;
        }

        // ---------- File -> model ----------

        /// <summary>
        /// Replaces everything in <paramref name="model"/> with the saved parts.
        /// Parts that can't be placed (unknown type, overlapping, outside the zone, over the limit)
        /// are skipped and returned, instead of failing the whole load.
        /// </summary>
        public static List<SkippedPart> ApplyTo(BuildModel model, BuildSaveFile file)
        {
            var skipped = new List<SkippedPart>();
            model.Clear();

            foreach (PartSave saved in file.parts)
            {
                if (saved == null) continue;

                if (saved.rotation < 0 || saved.rotation >= PartRotations.Count)
                {
                    skipped.Add(new SkippedPart(saved.partId, saved.gridPosition, "invalid rotation"));
                    continue;
                }

                byte rotation = (byte)saved.rotation;
                PlacementResult check = model.CanPlace(saved.partId, saved.gridPosition, rotation);
                if (check != PlacementResult.Ok)
                {
                    skipped.Add(new SkippedPart(saved.partId, saved.gridPosition, Describe(check)));
                    continue;
                }

                PartConfig config = PartConfig.From(
                    saved.settings?.Where(s => s != null).Select(s => new KeyValuePair<string, string>(s.key, s.value)),
                    saved.keybinds?.Where(k => k != null).Select(k => new KeyValuePair<string, string>(k.action, k.binding)));
                var part = new PlacedPart(model.AllocateId(), saved.partId, saved.gridPosition, rotation, HexToColor(saved.color), config);
                model.TryAdd(part);
            }
            return skipped;
        }

        // ---------- Helpers ----------

        public static string ColorToHex(Color32 color)
        {
            return color.a == 255
                ? "#" + ColorUtility.ToHtmlStringRGB(color)
                : "#" + ColorUtility.ToHtmlStringRGBA(color);
        }

        /// <summary>Parses "#RRGGBB" or "#RRGGBBAA". Bad values fall back to white.</summary>
        public static Color32 HexToColor(string hex)
        {
            return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color color)
                ? (Color32)color
                : new Color32(255, 255, 255, 255);
        }

        private static string Describe(PlacementResult result)
        {
            switch (result)
            {
                case PlacementResult.UnknownPart: return "unknown part type";
                case PlacementResult.Overlap: return "overlaps another part";
                case PlacementResult.OutsideZone: return "outside the build zone";
                case PlacementResult.PartLimit: return "part limit reached";
                default: return result.ToString();
            }
        }
    }
}
