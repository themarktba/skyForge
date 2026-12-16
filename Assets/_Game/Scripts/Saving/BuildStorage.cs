using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace SkyForge.Saving
{
    /// <summary>
    /// Reads and writes build files in one folder. Only deals with text and file names;
    /// <see cref="BuildSerializer"/> handles what's inside.
    /// </summary>
    public sealed class BuildStorage
    {
        public const string Extension = ".json";
        private const int MaxNameLength = 60;

        public string Directory { get; }

        /// <summary>Default location: the per-user data folder Unity provides on every platform.</summary>
        public static string DefaultDirectory => Path.Combine(Application.persistentDataPath, "Builds");

        public BuildStorage(string directory)
        {
            Directory = directory;
        }

        /// <summary>Build names, newest first.</summary>
        public List<string> List()
        {
            if (!System.IO.Directory.Exists(Directory)) return new List<string>();
            return new DirectoryInfo(Directory)
                .GetFiles("*" + Extension)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f.Name))
                .ToList();
        }

        public bool Exists(string name) => File.Exists(PathFor(name));

        /// <summary>Writes the file. Returns the (cleaned-up) name it was saved under.</summary>
        public string Write(string name, string json)
        {
            string safeName = MakeSafeName(name);
            System.IO.Directory.CreateDirectory(Directory);
            string path = PathFor(safeName);

            // Write to a temporary file first, then swap it in. If the game crashes mid-write,
            // the old save is still intact instead of half-overwritten.
            string temp = path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            return safeName;
        }

        public string Read(string name) => File.ReadAllText(PathFor(name), Encoding.UTF8);

        public bool Delete(string name)
        {
            string path = PathFor(name);
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }

        public string PathFor(string name) => Path.Combine(Directory, MakeSafeName(name) + Extension);

        /// <summary>
        /// Turns any text into a usable file name: removes characters Windows/Android/iOS don't
        /// allow, trims spaces and dots, and limits the length. Empty names become "Untitled".
        /// </summary>
        public static string MakeSafeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Untitled";

            char[] invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(name.Length);
            foreach (char c in name.Trim())
            {
                // Also replace '/' and '\' etc. explicitly: the invalid list differs per OS.
                bool bad = Array.IndexOf(invalid, c) >= 0 || c == '/' || c == '\\' || c == ':' || c == '*'
                           || c == '?' || c == '"' || c == '<' || c == '>' || c == '|' || char.IsControl(c);
                builder.Append(bad ? '_' : c);
            }

            string safe = builder.ToString().Trim().TrimEnd('.');
            if (safe.Length > MaxNameLength) safe = safe.Substring(0, MaxNameLength).TrimEnd();
            return safe.Length == 0 ? "Untitled" : safe;
        }
    }
}
