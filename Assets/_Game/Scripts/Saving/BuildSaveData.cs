using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Saving
{
    // These classes ARE the save-file format. Field names become JSON keys, so renaming a field
    // breaks old saves. To change the format: bump BuildSerializer.CurrentFormatVersion and add an
    // upgrade step in BuildSerializer.Upgrade().

    /// <summary>A whole saved build (one .json file).</summary>
    [Serializable]
    public class BuildSaveFile
    {
        public int formatVersion;
        public string name = "";
        public string savedAtUtc = "";
        public string gameVersion = "";
        public List<PartSave> parts = new List<PartSave>();
    }

    /// <summary>One part in a saved build.</summary>
    [Serializable]
    public class PartSave
    {
        public string partId = "";
        public Vector3Int gridPosition;
        /// <summary>Index 0-23 into PartRotations.</summary>
        public int rotation;
        /// <summary>Hex colour, e.g. "#E6E6E6".</summary>
        public string color = "#FFFFFF";
        /// <summary>Part settings (speed, power...). Filled from Milestone 5.</summary>
        public List<SettingSave> settings = new List<SettingSave>();
        /// <summary>Key bindings for powered parts. Filled from Milestone 5.</summary>
        public List<KeybindSave> keybinds = new List<KeybindSave>();
    }

    /// <summary>
    /// One setting as text. (Unity's JsonUtility can't save dictionaries, so we use a list of pairs.)
    /// </summary>
    [Serializable]
    public class SettingSave
    {
        public string key = "";
        public string value = "";
    }

    [Serializable]
    public class KeybindSave
    {
        /// <summary>What the key does, e.g. "thrust" or "steerLeft".</summary>
        public string action = "";
        /// <summary>Input System binding path, e.g. "&lt;Keyboard&gt;/space".</summary>
        public string binding = "";
    }
}
