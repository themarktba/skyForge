using System;
using SkyForge.Saving;
using UnityEngine.UIElements;

namespace SkyForge.UI
{
    /// <summary>
    /// The "Builds" window: type a name and Save, or Load / Delete a saved build, or start a New one.
    /// Anything that throws away work (load over a build, overwrite, delete, new) asks for a second click.
    /// </summary>
    public sealed class BuildsPanel
    {
        private const long ConfirmTimeoutMs = 3000;

        private readonly BuildLibrary library;
        private readonly Func<int> getPartCount;
        private readonly Func<bool> canReplaceBuild;
        private readonly VisualElement panel;
        private readonly TextField nameField;
        private readonly ScrollView list;
        private readonly Label message;

        public bool IsOpen => !panel.ClassListContains("hidden");

        /// <param name="canReplaceBuild">False while in someone else's game: only the host may load or start a build.</param>
        public BuildsPanel(VisualElement parent, BuildLibrary library, Func<int> getPartCount, Func<bool> canReplaceBuild = null)
        {
            this.library = library;
            this.getPartCount = getPartCount;
            this.canReplaceBuild = canReplaceBuild ?? (() => true);

            panel = new VisualElement();
            panel.AddToClassList("panel");
            panel.AddToClassList("builds-panel");
            panel.AddToClassList("hidden");
            parent.Add(panel);

            // Header: title + close.
            var header = new VisualElement();
            header.AddToClassList("row");
            var title = new Label("Builds");
            title.AddToClassList("panel-title");
            header.Add(title);
            var close = new Button(Close) { text = "Close", focusable = false };
            close.AddToClassList("small-button");
            header.Add(close);
            panel.Add(header);

            // Name + Save + New.
            var saveRow = new VisualElement();
            saveRow.AddToClassList("row");
            nameField = new TextField { value = "My Build", maxLength = 60 };
            nameField.AddToClassList("name-field");
            saveRow.Add(nameField);
            Button save = null;
            save = new Button(() => OnSave(save)) { text = "Save", focusable = false };
            save.AddToClassList("small-button");
            saveRow.Add(save);
            Button newBuild = null;
            newBuild = new Button(() => OnNew(newBuild)) { text = "New", focusable = false };
            newBuild.AddToClassList("small-button");
            saveRow.Add(newBuild);
            panel.Add(saveRow);

            message = new Label();
            message.AddToClassList("panel-message");
            panel.Add(message);

            list = new ScrollView();
            list.AddToClassList("build-list");
            panel.Add(list);

            // The buttons can't take keyboard focus, so clicking anywhere else in the window
            // hands the keyboard back from the name field to the game.
            panel.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (!(evt.target is VisualElement target) || (target != nameField && !nameField.Contains(target)))
                    nameField.Blur();
            }, TrickleDown.TrickleDown);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            panel.RemoveFromClassList("hidden");
            ShowMessage("", false);
            RefreshList();
        }

        public void Close()
        {
            panel.AddToClassList("hidden");
            nameField.Blur(); // give the keyboard back to building
        }

        private void RefreshList()
        {
            list.Clear();
            var names = library.ListBuilds();
            if (names.Count == 0)
            {
                var empty = new Label("No saved builds yet.");
                empty.AddToClassList("hint");
                list.Add(empty);
                return;
            }

            foreach (string name in names)
            {
                var row = new VisualElement();
                row.AddToClassList("row");
                row.AddToClassList("build-row");

                var label = new Label(name);
                label.AddToClassList("build-name");
                row.Add(label);

                string captured = name;
                Button load = null;
                load = new Button(() => OnLoad(captured, load)) { text = "Load", focusable = false };
                load.AddToClassList("small-button");
                row.Add(load);

                Button delete = null;
                delete = new Button(() => OnDelete(captured, delete)) { text = "Delete", focusable = false };
                delete.AddToClassList("small-button");
                delete.AddToClassList("danger");
                row.Add(delete);

                list.Add(row);
            }
        }

        // ---------- Actions ----------

        private void OnSave(Button button)
        {
            string name = BuildStorage.MakeSafeName(nameField.value);
            if (library.Exists(name) && !Confirm(button, "Overwrite?")) return;

            Report(library.Save(name));
            RefreshList();
        }

        private void OnLoad(string name, Button button)
        {
            if (!CheckCanReplace()) return;
            if (getPartCount() > 0 && !Confirm(button, "Replace?")) return;

            BuildLibrary.Result result = library.Load(name);
            Report(result);
            if (result.Success) nameField.value = name;
        }

        private void OnDelete(string name, Button button)
        {
            if (!Confirm(button, "Sure?")) return;
            Report(library.Delete(name));
            RefreshList();
        }

        private void OnNew(Button button)
        {
            if (!CheckCanReplace()) return;
            if (getPartCount() > 0 && !Confirm(button, "Clear?")) return;
            library.NewBuild();
            ShowMessage("Started a new build.", false);
        }

        private bool CheckCanReplace()
        {
            if (canReplaceBuild()) return true;
            ShowMessage("Only the host can load or start a new build. You can still save a copy.", true);
            return false;
        }

        private void Report(BuildLibrary.Result result)
        {
            string text = result.Message;
            // Show up to three skipped parts so the player knows what went missing.
            for (int i = 0; i < result.Skipped.Count && i < 3; i++) text += $"\n• {result.Skipped[i]}";
            if (result.Skipped.Count > 3) text += $"\n• ...and {result.Skipped.Count - 3} more";
            ShowMessage(text, !result.Success);
        }

        private void ShowMessage(string text, bool isError)
        {
            message.text = text;
            message.EnableInClassList("error", isError);
        }

        /// <summary>
        /// Two-click confirmation: the first click relabels the button (e.g. "Sure?") and returns false;
        /// a second click within 3 seconds returns true. Otherwise the button resets.
        /// </summary>
        private static bool Confirm(Button button, string question)
        {
            if (button.ClassListContains("confirming"))
            {
                Reset(button);
                return true;
            }

            button.userData = button.text; // remember the original label
            button.text = question;
            button.AddToClassList("confirming");
            button.schedule.Execute(() => Reset(button)).StartingIn(ConfirmTimeoutMs);
            return false;
        }

        private static void Reset(Button button)
        {
            if (!button.ClassListContains("confirming")) return;
            button.RemoveFromClassList("confirming");
            if (button.userData is string original) button.text = original;
        }
    }
}
