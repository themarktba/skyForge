using System.Collections.Generic;
using System.Globalization;
using SkyForge.Building;
using SkyForge.Parts;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SkyForge.UI
{
    /// <summary>
    /// The Configure window: shows one part's settings (with - / + buttons) and its keys.
    /// Click a key button, then press any key or gamepad button to bind it (Esc cancels).
    /// Each action can have several keys (up to <see cref="PartConfig.MaxKeysPerAction"/>): + adds one, x removes one.
    /// Every change is an undoable <see cref="ConfigurePartCommand"/>.
    /// </summary>
    public sealed class ConfigPanel
    {
        private readonly BuildModel model;
        private readonly BuildHistory history;
        private readonly VisualElement panel;
        private readonly Label title;
        private readonly VisualElement body;

        private int partId;
        private InputAction rebindAction;
        private InputActionRebindingExtensions.RebindingOperation rebind;
        private int lastListenFrame = -10;
        private bool refreshAfterCancel = true;

        public bool IsOpen => !panel.ClassListContains("hidden");

        /// <summary>
        /// True while waiting for a key press (and for one frame after), so the key that was just bound
        /// doesn't also switch tools or start driving.
        /// </summary>
        public bool IsListening => rebind != null || Time.frameCount <= lastListenFrame + 1;

        public ConfigPanel(VisualElement parent, BuildModel model, BuildHistory history)
        {
            this.model = model;
            this.history = history;

            panel = new VisualElement();
            panel.AddToClassList("panel");
            panel.AddToClassList("config-panel");
            panel.AddToClassList("hidden");
            parent.Add(panel);

            var header = new VisualElement();
            header.AddToClassList("row");
            title = new Label();
            title.AddToClassList("panel-title");
            header.Add(title);
            header.Add(MakeButton("Close", Close, "small-button"));
            panel.Add(header);

            body = new VisualElement();
            panel.Add(body);

            // Undo / redo / deleting the part all show up here.
            model.PartChanged += part => { if (IsOpen && part.Id == partId) Refresh(); };
            model.PartRemoved += part => { if (IsOpen && part.Id == partId) Close(); };
        }

        public void Open(int id)
        {
            partId = id;
            panel.RemoveFromClassList("hidden");
            Refresh();
        }

        public void Close()
        {
            CancelRebind();
            panel.AddToClassList("hidden");
        }

        private void Refresh()
        {
            body.Clear();
            if (!model.TryGetPart(partId, out PlacedPart part) || !model.Catalog.TryGet(part.PartId, out PartDefinition definition))
            {
                Close();
                return;
            }

            title.text = $"{definition.DisplayName} #{part.Id}";
            if (!definition.IsConfigurable)
            {
                body.Add(MakeLabel("Nothing to set on this part.", "hint"));
                return;
            }

            PartConfig config = part.Config;
            foreach (PartSettingDefinition setting in definition.Settings) body.Add(SettingRow(definition, config, setting));

            if (definition.Keys.Count > 0)
            {
                body.Add(MakeLabel("Keys (click one to change it, + adds another)", "section-label"));
                foreach (PartKeyDefinition key in definition.Keys) body.Add(KeyRow(definition, config, key));
            }

            var footer = new VisualElement();
            footer.AddToClassList("row");
            footer.Add(MakeButton("Defaults", () => Apply(DefaultsOf(definition, config)), "small-button"));
            body.Add(footer);
        }

        private VisualElement SettingRow(PartDefinition definition, PartConfig config, PartSettingDefinition setting)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            row.AddToClassList("config-row");
            row.Add(MakeLabel(setting.label, "config-label"));

            float value = config.GetFloat(definition, setting.key);
            if (setting.isToggle)
            {
                bool on = value >= 0.5f;
                Button toggle = MakeButton(on ? "On" : "Off", () => Apply(config.WithSetting(setting.key, on ? 0f : 1f)), "small-button");
                toggle.EnableInClassList("selected", on);
                row.Add(toggle);
                return row;
            }

            row.Add(MakeLabel(FormatValue(value, setting), "config-value"));
            Button minus = MakeButton("-", () => Apply(config.WithSetting(setting.key, Step(value, setting, -1))), "step-button");
            Button plus = MakeButton("+", () => Apply(config.WithSetting(setting.key, Step(value, setting, +1))), "step-button");
            minus.SetEnabled(value > setting.min + 0.0001f);
            plus.SetEnabled(value < setting.max - 0.0001f);
            row.Add(minus);
            row.Add(plus);
            return row;
        }

        private VisualElement KeyRow(PartDefinition definition, PartConfig config, PartKeyDefinition key)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            row.AddToClassList("config-row");
            row.Add(MakeLabel(key.label, "config-label"));

            // One button per key: click it to change that key, x to remove it, + to add another.
            var keys = new VisualElement();
            keys.AddToClassList("row");
            keys.AddToClassList("key-list");
            row.Add(keys);

            List<string> bindings = config.GetBindings(definition, key.action);
            for (int i = 0; i < bindings.Count; i++)
            {
                int index = i;
                Button button = null;
                button = MakeButton(KeyName(bindings[i]), () => StartRebind(key.action, index, button), "key-button");
                keys.Add(button);
                keys.Add(MakeButton("×", () => RemoveKey(key.action, index), "remove-key-button"));
            }
            if (bindings.Count == 0) keys.Add(MakeLabel("no key", "config-value"));
            if (bindings.Count < PartConfig.MaxKeysPerAction)
            {
                Button add = null;
                add = MakeButton("+", () => StartRebind(key.action, -1, add), "step-button");
                add.tooltip = "Add another key";
                keys.Add(add);
            }
            return row;
        }

        private void RemoveKey(string action, int index)
        {
            if (!model.TryGetPart(partId, out PlacedPart part) || !model.Catalog.TryGet(part.PartId, out PartDefinition definition)) return;
            List<string> bindings = part.Config.GetBindings(definition, action);
            if (index < 0 || index >= bindings.Count) return;
            bindings.RemoveAt(index);
            Apply(part.Config.WithKeybinds(action, bindings));
        }

        // ---------- Changing values ----------

        /// <summary>
        /// Back to the part's defaults, but keeping values the player can't set here
        /// (e.g. where a rope's two ends are tied).
        /// </summary>
        private static PartConfig DefaultsOf(PartDefinition definition, PartConfig config)
        {
            PartConfig result = PartConfig.Empty;
            foreach (var pair in config.Settings)
            {
                if (definition.FindSetting(pair.Key) == null) result = result.WithSetting(pair.Key, pair.Value);
            }
            return result;
        }

        private void Apply(PartConfig newConfig)
        {
            history.Execute(new ConfigurePartCommand(partId, newConfig));
        }

        private static float Step(float value, PartSettingDefinition setting, int direction)
        {
            float next = value + setting.step * direction;
            // Snap to the step grid, so values stay tidy (100, 200... not 137).
            next = setting.min + Mathf.Round((next - setting.min) / setting.step) * setting.step;
            return Mathf.Clamp(next, setting.min, setting.max);
        }

        private static string FormatValue(float value, PartSettingDefinition setting)
        {
            if (!string.IsNullOrEmpty(setting.zeroText) && Mathf.Approximately(value, 0f)) return setting.zeroText;
            string number = Mathf.Approximately(value, Mathf.Round(value))
                ? Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture)
                : value.ToString("0.##", CultureInfo.InvariantCulture);
            return number + setting.unit;
        }

        // ---------- Key binding ----------

        /// <param name="index">Which of the action's keys to change, or -1 to add a new one.</param>
        private void StartRebind(string action, int index, Button button)
        {
            CancelRebind(refresh: false); // (refreshing would replace the button we're about to relabel)
            button.text = "Press a key...";
            button.AddToClassList("confirming");

            // A throwaway action to record the next key press into.
            rebindAction = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/space");
            rebind = rebindAction.PerformInteractiveRebinding(0)
                .WithControlsExcluding("<Mouse>")        // clicking must not bind the mouse button
                .WithControlsExcluding("<Pointer>")
                .WithControlsExcluding("<Touchscreen>")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnComplete(operation =>
                {
                    string path = operation.action.bindings[0].effectivePath;
                    FinishRebind();
                    if (!model.TryGetPart(partId, out PlacedPart part) || !model.Catalog.TryGet(part.PartId, out PartDefinition definition)) return;
                    List<string> bindings = part.Config.GetBindings(definition, action);
                    if (bindings.Contains(path)) { Refresh(); return; } // already one of its keys
                    if (index >= 0 && index < bindings.Count) bindings[index] = path;
                    else bindings.Add(path);
                    Apply(part.Config.WithKeybinds(action, bindings));
                })
                .OnCancel(_ =>
                {
                    FinishRebind();
                    if (refreshAfterCancel && IsOpen) Refresh();
                })
                .Start();
        }

        private void CancelRebind(bool refresh = true)
        {
            if (rebind == null) return;
            refreshAfterCancel = refresh;
            rebind.Cancel(); // calls OnCancel -> FinishRebind
            refreshAfterCancel = true;
        }

        private void FinishRebind()
        {
            lastListenFrame = Time.frameCount;
            rebind?.Dispose();
            rebind = null;
            rebindAction?.Dispose();
            rebindAction = null;
        }

        /// <summary>"&lt;Keyboard&gt;/leftShift" -> "Left Shift", using the player's keyboard layout where possible.</summary>
        public static string KeyName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "(none)";
            return InputControlPath.ToHumanReadableString(path,
                InputControlPath.HumanReadableStringOptions.OmitDevice | InputControlPath.HumanReadableStringOptions.UseShortNames);
        }

        // ---------- Small builders ----------

        private static Label MakeLabel(string text, string cssClass)
        {
            var label = new Label(text);
            label.AddToClassList(cssClass);
            return label;
        }

        private static Button MakeButton(string text, System.Action onClick, string cssClass)
        {
            // Not focusable: otherwise Enter/Space would also "press" the last clicked button.
            var button = new Button(onClick) { text = text, focusable = false };
            button.AddToClassList(cssClass);
            return button;
        }
    }
}
