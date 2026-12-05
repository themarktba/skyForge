using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Parts;
using SkyForge.Saving;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkyForge.UI
{
    /// <summary>
    /// Build-mode overlay (UI Toolkit): tools on the left, parts along the bottom,
    /// colours on the right, undo/redo + part count + status along the top.
    /// The layout is created in code; the look comes from BuildHud.uss.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class BuildHud : MonoBehaviour
    {
        [SerializeField] private BuildController controller;
        [SerializeField] private StyleSheet styleSheet;

        // Our own starter palette. A full colour picker can come later.
        private static readonly Color32[] Palette =
        {
            new Color32(236, 236, 232, 255), new Color32(160, 164, 168, 255),
            new Color32(84, 88, 94, 255),    new Color32(34, 36, 40, 255),
            new Color32(214, 64, 56, 255),   new Color32(240, 130, 44, 255),
            new Color32(246, 200, 60, 255),  new Color32(150, 200, 66, 255),
            new Color32(56, 150, 84, 255),   new Color32(48, 170, 170, 255),
            new Color32(70, 140, 220, 255),  new Color32(38, 72, 150, 255),
            new Color32(130, 84, 190, 255),  new Color32(226, 110, 170, 255),
            new Color32(140, 96, 62, 255),   new Color32(210, 180, 140, 255),
        };

        private VisualElement root;
        private readonly Dictionary<BuildTool, Button> toolButtons = new Dictionary<BuildTool, Button>();
        private readonly Dictionary<PartDefinition, Button> partButtons = new Dictionary<PartDefinition, Button>();
        private readonly List<(Color32 color, VisualElement swatch)> swatches = new List<(Color32, VisualElement)>();
        private Button undoButton, redoButton;
        private Label countLabel, statusLabel;
        private BuildsPanel buildsPanel;

        // UIDocument creates its root in OnEnable, so we build our UI in Start (runs after every OnEnable).
        private void Start()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            if (styleSheet != null) root.styleSheets.Add(styleSheet);
            BuildLayout();

            controller.StateChanged += Refresh;
            controller.IsPointerOverUI = IsOverUI;
            controller.IsKeyboardCaptured = IsTyping;
            Refresh();
        }

        private void OnDestroy()
        {
            if (controller == null) return;
            controller.StateChanged -= Refresh;
            if (controller.IsPointerOverUI == IsOverUI) controller.IsPointerOverUI = null;
            if (controller.IsKeyboardCaptured == IsTyping) controller.IsKeyboardCaptured = null;
        }

        private void BuildLayout()
        {
            root.Clear();
            var hud = AddContainer(root, "hud");

            // Top bar: undo / redo, status, part counter.
            var top = AddPanel(hud, "top-bar");
            undoButton = AddButton(top, "Undo", "Undo (Ctrl+Z)", controller.Undo, "small-button");
            redoButton = AddButton(top, "Redo", "Redo (Ctrl+Y)", controller.Redo, "small-button");
            statusLabel = new Label { name = "status" };
            statusLabel.AddToClassList("status");
            top.Add(statusLabel);
            countLabel = new Label();
            countLabel.AddToClassList("count");
            top.Add(countLabel);

            // Save / load window, opened from the top bar.
            var library = new BuildLibrary(controller.Model, controller.History, new BuildStorage(BuildStorage.DefaultDirectory));
            buildsPanel = new BuildsPanel(hud, library, () => controller.Model.Count);
            AddButton(top, "Builds", "Save / load builds", buildsPanel.Toggle, "small-button");

            // Left: tools.
            var tools = AddPanel(hud, "tool-bar");
            AddToolButton(tools, BuildTool.Place, "Place", "1");
            AddToolButton(tools, BuildTool.Delete, "Delete", "2");
            AddToolButton(tools, BuildTool.Paint, "Paint", "3");
            foreach (string line in new[] { "R / T / F", "rotate", "Shift = back" })
            {
                var hint = new Label(line);
                hint.AddToClassList("hint");
                tools.Add(hint);
            }

            // Bottom: parts from the catalog.
            var parts = AddPanel(hud, "part-bar");
            foreach (PartDefinition part in controller.Catalog.Parts)
            {
                if (part == null) continue;
                PartDefinition captured = part;
                partButtons[part] = AddButton(parts, part.DisplayName, part.DisplayName,
                    () => controller.SelectPart(captured), "part-button");
            }

            // Right: colour palette.
            var colors = AddPanel(hud, "color-bar");
            foreach (Color32 color in Palette)
            {
                Color32 captured = color;
                var swatch = new Button(() => controller.SelectColor(captured)) { tooltip = "Colour" };
                swatch.AddToClassList("swatch");
                swatch.style.backgroundColor = (Color)color;
                colors.Add(swatch);
                swatches.Add((color, swatch));
            }
        }

        private void Refresh()
        {
            foreach (var pair in toolButtons) pair.Value.EnableInClassList("selected", pair.Key == controller.Tool);
            foreach (var pair in partButtons) pair.Value.EnableInClassList("selected", pair.Key == controller.SelectedPart);
            foreach (var (color, swatch) in swatches) swatch.EnableInClassList("selected", color.Equals(controller.SelectedColor));

            undoButton.SetEnabled(controller.History.CanUndo);
            redoButton.SetEnabled(controller.History.CanRedo);
            countLabel.text = $"Parts {controller.Model.Count} / {controller.Model.Rules.MaxParts}";
            statusLabel.text = controller.Status;
        }

        /// <summary>True when the pointer is over one of our panels, so the world shouldn't react.</summary>
        private bool IsOverUI(Vector2 screenPosition)
        {
            IPanel panel = root?.panel;
            if (panel == null) return false;

            // Screen space has y = 0 at the bottom; UI Toolkit panels have y = 0 at the top.
            var flipped = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            Vector2 panelPosition = RuntimePanelUtils.ScreenToPanel(panel, flipped);
            return panel.Pick(panelPosition) != null; // layout containers are set to ignore picking
        }

        /// <summary>True while a text field (e.g. the build name) has keyboard focus.</summary>
        private bool IsTyping()
        {
            var focused = root?.panel?.focusController?.focusedElement as VisualElement;
            return focused != null && (focused is TextField || focused.GetFirstAncestorOfType<TextField>() != null);
        }

        // ---------- Small builders ----------

        private void AddToolButton(VisualElement parent, BuildTool tool, string label, string key)
        {
            toolButtons[tool] = AddButton(parent, $"{label}\n<size=80%>{key}</size>", $"{label} ({key})",
                () => controller.SetTool(tool), "tool-button");
        }

        private static Button AddButton(VisualElement parent, string text, string tooltip, System.Action onClick, string cssClass)
        {
            var button = new Button(onClick) { text = text, tooltip = tooltip };
            button.AddToClassList(cssClass);
            parent.Add(button);
            return button;
        }

        /// <summary>An invisible layout box that lets clicks pass through to the world.</summary>
        private static VisualElement AddContainer(VisualElement parent, string cssClass)
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList(cssClass);
            parent.Add(element);
            return element;
        }

        /// <summary>A visible panel that blocks clicks.</summary>
        private static VisualElement AddPanel(VisualElement parent, string cssClass)
        {
            var element = new VisualElement();
            element.AddToClassList("panel");
            element.AddToClassList(cssClass);
            parent.Add(element);
            return element;
        }
    }
}
