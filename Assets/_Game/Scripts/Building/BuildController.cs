using System;
using SkyForge.Core;
using SkyForge.Parts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Building
{
    /// <summary>
    /// The local player's building "hands": reads input, works out what the pointer is aiming at,
    /// shows the ghost, and turns clicks into build commands.
    ///
    /// Keys: 1/2/3/4 = Place/Delete/Paint/Configure, R/T/F = turn/tilt/roll (hold Shift to reverse),
    ///       Ctrl+Z = undo, Ctrl+Y = redo, left click = use tool.
    /// Touch: rest a finger on the world to see the ghost there, lift it (without dragging) to use the tool.
    /// Rope (picked in the parts bar): click the first part, then the second; Esc cancels.
    /// </summary>
    public class BuildController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private InputActionAsset controls;
        [SerializeField] private PartCatalog catalog;
        [SerializeField] private BuildZone zone;
        [SerializeField] private BuildView view;
        [SerializeField] private GhostPreview ghost;
        [SerializeField] private Camera viewCamera;
        [Tooltip("Optional: finger gestures, for phones and tablets.")]
        [SerializeField] private TouchGestures touch;

        [Header("Settings")]
        [Tooltip("How many steps each player can undo (spec: at least 50).")]
        [SerializeField] private int undoSteps = 100;
        [SerializeField] private float maxReach = 500f;
        [SerializeField] private Color32 startColor = new Color32(230, 230, 230, 255);

        [Header("Ghost colours")]
        [SerializeField] private Color validColor = new Color(0.35f, 1f, 0.45f, 0.45f);
        [SerializeField] private Color invalidColor = new Color(1f, 0.25f, 0.2f, 0.45f);
        [SerializeField] private Color deleteColor = new Color(1f, 0.15f, 0.1f, 0.55f);
        [SerializeField] private Color configureColor = new Color(0.25f, 0.8f, 1f, 0.5f);

        /// <summary>Raised whenever something the HUD shows has changed.</summary>
        public event Action StateChanged;

        /// <summary>Raised when the player clicks a part with the Configure tool (the part's id).</summary>
        public event Action<int> ConfigureRequested;

        /// <summary>Set by the HUD: returns true when a screen position is over UI (so clicks don't build).</summary>
        public Func<Vector2, bool> IsPointerOverUI { get; set; }

        /// <summary>Set by the HUD: returns true while the player is typing in a text field (so keys don't build).</summary>
        public Func<bool> IsKeyboardCaptured { get; set; }

        public BuildModel Model { get; private set; }
        public BuildHistory History { get; private set; }
        public PartCatalog Catalog => catalog;
        public BuildTool Tool { get; private set; } = BuildTool.Place;
        public PartDefinition SelectedPart { get; private set; }
        public Color32 SelectedColor { get; private set; }
        public byte Rotation { get; private set; } = PartRotations.Identity;
        public string Status { get; private set; } = "";

        // A rope in progress: its first end is tied, waiting for the second click.
        private bool hasRopeStart;
        private RopeEnd ropeStart;
        private int ropeStartPartId;

        /// <summary>True while the Rope is picked with the Place tool.</summary>
        public bool IsPlacingRope => Tool == BuildTool.Place && RopeData.IsRope(SelectedPart);

        private InputActionMap buildMap;
        private InputAction point, use, turn, tilt, roll, reverse, toolPlace, toolDelete, toolPaint, toolConfigure, undo, redo;

        private void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            SelectedColor = startColor;
            if (catalog.Parts.Count > 0) SelectedPart = catalog.Parts[0];

            Model = new BuildModel(catalog, zone.CreateRules());
            History = new BuildHistory(Model, undoSteps);
            view.Bind(Model);

            Model.PartAdded += _ => NotifyChanged();
            Model.PartRemoved += _ => NotifyChanged();
            History.Changed += NotifyChanged;
            Model.RulesChanged += NotifyChanged;
        }

        private void OnEnable()
        {
            buildMap = controls.FindActionMap("Build", throwIfNotFound: true);
            point = buildMap.FindAction("Point", true);
            use = buildMap.FindAction("Use", true);
            turn = buildMap.FindAction("Turn", true);
            tilt = buildMap.FindAction("Tilt", true);
            roll = buildMap.FindAction("Roll", true);
            reverse = buildMap.FindAction("Reverse", true);
            toolPlace = buildMap.FindAction("ToolPlace", true);
            toolDelete = buildMap.FindAction("ToolDelete", true);
            toolPaint = buildMap.FindAction("ToolPaint", true);
            toolConfigure = buildMap.FindAction("ToolConfigure", true);
            undo = buildMap.FindAction("Undo", true);
            redo = buildMap.FindAction("Redo", true);
            buildMap.Enable();
        }

        private void OnDisable()
        {
            buildMap?.Disable();
            if (ghost != null) ghost.Hide();
        }

        // ---------- Public API (used by the HUD, and later by touch controls) ----------

        public void SetTool(BuildTool tool)
        {
            if (Tool == tool) return;
            Tool = tool;
            CancelRope();
            NotifyChanged();
        }

        public void SelectPart(PartDefinition part)
        {
            if (part == null || part == SelectedPart) return;
            SelectedPart = part;
            Tool = BuildTool.Place; // picking a part means you want to place it
            CancelRope();
            NotifyChanged();
        }

        public void SelectColor(Color32 color)
        {
            SelectedColor = color;
            NotifyChanged();
        }

        public void Rotate(RotateAxis axis, bool reversed = false)
        {
            Rotation = PartRotations.Rotate(Rotation, GetRotationAxis(axis), reversed ? -1 : 1);
            NotifyChanged();
        }

        public void Undo() => History.Undo();
        public void Redo() => History.Redo();

        // ---------- Per frame ----------

        private void Update()
        {
            HandleShortcuts();
            // The part the rope's first end is tied to was deleted (or undone): start again.
            if (hasRopeStart && !Model.TryGetPart(ropeStartPartId, out _)) CancelRope();

            // Where to aim, and whether the tool is used this frame.
            Vector2 pointer;
            bool usePressed;
            if (touch != null && touch.IsTouching)
            {
                // Fingers: aim where a finger rests (or was just lifted), use the tool on a tap.
                // (The touchscreen also pretends to be a mouse, so the mouse "Use" is ignored here.)
                if (touch.Tapped) pointer = touch.TapPosition;
                else if (touch.HasHover) pointer = touch.HoverPosition;
                else
                {
                    ghost.Hide();
                    SetStatus(RopeHint());
                    return;
                }
                usePressed = touch.Tapped;
            }
            else
            {
                pointer = point.ReadValue<Vector2>();
                usePressed = use.WasPressedThisFrame();
            }

            bool overUI = IsPointerOverUI != null && IsPointerOverUI(pointer);
            // Placing goes through ropes (you build on the parts behind them); the other tools can pick them.
            bool skipRopes = Tool == BuildTool.Place;
            if (overUI || !TryAim(pointer, skipRopes, out Aim aim))
            {
                ghost.Hide();
                SetStatus(RopeHint());
                return;
            }

            switch (Tool)
            {
                case BuildTool.Place: UpdatePlace(aim, usePressed); break;
                case BuildTool.Delete: UpdateDelete(aim, usePressed); break;
                case BuildTool.Paint: UpdatePaint(aim, usePressed); break;
                case BuildTool.Configure: UpdateConfigure(aim, usePressed); break;
            }
        }

        private void HandleShortcuts()
        {
            if (IsKeyboardCaptured != null && IsKeyboardCaptured()) return;

            if (toolPlace.WasPressedThisFrame()) SetTool(BuildTool.Place);
            if (toolDelete.WasPressedThisFrame()) SetTool(BuildTool.Delete);
            if (toolPaint.WasPressedThisFrame()) SetTool(BuildTool.Paint);
            if (toolConfigure.WasPressedThisFrame()) SetTool(BuildTool.Configure);

            bool reversed = reverse.IsPressed();
            if (turn.WasPressedThisFrame()) Rotate(RotateAxis.Turn, reversed);
            if (tilt.WasPressedThisFrame()) Rotate(RotateAxis.Tilt, reversed);
            if (roll.WasPressedThisFrame()) Rotate(RotateAxis.Roll, reversed);

            if (undo.WasPressedThisFrame()) Undo();
            if (redo.WasPressedThisFrame()) Redo();

            var keyboard = Keyboard.current;
            if (hasRopeStart && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) CancelRope();
        }

        private void UpdatePlace(Aim aim, bool usePressed)
        {
            if (SelectedPart == null) return;
            if (RopeData.IsRope(SelectedPart))
            {
                UpdateRope(aim, usePressed);
                return;
            }

            PlacementResult result = Model.CanPlace(SelectedPart.Id, aim.PlaceCell, Rotation);
            bool valid = result == PlacementResult.Ok;
            ghost.Show(SelectedPart, BuildGrid.CellToWorld(aim.PlaceCell), PartRotations.ToQuaternion(Rotation),
                valid ? validColor : invalidColor);
            SetStatus(valid ? "" : Describe(result));

            if (valid && usePressed)
            {
                var part = new PlacedPart(Model.AllocateId(), SelectedPart.Id, aim.PlaceCell, Rotation, SelectedColor);
                History.Execute(new PlacePartCommand(part));
            }
        }

        private void UpdateDelete(Aim aim, bool usePressed)
        {
            if (!ShowHighlight(aim, deleteColor)) return;
            if (usePressed) History.Execute(new RemovePartCommand(aim.Part.Id));
        }

        private void UpdatePaint(Aim aim, bool usePressed)
        {
            Color preview = SelectedColor;
            preview.a = 0.6f;
            if (!ShowHighlight(aim, preview)) return;

            bool alreadyThatColor = aim.Part.Color.Equals(SelectedColor);
            if (usePressed && !alreadyThatColor)
            {
                History.Execute(new PaintPartCommand(aim.Part.Id, SelectedColor));
            }
        }

        private void UpdateConfigure(Aim aim, bool usePressed)
        {
            if (!ShowHighlight(aim, configureColor)) return;
            if (usePressed) ConfigureRequested?.Invoke(aim.Part.Id);
        }

        /// <summary>Draws the ghost slightly larger than the aimed-at part, as a highlight.</summary>
        private bool ShowHighlight(Aim aim, Color color)
        {
            SetStatus("");
            if (!aim.HitPart || !catalog.TryGet(aim.Part.PartId, out PartDefinition definition))
            {
                ghost.Hide();
                return false;
            }
            if (RopeData.IsRope(definition))
            {
                if (!RopeData.TryGetEnds(aim.Part, out RopeEnd a, out RopeEnd b)) return false;
                ghost.ShowRope(definition, a.Anchor, b.Anchor, color, 1.6f);
                return true;
            }
            ghost.Show(definition, BuildView.PartWorldPosition(aim.Part), BuildView.PartWorldRotation(aim.Part), color, 1.04f);
            return true;
        }

        // ---------- Ropes ----------

        /// <summary>
        /// Rope: the first click ties one end to the face you point at, the second click ties the other end
        /// to another part. The rope starts as long as the gap (change it with Configure).
        /// </summary>
        private void UpdateRope(Aim aim, bool usePressed)
        {
            if (!aim.HitPart)
            {
                ghost.Hide();
                SetStatus(RopeHint());
                return;
            }

            var end = new RopeEnd(aim.HitCell, RopeData.FaceOf(aim.Normal));
            if (!hasRopeStart)
            {
                // Show a short stub sticking out of the face the rope would be tied to.
                ghost.ShowRope(SelectedPart, end.Anchor, end.Anchor + (Vector3)end.Normal * 0.6f, validColor);
                SetStatus(RopeHint());
                if (usePressed)
                {
                    hasRopeStart = true;
                    ropeStart = end;
                    ropeStartPartId = aim.Part.Id;
                    SetStatus(RopeHint());
                }
                return;
            }

            string problem = "";
            float distance = Vector3.Distance(ropeStart.Anchor, end.Anchor);
            if (aim.Part.Id == ropeStartPartId) problem = "Tie the other end to a different part";
            else if (distance > RopeData.MaxLength) problem = $"Too long (at most {RopeData.MaxLength:0} m)";
            else if (Model.CanPlace(SelectedPart.Id, ropeStart.Cell, 0) == PlacementResult.PartLimit)
                problem = $"Part limit reached ({Model.Rules.MaxParts})";

            ghost.ShowRope(SelectedPart, ropeStart.Anchor, end.Anchor, problem.Length == 0 ? validColor : invalidColor);
            SetStatus(problem.Length == 0 ? RopeHint() : problem);
            if (!usePressed || problem.Length > 0) return;

            var rope = new PlacedPart(Model.AllocateId(), SelectedPart.Id, ropeStart.Cell, PartRotations.Identity, SelectedColor,
                RopeData.MakeConfig(ropeStart, end));
            History.Execute(new PlacePartCommand(rope));
            CancelRope();
        }

        private string RopeHint()
        {
            if (!IsPlacingRope) return "";
            return hasRopeStart ? "Now click the part to tie the other end to (Esc cancels)" : "Click a part to tie the rope to";
        }

        private void CancelRope()
        {
            hasRopeStart = false;
            ropeStartPartId = 0;
        }

        // ---------- Aiming ----------

        private struct Aim
        {
            public bool HitPart;       // true if the pointer is on a part (not the ground)
            public PlacedPart Part;    // the part under the pointer (when HitPart)
            public Vector3Int PlaceCell; // where a new part would go
            public Vector3Int HitCell;   // the cell of the part we hit (when HitPart)
            public Vector3 Normal;       // the hit face's direction
        }

        private readonly RaycastHit[] hits = new RaycastHit[16];

        /// <param name="skipRopes">True to look through ropes at whatever is behind them.</param>
        private bool TryAim(Vector2 screenPosition, bool skipRopes, out Aim aim)
        {
            aim = default;
            Ray ray = viewCamera.ScreenPointToRay(screenPosition);
            int count = Physics.RaycastNonAlloc(ray, hits, maxReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // The nearest hit that counts (RaycastNonAlloc returns them in no particular order).
            int best = -1;
            for (int i = 0; i < count; i++)
            {
                if (skipRopes && IsRopeCollider(hits[i].collider)) continue;
                if (best < 0 || hits[i].distance < hits[best].distance) best = i;
            }
            if (best < 0) return false;
            RaycastHit hit = hits[best];
            aim.Normal = hit.normal;

            if (BuildView.TryGetPartId(hit.collider, out int partId) && Model.TryGetPart(partId, out PlacedPart part))
            {
                // Step a hair *into* the part to find the cell we hit, then one cell out along the face.
                Vector3Int hitCell = BuildGrid.WorldToCell(hit.point - hit.normal * 0.01f);
                aim.HitPart = true;
                aim.Part = part;
                aim.HitCell = hitCell;
                aim.PlaceCell = hitCell + BuildGrid.SnapToAxis(hit.normal);
                return true;
            }

            // Hit the ground (or anything that isn't a part): build on the cell just above the hit point.
            aim.PlaceCell = BuildGrid.WorldToCell(hit.point + hit.normal * 0.01f);
            return true;
        }

        /// <summary>
        /// Turning is always around world up. Tilt and roll use the camera's right/forward direction,
        /// snapped to the nearest grid axis, so "tilt" always tips the part towards you.
        /// </summary>
        private Vector3 GetRotationAxis(RotateAxis axis)
        {
            Transform cam = viewCamera.transform;
            switch (axis)
            {
                case RotateAxis.Tilt: return SnapFlat(cam.right);
                case RotateAxis.Roll: return SnapFlat(cam.forward);
                default: return Vector3.up;
            }
        }

        private static Vector3 SnapFlat(Vector3 direction)
        {
            direction.y = 0f;
            return Mathf.Abs(direction.x) >= Mathf.Abs(direction.z)
                ? new Vector3(Mathf.Sign(direction.x), 0f, 0f)
                : new Vector3(0f, 0f, Mathf.Sign(direction.z));
        }

        // ---------- Helpers ----------

        private bool IsRopeCollider(Collider collider)
        {
            return BuildView.TryGetPartId(collider, out int id) && Model.TryGetPart(id, out PlacedPart part)
                && catalog.TryGet(part.PartId, out PartDefinition definition) && RopeData.IsRope(definition);
        }

        private string Describe(PlacementResult result)
        {
            switch (result)
            {
                case PlacementResult.Overlap: return "Something is already there";
                case PlacementResult.OutsideZone: return "Outside the build zone";
                case PlacementResult.PartLimit: return $"Part limit reached ({Model.Rules.MaxParts})";
                case PlacementResult.UnknownPart: return "Unknown part";
                default: return "";
            }
        }

        private void SetStatus(string status)
        {
            if (status == Status) return;
            Status = status;
            NotifyChanged();
        }

        private void NotifyChanged() => StateChanged?.Invoke();
    }
}
