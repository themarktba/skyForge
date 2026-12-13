using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Core;
using SkyForge.Missions;
using SkyForge.Networking;
using SkyForge.Parts;
using SkyForge.Saving;
using SkyForge.VehiclePhysics;
using SkyForge.Vehicles;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkyForge.UI
{
    /// <summary>
    /// Game overlay (UI Toolkit).
    /// Build mode: tools on the left, parts along the bottom, colours on the right,
    /// undo/redo + status + part count + Builds + Drive along the top.
    /// Drive mode: a small bar with the speed, the controls and a button back to building.
    /// The layout is created in code; the look comes from BuildHud.uss.
    /// On a phone or tablet (or as soon as a finger touches the screen) the root gets the "touch" class:
    /// bigger buttons, rotate buttons instead of R / T / F, and a stick plus buttons for driving.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class BuildHud : MonoBehaviour
    {
        [SerializeField] private BuildController controller;
        [SerializeField] private GameModeController modes;
        [SerializeField] private BalanceMarkers balance;
        [SerializeField] private MultiplayerSession session;
        [SerializeField] private NetworkBuildSync sync;
        [Tooltip("Optional: finger gestures. The HUD tells it which touches land on buttons.")]
        [SerializeField] private TouchGestures touch;
        [Tooltip("Optional: the camera, for the on-screen zoom buttons.")]
        [SerializeField] private OrbitCamera orbitCamera;
        [Tooltip("Runs missions (optional: no Missions button without it).")]
        [SerializeField] private MissionRunner missions;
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
        private Button undoButton, redoButton, driveButton;
        private Label countLabel, statusLabel, speedLabel, driveMessage, partKeysLabel, seatLabel;
        private Button seatButton;
        private BuildsPanel buildsPanel;
        private ConfigPanel configPanel;
        private MultiplayerPanel multiplayerPanel;
        private readonly List<VisualElement> buildPanels = new List<VisualElement>();
        private VisualElement drivePanel;
        private Label liftLegend, balanceHint, weightStat, liftStat, liftDetail;
        private VisualElement hudBox;
        private TouchDrivePanel touchDrive;
        private MissionsPanel missionsPanel;
        private Button missionsButton;
        private Label coinsLabel;
        private bool touchMode;
        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

        // UIDocument creates its root in OnEnable, so we build our UI in Start (runs after every OnEnable).
        private void Start()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            if (styleSheet != null) root.styleSheets.Add(styleSheet);
            BuildLayout();

            controller.StateChanged += Refresh;
            controller.IsPointerOverUI = IsOverUI;
            controller.IsKeyboardCaptured = IsTyping;
            if (touch != null) touch.IsOverUI = IsOverUI;
            modes.IsKeyboardCaptured = IsTyping;
            modes.ModeChanged += OnModeChanged;
            modes.SeatChanged += RefreshDriveInfo;
            if (balance != null) balance.Changed += RefreshBalance;
            Refresh();
            RefreshBalance();
            OnModeChanged(modes.Mode);
        }

        private void Update()
        {
            UpdateTouchMode();
            UpdateSafeArea();
            missionsPanel?.Update();
            // Missions are solo only: no button while in a co-op game.
            missionsButton?.EnableInClassList("hidden", modes.IsCoop);
            // speedLabel is null until the HUD is built (Unity can call Update before that, e.g. right after a reload).
            if (modes.Mode != GameMode.Drive || speedLabel == null) return;
            var riding = modes.Riding;
            float kmh = riding != null ? Mathf.Abs(riding.ForwardSpeed) * 3.6f : 0f;
            speedLabel.text = $"{kmh:0} km/h";
        }

        private void OnDestroy()
        {
            if (controller == null) return;
            controller.StateChanged -= Refresh;
            if (controller.IsPointerOverUI == IsOverUI) controller.IsPointerOverUI = null;
            if (controller.IsKeyboardCaptured == IsTyping) controller.IsKeyboardCaptured = null;
            if (touch != null && touch.IsOverUI == IsOverUI) touch.IsOverUI = null;
            if (modes != null)
            {
                modes.ModeChanged -= OnModeChanged;
                modes.SeatChanged -= RefreshDriveInfo;
            }
            if (balance != null) balance.Changed -= RefreshBalance;
            if (configPanel != null) controller.ConfigureRequested -= configPanel.Open;
            if (missions != null) missions.Changed -= RefreshCoins;
        }

        private void BuildLayout()
        {
            root.Clear();
            var hud = AddContainer(root, "hud");
            hudBox = hud;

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
            buildsPanel = new BuildsPanel(hud, library, () => controller.Model.Count, () => sync == null || !sync.IsGuest);
            AddButton(top, "Builds", "Save / load builds", () => ToggleWindow(buildsPanel.Toggle, buildsPanel.IsOpen), "small-button");
            if (session != null && sync != null)
            {
                // Co-op: host or join a game.
                multiplayerPanel = new MultiplayerPanel(hud, session, sync);
                AddButton(top, "Play together", "Build together with friends", () => ToggleWindow(multiplayerPanel.Toggle, multiplayerPanel.IsOpen), "small-button").AddToClassList("wide-button");
            }
            if (missions != null)
            {
                // Missions: challenges that pay coins. The panel lives outside the build panels so its
                // mission bar and result window can show while driving.
                missionsPanel = new MissionsPanel(hud, missions);
                missionsButton = AddButton(top, "Missions", "Challenges that earn coins", () => ToggleWindow(missionsPanel.Toggle, missionsPanel.IsOpen), "small-button");
                coinsLabel = new Label();
                coinsLabel.AddToClassList("coins");
                top.Add(coinsLabel);
                missions.Changed += RefreshCoins;
                RefreshCoins();
            }
            driveButton = AddButton(top, "Drive", "Drive your build (Enter)", modes.EnterDrive, "small-button");
            driveButton.AddToClassList("accent");
            buildPanels.Add(top);

            // Left: tools.
            var tools = AddPanel(hud, "tool-bar");
            AddToolButton(tools, BuildTool.Place, "Place", "1");
            AddToolButton(tools, BuildTool.Delete, "Delete", "2");
            AddToolButton(tools, BuildTool.Paint, "Paint", "3");
            AddToolButton(tools, BuildTool.Configure, "Configure", "4");
            foreach (string line in new[] { "R / T / F", "rotate", "Shift = back" })
            {
                var hint = new Label(line);
                hint.AddToClassList("hint");
                hint.AddToClassList("desktop-only");
                tools.Add(hint);
            }
            // On a touchscreen there are no R / T / F keys: buttons instead.
            var rotateRow = new VisualElement();
            rotateRow.AddToClassList("row");
            rotateRow.AddToClassList("touch-only");
            tools.Add(rotateRow);
            AddButton(rotateRow, "Turn", "Turn the part", () => controller.Rotate(RotateAxis.Turn), "rotate-button");
            AddButton(rotateRow, "Tilt", "Tilt the part", () => controller.Rotate(RotateAxis.Tilt), "rotate-button");
            AddButton(rotateRow, "Roll", "Roll the part", () => controller.Rotate(RotateAxis.Roll), "rotate-button");
            buildPanels.Add(tools);

            // Configure window: opens when a part is clicked with the Configure tool.
            configPanel = new ConfigPanel(hud, controller.Model, controller.History);
            controller.ConfigureRequested += configPanel.Open;

            // Bottom: parts from the catalog (scrolls sideways when they don't all fit).
            // The scrollbar only appears when needed, so mouse players can reach the last parts.
            var parts = AddPanel(hud, "part-bar");
            var partScroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped,
            };
            partScroll.AddToClassList("part-scroll");
            parts.Add(partScroll);
            foreach (PartDefinition part in controller.Catalog.Parts)
            {
                if (part == null) continue;
                PartDefinition captured = part;
                partButtons[part] = AddButton(partScroll, part.DisplayName, part.DisplayName,
                    () => controller.SelectPart(captured), "part-button");
            }
            buildPanels.Add(parts);

            // Right: colour palette.
            var colors = AddPanel(hud, "color-bar");
            foreach (Color32 color in Palette)
            {
                Color32 captured = color;
                var swatch = new Button(() => controller.SelectColor(captured)) { tooltip = "Colour", focusable = false };
                swatch.AddToClassList("swatch");
                swatch.style.backgroundColor = (Color)color;
                colors.Add(swatch);
                swatches.Add((color, swatch));
            }
            buildPanels.Add(colors);

            BuildBalancePanel(hud);
            BuildDrivePanel(hud);
            touchDrive = new TouchDrivePanel(hud);
            BuildZoomButtons(hud);
        }

        /// <summary>
        /// Top left, touch only: hold + or - to zoom (pinching needs two hands; this works with one thumb).
        /// </summary>
        private void BuildZoomButtons(VisualElement hud)
        {
            if (orbitCamera == null) return;
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("zoom-bar");
            bar.AddToClassList("touch-only");
            hud.Add(bar);
            TouchDrivePanel.AddHoldButton(bar, "-", down => orbitCamera.HeldZoom = down ? -1f : 0f).AddToClassList("zoom-button");
            TouchDrivePanel.AddHoldButton(bar, "+", down => orbitCamera.HeldZoom = down ? 1f : 0f).AddToClassList("zoom-button");
        }

        // ---------- Phones and tablets ----------

        /// <summary>Switches the touch layout on for phones, or when a finger is used (and off again for the mouse).</summary>
        private void UpdateTouchMode()
        {
            bool wanted = Application.isMobilePlatform || (touch != null && touch.IsTouching);
            if (wanted == touchMode) return;
            touchMode = wanted;
            root.EnableInClassList("touch", touchMode);
            RefreshDriveInfo();
        }

        /// <summary>
        /// Keeps the HUD inside the "safe area": away from notches, rounded corners and the home bar.
        /// </summary>
        private void UpdateSafeArea()
        {
            Rect safe = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (safe == lastSafeArea && size == lastScreenSize) return;
            IPanel panel = root?.panel;
            if (panel == null || hudBox == null) return;
            lastSafeArea = safe;
            lastScreenSize = size;

            // Screen y = 0 is the bottom; panel y = 0 is the top.
            Vector2 topLeft = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(safe.xMin, Screen.height - safe.yMax));
            Vector2 bottomRight = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(safe.xMax, Screen.height - safe.yMin));
            Vector2 full = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(Screen.width, Screen.height));
            hudBox.style.left = topLeft.x;
            hudBox.style.top = topLeft.y;
            hudBox.style.right = full.x - bottomRight.x;
            hudBox.style.bottom = full.y - bottomRight.y;
        }

        /// <summary>
        /// Top right: how heavy the build is and how much it can lift, what the two markers mean,
        /// and whether it is balanced.
        /// </summary>
        private void BuildBalancePanel(VisualElement hud)
        {
            var panel = AddPanel(hud, "balance-panel");

            // The two numbers: weight and lift, side by side.
            var stats = new VisualElement();
            stats.AddToClassList("row");
            stats.AddToClassList("stat-row");
            panel.Add(stats);
            weightStat = new Label();
            weightStat.AddToClassList("stat");
            weightStat.AddToClassList("stat-weight");
            stats.Add(weightStat);
            liftStat = new Label();
            liftStat.AddToClassList("stat");
            liftStat.AddToClassList("stat-lift");
            stats.Add(liftStat);
            liftDetail = new Label();
            liftDetail.AddToClassList("stat-detail");
            panel.Add(liftDetail);
            var massLegend = new Label("\u25CF  Centre of mass");
            massLegend.AddToClassList("legend");
            massLegend.AddToClassList("legend-mass");
            panel.Add(massLegend);
            liftLegend = new Label("\u25CF  Centre of lift (wings, balloons)");
            liftLegend.AddToClassList("legend");
            liftLegend.AddToClassList("legend-lift");
            panel.Add(liftLegend);
            balanceHint = new Label();
            balanceHint.AddToClassList("balance-hint");
            panel.Add(balanceHint);
            buildPanels.Add(panel);
        }

        private void RefreshBalance()
        {
            if (balance == null || liftLegend == null) return;
            BalanceInfo info = balance.Info;
            RefreshStats(info);
            liftLegend.EnableInClassList("hidden", !info.HasLift);
            balanceHint.EnableInClassList("hidden", !info.HasLift);
            balanceHint.RemoveFromClassList("good");
            balanceHint.RemoveFromClassList("bad");
            balanceHint.RemoveFromClassList("warn");
            switch (info.Rating)
            {
                case LiftBalance.Ahead:
                    balanceHint.text = "Lift is in front of the mass:\nthe nose will pitch up and flip.\nMove wings back or weight forward.";
                    balanceHint.AddToClassList("bad");
                    break;
                case LiftBalance.Good:
                    balanceHint.text = "Lift just behind the mass:\nstable for flying.";
                    balanceHint.AddToClassList("good");
                    break;
                case LiftBalance.FarBehind:
                    balanceHint.text = "Lift far behind the mass:\nvery stable, but hard to take off.\nUse tail flaps to lift the nose.";
                    balanceHint.AddToClassList("warn");
                    break;
                case LiftBalance.BalloonsAbove:
                    balanceHint.text = "Balloons pull above the mass:\nit hangs upright.";
                    balanceHint.AddToClassList("good");
                    break;
                case LiftBalance.BalloonsBeside:
                    balanceHint.text = "Balloons pull off to one side:\nit will tip over.\nMove them over the mass.";
                    balanceHint.AddToClassList("bad");
                    break;
                case LiftBalance.BalloonsBelow:
                    balanceHint.text = "Balloons pull below the mass:\nit will flip upside down.\nPut them higher up.";
                    balanceHint.AddToClassList("warn");
                    break;
            }
        }

        /// <summary>The weight and lift numbers, and what they mean together.</summary>
        private void RefreshStats(BalanceInfo info)
        {
            weightStat.text = $"Weight  {Kilograms(info.Mass)}";
            liftStat.text = $"Lift  {Kilograms(info.TotalLiftKg)}";
            liftStat.EnableInClassList("none", info.TotalLiftKg <= 0f);

            // Wings only lift while moving, balloons all the time, so say which is which.
            string detail = "";
            if (info.BalloonLiftKg > 0f && info.WingLiftKg > 0f)
                detail = $"Balloons {Kilograms(info.BalloonLiftKg)} + wings ~{Kilograms(info.WingLiftKg)} at 70 km/h";
            else if (info.WingLiftKg > 0f)
                detail = "Wings: about this much at 70 km/h";
            if (info.BalloonLiftKg > 0f && info.HasParts)
            {
                if (detail.Length > 0) detail += "\n";
                detail += info.BalloonLiftKg > info.Mass
                    ? "Balloons alone can lift it"
                    : $"Balloons need {Kilograms(info.Mass - info.BalloonLiftKg)} more to lift it";
            }
            liftDetail.text = detail;
            liftDetail.EnableInClassList("hidden", detail.Length == 0);
            liftDetail.EnableInClassList("good", info.BalloonLiftKg > info.Mass);
        }

        /// <summary>"315 kg", or "1.2 t" for big builds.</summary>
        private static string Kilograms(float kg)
        {
            return kg >= 1000f ? $"{kg / 1000f:0.0} t" : $"{Mathf.RoundToInt(kg)} kg";
        }

        /// <summary>Drive mode bar: back-to-build button, speed, and a reminder of the keys.</summary>
        private void BuildDrivePanel(VisualElement hud)
        {
            drivePanel = AddPanel(hud, "drive-bar");
            var row = new VisualElement();
            row.AddToClassList("row");
            drivePanel.Add(row);

            AddButton(row, "Build", "Back to building (Enter)", modes.EnterBuild, "small-button").AddToClassList("accent");
            speedLabel = new Label("0 km/h");
            speedLabel.AddToClassList("speed");
            row.Add(speedLabel);
            var keys = new Label("W/S  drive     A/D  steer     Space  brake     R  flip upright     C  change seat");
            keys.AddToClassList("drive-keys");
            keys.AddToClassList("desktop-only");
            row.Add(keys);

            var seatRow = new VisualElement();
            seatRow.AddToClassList("row");
            drivePanel.Add(seatRow);
            seatButton = AddButton(seatRow, "Change seat", "Move to the next seat (C)", modes.ChangeSeat, "small-button");
            seatButton.AddToClassList("wide-button");
            seatLabel = new Label();
            seatLabel.AddToClassList("drive-keys");
            seatRow.Add(seatLabel);

            partKeysLabel = new Label();
            partKeysLabel.AddToClassList("part-keys");
            partKeysLabel.AddToClassList("desktop-only"); // on a phone the part buttons have their own labels
            drivePanel.Add(partKeysLabel);

            driveMessage = new Label();
            driveMessage.AddToClassList("panel-message");
            drivePanel.Add(driveMessage);
        }

        private void OnModeChanged(GameMode mode)
        {
            bool driving = mode == GameMode.Drive;
            foreach (VisualElement panel in buildPanels) panel.EnableInClassList("hidden", driving);
            drivePanel.EnableInClassList("hidden", !driving);
            if (driving)
            {
                buildsPanel.Close();
                configPanel.Close();
                multiplayerPanel?.Close();
                missionsPanel?.Close();
            }

            RefreshDriveInfo();
        }

        /// <summary>
        /// The top bar's windows sit in the same place, so only one is open at a time:
        /// opening one closes the others (and the part settings window).
        /// </summary>
        private void ToggleWindow(System.Action toggle, bool isOpen)
        {
            if (!isOpen)
            {
                buildsPanel?.Close();
                multiplayerPanel?.Close();
                missionsPanel?.Close();
                configPanel?.Close();
            }
            toggle();
        }

        private void RefreshCoins()
        {
            if (coinsLabel != null && missionsPanel != null) coinsLabel.text = missionsPanel.CoinsText;
        }

        /// <summary>Drive bar: which seat you're in, and the keys of the machine you drive.</summary>
        private void RefreshDriveInfo()
        {
            touchDrive?.Show(touchMode && modes.Mode == GameMode.Drive && modes.Driven != null);
            if (modes.Mode != GameMode.Drive) return;
            var driven = modes.Driven;
            touchDrive?.SetMachine(driven);
            bool driving = driven != null;
            bool hasPartKeys = driving && driven.KeyHints.Count > 0;
            partKeysLabel.text = hasPartKeys ? string.Join("      ", driven.KeyHints) : "";
            partKeysLabel.EnableInClassList("hidden", !hasPartKeys);

            var seats = modes.Spawner.SeatIds;
            int seatNumber = 0;
            for (int i = 0; i < seats.Count; i++) if (seats[i] == modes.LocalSeatId) seatNumber = i + 1;
            seatLabel.text = seatNumber == 0 ? "" : $"Seat {seatNumber} of {seats.Count}: {(driving ? "you're driving" : "riding along")}";
            seatButton.EnableInClassList("hidden", seats.Count < 2);

            string message = seats.Count == 0 ? "No seat: nothing to steer. Add a Seat to drive your build."
                : seatNumber == 0 ? "Every seat is taken: you're watching. Add more seats to drive together."
                : "";
            driveMessage.text = message;
            driveMessage.EnableInClassList("error", seats.Count == 0);
            driveMessage.EnableInClassList("hidden", message.Length == 0);
        }

        private void Refresh()
        {
            foreach (var pair in toolButtons) pair.Value.EnableInClassList("selected", pair.Key == controller.Tool);
            foreach (var pair in partButtons) pair.Value.EnableInClassList("selected", pair.Key == controller.SelectedPart);
            foreach (var (color, swatch) in swatches) swatch.EnableInClassList("selected", color.Equals(controller.SelectedColor));

            undoButton.SetEnabled(controller.History.CanUndo);
            redoButton.SetEnabled(controller.History.CanRedo);
            driveButton.SetEnabled(controller.Model.Count > 0);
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

        /// <summary>True while a text field (e.g. the build name) has keyboard focus, or a key is being bound.</summary>
        private bool IsTyping()
        {
            if (configPanel != null && configPanel.IsListening) return true; // waiting for a key to bind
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
            // Not focusable: otherwise Enter/Space would also "press" the last clicked button.
            var button = new Button(onClick) { text = text, tooltip = tooltip, focusable = false };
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
