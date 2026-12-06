using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Sits on a spawned vehicle (next to its Rigidbody). If the vehicle has the driver's seat it reads
    /// the Drive controls and passes throttle / steering / brake to the wheels.
    ///
    /// Keys: W/S or Up/Down = throttle (S brakes first, then reverses), A/D or Left/Right = steer,
    ///       Space = handbrake, R = flip upright.   Gamepad: triggers, left stick, A, Y.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        // Tuning. Kept here (not per part) until Milestone 5 adds per-part settings.
        private const float DriveAcceleration = 9f; // m/s² at full throttle, from standstill
        // Engine push fades to zero at this speed. With rolling resistance, a plain car tops out near 60 km/h.
        private const float TopSpeed = 28f;         // m/s
        private const float MaxSteer = 32f;         // degrees at low speed...
        private const float HighSpeedSteer = 10f;   // ...narrowing to this at top speed
        private const float SteerSpeed = 160f;      // degrees per second the wheels turn
        private const float FallLimit = -30f;       // below this height the vehicle is put back

        private readonly List<RaycastWheel> wheels = new List<RaycastWheel>();
        private Rigidbody body;
        private Vector3 forwardLocal = Vector3.forward;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;

        private InputActionMap driveMap;
        private InputAction throttleAction, steerAction, handbrakeAction, resetAction;

        private float throttle, steerInput, steer, brake;

        /// <summary>True for the vehicle with the driver's seat (the one you control).</summary>
        public bool HasDriver { get; private set; }
        public Rigidbody Body => body;
        public IReadOnlyList<RaycastWheel> Wheels => wheels;
        /// <summary>The seat (or the body, if there is no seat): the camera follows it.</summary>
        public Transform Seat { get; private set; }

        /// <summary>The direction the seat faces, in world space.</summary>
        public Vector3 Forward => transform.TransformDirection(forwardLocal);

        /// <summary>Speed along the vehicle's forward direction, in m/s (negative when reversing).</summary>
        public float ForwardSpeed => body != null ? Vector3.Dot(body.linearVelocity, Forward) : 0f;

        /// <summary>Called by VehicleSpawner once all parts, the Rigidbody and the wheels exist.</summary>
        /// <param name="seat">The driver's seat, or null for a vehicle nobody drives (it can still roll).</param>
        public void Init(Transform seat, InputActionAsset controls)
        {
            body = GetComponent<Rigidbody>();
            Seat = seat != null ? seat : transform;
            HasDriver = seat != null;
            forwardLocal = seat != null ? transform.InverseTransformDirection(seat.forward) : Vector3.forward;
            forwardLocal.y = 0f;
            if (forwardLocal.sqrMagnitude < 0.01f) forwardLocal = Vector3.forward; // seat built facing up/down
            forwardLocal.Normalize();

            spawnPosition = transform.position;
            spawnRotation = transform.rotation;

            GetComponentsInChildren(wheels);
            float massShare = wheels.Count > 0 ? body.mass / wheels.Count : body.mass;
            foreach (RaycastWheel wheel in wheels) wheel.Init(body, massShare, DriveAcceleration, forwardLocal);

            if (HasDriver && controls != null)
            {
                driveMap = controls.FindActionMap("Drive", throwIfNotFound: true);
                throttleAction = driveMap.FindAction("Throttle", true);
                steerAction = driveMap.FindAction("Steer", true);
                handbrakeAction = driveMap.FindAction("Handbrake", true);
                resetAction = driveMap.FindAction("Reset", true);
                driveMap.Enable();
            }
        }

        private void OnDestroy()
        {
            driveMap?.Disable();
        }

        /// <summary>Puts the vehicle back on its wheels: lifted a little, upright, facing the same way.</summary>
        public void FlipUpright()
        {
            Vector3 heading = transform.TransformDirection(forwardLocal);
            heading.y = 0f;
            if (heading.sqrMagnitude < 0.01f) heading = transform.up; // nose pointing straight up or down
            heading.y = 0f;

            // Turn so the vehicle's forward lines up with that flat heading.
            Quaternion upright = Quaternion.LookRotation(heading.normalized, Vector3.up) *
                                 Quaternion.Inverse(Quaternion.LookRotation(forwardLocal, Vector3.up));
            Place(transform.position + Vector3.up * 2f, upright);
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        // Input is read every frame (so no key press is missed)...
        private void Update()
        {
            if (body != null && body.position.y < FallLimit) Place(spawnPosition, spawnRotation);
            if (driveMap == null) return;

            throttle = throttleAction.ReadValue<float>();
            steerInput = steerAction.ReadValue<float>();
            brake = handbrakeAction.IsPressed() ? 1f : 0f;
            if (resetAction.WasPressedThisFrame()) FlipUpright();
        }

        // ...and used in the fixed physics step.
        private void FixedUpdate()
        {
            if (body == null) return;
            float dt = Time.fixedDeltaTime;
            float speed = ForwardSpeed;
            float speedFraction = Mathf.Clamp01(Mathf.Abs(speed) / TopSpeed);

            // Pressing against the direction you're moving brakes first; once (almost) stopped, it reverses.
            float drive = throttle;
            float wheelBrake = brake;
            bool pressingAgainstMotion = Mathf.Abs(speed) > 1f && Mathf.Sign(throttle) != Mathf.Sign(speed) && Mathf.Abs(throttle) > 0.1f;
            if (pressingAgainstMotion)
            {
                drive = 0f;
                wheelBrake = Mathf.Max(wheelBrake, Mathf.Abs(throttle));
            }

            // Less push near top speed, so the car settles at it instead of speeding up forever.
            if (Mathf.Sign(drive) == Mathf.Sign(speed)) drive *= 1f - speedFraction;
            if (speed < 0f && drive < 0f) drive *= 0.6f; // reversing is slower

            // Steering eases towards the input, and gets gentler at speed so the car stays stable.
            float maxSteer = Mathf.Lerp(MaxSteer, HighSpeedSteer, speedFraction);
            steer = Mathf.MoveTowards(steer, steerInput * maxSteer, SteerSpeed * dt);

            bool anyFrontWheels = false;
            foreach (RaycastWheel wheel in wheels) anyFrontWheels |= wheel.ForwardOffset > 0.25f;

            foreach (RaycastWheel wheel in wheels)
            {
                // Front wheels steer. If every wheel is at the back, they steer the other way (like a forklift).
                float steerFactor = anyFrontWheels
                    ? (wheel.ForwardOffset > 0.25f ? 1f : 0f)
                    : (wheel.ForwardOffset < -0.25f ? -1f : 0f);

                wheel.Throttle = drive;
                wheel.Brake = wheelBrake;
                wheel.SteerAngle = steer * steerFactor;
                wheel.Simulate(dt);
            }
        }
    }
}
