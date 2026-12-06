using System;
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
    /// Press Enter (gamepad: Start) or use the HUD button.
    ///
    /// Drive mode never changes the build: going back to Build mode removes the vehicle and shows
    /// the build exactly as you left it.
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

        /// <summary>Raised after the mode changed.</summary>
        public event Action<GameMode> ModeChanged;

        /// <summary>Set by the HUD: true while the player is typing (Enter then belongs to the text field).</summary>
        public Func<bool> IsKeyboardCaptured { get; set; }

        private InputAction toggleAction;

        private void OnEnable()
        {
            toggleAction = controls.FindActionMap("Game", throwIfNotFound: true).FindAction("ToggleDrive", true);
            toggleAction.Enable();
        }

        private void OnDisable()
        {
            toggleAction?.Disable();
        }

        private void Update()
        {
            bool typing = IsKeyboardCaptured != null && IsKeyboardCaptured();
            if (!typing && toggleAction.WasPressedThisFrame()) Toggle();
        }

        public void Toggle()
        {
            if (Mode == GameMode.Build) EnterDrive();
            else EnterBuild();
        }

        public void EnterDrive()
        {
            if (Mode == GameMode.Drive || buildController.Model.Count == 0) return;

            // Hide the editable build and stop the build tools (this also hides the ghost).
            buildController.enabled = false;
            buildView.gameObject.SetActive(false);

            spawner.Spawn(buildController.Model);

            // Follow the driven vehicle; with no seat, just watch the first piece.
            VehicleController target = spawner.Driven;
            if (target == null && spawner.Vehicles.Count > 0) target = spawner.Vehicles[0];
            if (target != null)
            {
                VehicleController followed = target;
                orbitCamera.Follow(followed.Seat, driveCameraDistance,
                    () => followed != null && followed.HasDriver && followed.ForwardSpeed > 2f ? followed.Forward : Vector3.zero);
            }

            SetMode(GameMode.Drive);
        }

        public void EnterBuild()
        {
            if (Mode == GameMode.Build) return;

            spawner.Despawn();
            orbitCamera.StopFollowing();
            buildView.gameObject.SetActive(true);
            buildController.enabled = true;

            SetMode(GameMode.Build);
        }

        private void SetMode(GameMode mode)
        {
            Mode = mode;
            ModeChanged?.Invoke(mode);
        }
    }
}
