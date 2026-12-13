using System;
using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Core
{
    public enum GameMode
    {
        Build,
        Drive,
    }

    /// <summary>
    /// Switches between Build mode (edit the build) and Drive mode (the build becomes a vehicle).
    /// Press Enter (gamepad: Start) or use the HUD button. In Drive mode, C changes seat.
    ///
    /// Drive mode never changes the build: going back to Build mode removes the vehicle and shows
    /// the build exactly as you left it.
    ///
    /// In co-op the switch is shared: the network code sets <see cref="DriveRequested"/> /
    /// <see cref="BuildRequested"/> / <see cref="SeatChangeRequested"/>, asks the host, and then calls
    /// <see cref="StartDrive"/>, <see cref="StopDrive"/> and <see cref="TakeSeat"/> for everyone.
    /// </summary>
    public class GameModeController : MonoBehaviour
    {
        [SerializeField] private InputActionAsset controls;
        [SerializeField] private BuildController buildController;
        [SerializeField] private BuildView buildView;
        [SerializeField] private VehicleSpawner spawner;
        [SerializeField] private OrbitCamera orbitCamera;
        [Tooltip("Camera distance while driving.")]
        [SerializeField] private float driveCameraDistance = 14f;

        public GameMode Mode { get; private set; } = GameMode.Build;
        public VehicleSpawner Spawner => spawner;
        public BuildModel Model => buildController.Model;

        /// <summary>The seat this player sits in (part id), or 0 for none (just watching).</summary>
        public int LocalSeatId { get; private set; }
        /// <summary>The machine this player drives (they sit in its first seat), or null.</summary>
        public Machine Driven { get; private set; }
        /// <summary>The machine this player sits in (driving or riding along), or null.</summary>
        public Machine Riding { get; private set; }

        /// <summary>Raised after the mode changed.</summary>
        public event Action<GameMode> ModeChanged;
        /// <summary>Raised after this player moved to another seat.</summary>
        public event Action SeatChanged;

        /// <summary>Set by the HUD: true while the player is typing (Enter then belongs to the text field).</summary>
        public Func<bool> IsKeyboardCaptured { get; set; }

        /// <summary>Co-op: when set, pressing Drive / Build / C asks the host instead of switching right away.</summary>
        public Action DriveRequested { get; set; }
        public Action BuildRequested { get; set; }
        public Action SeatChangeRequested { get; set; }

        private InputAction toggleAction;
        private InputAction changeSeatAction;

        private void OnEnable()
        {
            toggleAction = controls.FindActionMap("Game", throwIfNotFound: true).FindAction("ToggleDrive", true);
            toggleAction.Enable();
            changeSeatAction = new InputAction("ChangeSeat", InputActionType.Button, "<Keyboard>/c");
            changeSeatAction.Enable();
        }

        private void OnDisable()
        {
            toggleAction?.Disable();
            changeSeatAction?.Dispose();
            changeSeatAction = null;
        }

        private void Update()
        {
            bool typing = IsKeyboardCaptured != null && IsKeyboardCaptured();
            if (typing) return;
            if (toggleAction.WasPressedThisFrame()) Toggle();
            if (Mode == GameMode.Drive && changeSeatAction.WasPressedThisFrame()) ChangeSeat();
        }

        public void Toggle()
        {
            if (Mode == GameMode.Build) EnterDrive();
            else EnterBuild();
        }

        /// <summary>The Drive button: drive the build (in co-op: ask the host to start driving for everyone).</summary>
        public void EnterDrive()
        {
            if (Mode == GameMode.Drive || Model.Count == 0) return;
            if (DriveRequested != null)
            {
                DriveRequested();
                return;
            }
            spawner.transform.position = Vector3.zero; // right where it was built
            StartDrive(Model, simulate: true);
            TakeSeat(spawner.SeatIds.Count > 0 ? spawner.SeatIds[0] : 0);
        }

        /// <summary>
        /// Drives the build somewhere else (a mission's start): every part is moved by <paramref name="offset"/>.
        /// Solo only: returns false in co-op, or if there is nothing to drive.
        /// </summary>
        public bool EnterDriveAt(Vector3 offset)
        {
            if (Model.Count == 0 || DriveRequested != null) return false;
            if (Mode == GameMode.Drive) StopDrive();
            spawner.transform.position = offset;
            StartDrive(Model, simulate: true);
            TakeSeat(spawner.SeatIds.Count > 0 ? spawner.SeatIds[0] : 0);
            return true;
        }

        /// <summary>True in a co-op game (Drive / Build go through the host).</summary>
        public bool IsCoop => DriveRequested != null;

        /// <summary>The Build button: back to building (in co-op: for everyone).</summary>
        public void EnterBuild()
        {
            if (Mode == GameMode.Build) return;
            if (BuildRequested != null)
            {
                BuildRequested();
                return;
            }
            StopDrive();
        }

        /// <summary>C: move to the next seat.</summary>
        public void ChangeSeat()
        {
            if (Mode != GameMode.Drive) return;
            if (SeatChangeRequested != null)
            {
                SeatChangeRequested();
                return;
            }
            IReadOnlyList<int> seats = spawner.SeatIds;
            if (seats.Count < 2) return;
            int index = 0;
            for (int i = 0; i < seats.Count; i++) if (seats[i] == LocalSeatId) index = i;
            TakeSeat(seats[(index + 1) % seats.Count]);
        }

        /// <summary>Turns <paramref name="model"/> into vehicles and switches to Drive mode.</summary>
        /// <param name="simulate">False on a co-op guest: the host runs the physics.</param>
        public void StartDrive(BuildModel model, bool simulate)
        {
            // Hide the editable build and stop the build tools (this also hides the ghost).
            buildController.enabled = false;
            buildView.gameObject.SetActive(false);

            spawner.Spawn(model, simulate);
            LocalSeatId = -1; // so TakeSeat always sets things up
            SetMode(GameMode.Drive);
        }

        /// <summary>Removes the vehicles and goes back to Build mode.</summary>
        public void StopDrive()
        {
            if (Mode == GameMode.Build) return;
            spawner.Despawn();
            spawner.transform.position = Vector3.zero;
            orbitCamera.StopFollowing();
            Driven = null;
            Riding = null;
            LocalSeatId = 0;
            buildView.gameObject.SetActive(true);
            buildController.enabled = true;

            SetMode(GameMode.Build);
        }

        /// <summary>Sits this player in a seat (0 = no seat: the camera just watches the first machine).</summary>
        public void TakeSeat(int seatId)
        {
            if (Mode != GameMode.Drive || seatId == LocalSeatId) return;
            if (Driven != null) Driven.InputMode = Machine.InputSource.None;

            LocalSeatId = 0;
            Driven = null;
            Riding = null;
            Transform follow = null;
            if (seatId != 0 && spawner.TryGetSeat(seatId, out Machine machine, out Transform seat))
            {
                LocalSeatId = seatId;
                Riding = machine;
                follow = seat;
                // Only the first seat of a machine drives it; anyone else rides along.
                if (machine.SeatIds[0] == seatId)
                {
                    Driven = machine;
                    machine.InputMode = Machine.InputSource.Local;
                }
            }
            if (follow == null && spawner.Machines.Count > 0) follow = spawner.Machines[0].Seat;

            if (follow != null)
            {
                Machine followed = Riding;
                orbitCamera.Follow(follow, driveCameraDistance,
                    () => followed != null && followed.ForwardSpeed > 2f ? followed.Forward : Vector3.zero);
            }
            SeatChanged?.Invoke();
        }

        private void SetMode(GameMode mode)
        {
            Mode = mode;
            ModeChanged?.Invoke(mode);
        }
    }
}
