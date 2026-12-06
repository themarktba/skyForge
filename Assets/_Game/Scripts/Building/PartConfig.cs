using System.Collections.Generic;
using System.Globalization;
using SkyForge.Parts;

namespace SkyForge.Building
{
    /// <summary>
    /// A placed part's own settings and key bindings, as text (e.g. "power" = "800", "thrust" = "&lt;Keyboard&gt;/space").
    /// Only values the player changed are stored; everything else falls back to the part's defaults.
    ///
    /// It is immutable: "changing" it returns a new copy. That makes it safe to keep the old one in the
    /// undo history and to share between the model, the save file and (later) network messages.
    /// </summary>
    public sealed class PartConfig
    {
        public static readonly PartConfig Empty = new PartConfig(new SortedDictionary<string, string>(), new SortedDictionary<string, string>());

        private readonly SortedDictionary<string, string> settings;
        private readonly SortedDictionary<string, string> keybinds;

        private PartConfig(SortedDictionary<string, string> settings, SortedDictionary<string, string> keybinds)
        {
            this.settings = settings;
            this.keybinds = keybinds;
        }

        /// <summary>Sorted by key, so saves are always written in the same order.</summary>
        public IReadOnlyDictionary<string, string> Settings => settings;
        public IReadOnlyDictionary<string, string> Keybinds => keybinds;
        public bool IsEmpty => settings.Count == 0 && keybinds.Count == 0;

        public PartConfig WithSetting(string key, float value) => WithSetting(key, value.ToString("R", CultureInfo.InvariantCulture));

        public PartConfig WithSetting(string key, string value)
        {
            var copy = new SortedDictionary<string, string>(settings) { [key] = value };
            return new PartConfig(copy, keybinds);
        }

        public PartConfig WithKeybind(string action, string binding)
        {
            var copy = new SortedDictionary<string, string>(keybinds) { [action] = binding };
            return new PartConfig(settings, copy);
        }

        // ---------- Reading values, with the part's defaults as fallback ----------

        /// <summary>The setting's value (clamped to its range), or its default if the player never changed it.</summary>
        public float GetFloat(PartDefinition definition, string key)
        {
            PartSettingDefinition setting = definition != null ? definition.FindSetting(key) : null;
            float fallback = setting != null ? setting.defaultValue : 0f;
            if (!settings.TryGetValue(key, out string text) ||
                !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                return fallback;
            }
            return setting != null ? UnityEngine.Mathf.Clamp(value, setting.min, setting.max) : value;
        }

        public bool GetBool(PartDefinition definition, string key) => GetFloat(definition, key) >= 0.5f;

        /// <summary>The key's Input System path, or its default binding.</summary>
        public string GetBinding(PartDefinition definition, string action)
        {
            if (keybinds.TryGetValue(action, out string binding) && !string.IsNullOrEmpty(binding)) return binding;
            PartKeyDefinition key = definition != null ? definition.FindKey(action) : null;
            return key != null ? key.defaultBinding : "";
        }

        /// <summary>Builds a config from save-file pairs.</summary>
        public static PartConfig From(IEnumerable<KeyValuePair<string, string>> settingPairs, IEnumerable<KeyValuePair<string, string>> keybindPairs)
        {
            var s = new SortedDictionary<string, string>();
            var k = new SortedDictionary<string, string>();
            if (settingPairs != null)
                foreach (var pair in settingPairs) if (!string.IsNullOrEmpty(pair.Key)) s[pair.Key] = pair.Value ?? "";
            if (keybindPairs != null)
                foreach (var pair in keybindPairs) if (!string.IsNullOrEmpty(pair.Key)) k[pair.Key] = pair.Value ?? "";
            return s.Count == 0 && k.Count == 0 ? Empty : new PartConfig(s, k);
        }
    }
}
