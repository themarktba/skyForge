using System;

namespace SkyForge.Parts
{
    /// <summary>
    /// One number the player can change on a part with the Configure tool (e.g. a thruster's power).
    /// Toggles are numbers too: 0 = off, 1 = on.
    /// </summary>
    [Serializable]
    public class PartSettingDefinition
    {
        public string key = "";       // stored in save files: never rename
        public string label = "";
        public float defaultValue;
        public float min;
        public float max = 1f;
        public float step = 1f;
        public bool isToggle;
        public string unit = "";      // shown after the number, e.g. "°/s"
        public string zeroText = "";  // shown instead of the number when it is 0 (e.g. "No limit"); "" = show 0

        public PartSettingDefinition() { }

        public PartSettingDefinition(string key, string label, float defaultValue, float min, float max, float step, string unit = "")
        {
            this.key = key;
            this.label = label;
            this.defaultValue = defaultValue;
            this.min = min;
            this.max = max;
            this.step = step;
            this.unit = unit;
        }

        public static PartSettingDefinition Toggle(string key, string label, bool defaultOn)
        {
            return new PartSettingDefinition(key, label, defaultOn ? 1f : 0f, 0f, 1f, 1f) { isToggle = true };
        }
    }

    /// <summary>One key the player can bind on a part (e.g. a hinge's "Turn +").</summary>
    [Serializable]
    public class PartKeyDefinition
    {
        public string action = "";         // stored in save files: never rename
        public string label = "";
        public string defaultBinding = ""; // an Input System path, e.g. "<Keyboard>/e"

        public PartKeyDefinition() { }

        public PartKeyDefinition(string action, string label, string defaultBinding)
        {
            this.action = action;
            this.label = label;
            this.defaultBinding = defaultBinding;
        }
    }
}
