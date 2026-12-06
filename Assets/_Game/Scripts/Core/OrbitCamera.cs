using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Core
{
    /// <summary>
    /// Build-mode camera that orbits around a focus point.
    ///
    /// Mouse:   right-drag = orbit, middle-drag (or Shift + right-drag) = pan, scroll = zoom.
    /// Gamepad: right stick = orbit, left stick = pan, triggers = zoom.
    ///
    /// In Drive mode it can follow a moving target (see <see cref="Follow"/>); the left stick and
    /// triggers are then left to the vehicle.
    ///
    /// Input changes a set of "target" values (yaw, pitch, distance, focus). Every frame the
    /// "current" values glide toward the targets, so the camera always moves smoothly.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        [Header("Input")]
        [Tooltip("The SkyForgeControls asset. Uses the 'Camera' action map.")]
        [SerializeField] private InputActionAsset controls;
        [Tooltip("Optional: finger gestures (one finger = orbit, pinch = zoom, two fingers = pan).")]
        [SerializeField] private TouchGestures touch;

        [Header("Start view")]
        [SerializeField] private Vector3 focusPoint = Vector3.zero;
        [SerializeField] private float startYaw = 45f;
        [SerializeField] private float startPitch = 35f;
        [SerializeField] private float startDistance = 40f;

        [Header("Orbit")]
        [Tooltip("Degrees of rotation per pixel the mouse moves.")]
        [SerializeField] private float mouseOrbitSpeed = 0.25f;
        [Tooltip("Degrees per second at full stick.")]
        [SerializeField] private float stickOrbitSpeed = 120f;
        [SerializeField] private float minPitch = 5f;
        [SerializeField] private float maxPitch = 85f;

        [Header("Zoom")]
        [SerializeField] private float minDistance = 3f;
        [SerializeField] private float maxDistance = 80f;
        [Tooltip("How much one scroll notch zooms, as a fraction of the current distance.")]
        [SerializeField] private float scrollZoomStep = 0.12f;
        [Tooltip("How fast the triggers zoom (fraction of distance per second).")]
        [SerializeField] private float stickZoomSpeed = 1.5f;

        [Header("Pan")]
        [Tooltip("Pan per pixel, scaled by distance so it feels the same zoomed in or out.")]
        [SerializeField] private float mousePanSpeed = 0.0015f;
        [Tooltip("Pan per second at full stick, scaled by distance.")]
        [SerializeField] private float stickPanSpeed = 0.8f;
        [Tooltip("The focus point can't leave this box (keeps the camera near the world).")]
        [SerializeField] private Bounds focusLimits = new Bounds(new Vector3(0f, 10f, 0f), new Vector3(200f, 20f, 200f));

        [Header("Smoothing")]
        [Tooltip("Higher = snappier, lower = floatier.")]
        [SerializeField] private float sharpness = 15f;

        [Header("Follow (Drive mode)")]
        [Tooltip("Seconds after you last orbited before the camera swings back behind the vehicle.")]
        [SerializeField] private float autoAlignDelay = 1.5f;
        [Tooltip("How fast (degrees per second) the camera swings behind the vehicle.")]
        [SerializeField] private float autoAlignSpeed = 120f;

        // Where input wants the camera to be...
        private float targetYaw, targetPitch, targetDistance;
        private Vector3 targetFocus;
        // ...and where it is right now (glides toward the targets).
        private float yaw, pitch, distance;
        private Vector3 focus;

        // Following: what to look at, and which way is "behind" it.
        private Transform followTarget;
        private Func<Vector3> followHeading;
        private float lastManualOrbitTime = -999f;
        private Vector3 savedFocus;
        private float savedDistance;

        private InputActionMap cameraMap;
        private InputAction pointerDelta, orbitButton, panButton, panModifier;
        private InputAction scrollZoom, stickOrbit, stickPan, stickZoom;

        /// <summary>Move the point the camera orbits around (e.g. onto a vehicle).</summary>
        public void SetFocus(Vector3 point, bool instant = false)
        {
            targetFocus = ClampFocus(point);
            if (instant) focus = targetFocus;
        }

        /// <summary>
        /// Keep the camera centred on a moving target. <paramref name="heading"/> (optional) returns the
        /// direction the target is travelling (or zero when it isn't), and the camera drifts behind it
        /// whenever the player isn't orbiting by hand.
        /// </summary>
        public void Follow(Transform target, float followDistance, Func<Vector3> heading = null)
        {
            if (followTarget == null)
            {
                // Remember the build view so StopFollowing can return to it.
                savedFocus = targetFocus;
                savedDistance = targetDistance;
            }
            followTarget = target;
            followHeading = heading;
            targetDistance = Mathf.Clamp(followDistance, minDistance, maxDistance);
        }

        /// <summary>Stop following and glide back to where the camera was before.</summary>
        public void StopFollowing()
        {
            if (followTarget == null && followHeading == null) return;
            followTarget = null;
            followHeading = null;
            targetFocus = savedFocus;
            targetDistance = savedDistance;
        }

        public bool IsFollowing => followTarget != null;

        /// <summary>
        /// Zoom held on screen (the + / - buttons on a phone): 1 = zoom in, -1 = zoom out, 0 = nothing.
        /// Set by the HUD while a finger holds a button.
        /// </summary>
        public float HeldZoom { get; set; }

        private void Awake()
        {
            targetYaw = yaw = startYaw;
            targetPitch = pitch = Mathf.Clamp(startPitch, minPitch, maxPitch);
            targetDistance = distance = Mathf.Clamp(startDistance, minDistance, maxDistance);
            targetFocus = focus = ClampFocus(focusPoint);
            ApplyTransform();
        }

        private void OnEnable()
        {
            if (controls == null)
            {
                Debug.LogError("OrbitCamera: no InputActionAsset assigned. Drag SkyForgeControls into the 'Controls' slot.", this);
                enabled = false;
                return;
            }

            cameraMap = controls.FindActionMap("Camera", throwIfNotFound: true);
            pointerDelta = cameraMap.FindAction("PointerDelta", true);
            orbitButton  = cameraMap.FindAction("OrbitButton", true);
            panButton    = cameraMap.FindAction("PanButton", true);
            panModifier  = cameraMap.FindAction("PanModifier", true);
            scrollZoom   = cameraMap.FindAction("ScrollZoom", true);
            stickOrbit   = cameraMap.FindAction("StickOrbit", true);
            stickPan     = cameraMap.FindAction("StickPan", true);
            stickZoom    = cameraMap.FindAction("StickZoom", true);
            cameraMap.Enable();
        }

        private void OnDisable()
        {
            cameraMap?.Disable();
        }

        private void Update()
        {
            ReadMouse();
            ReadGamepad();
            ReadTouch();
            if (IsFollowing) UpdateFollow();
        }

        private void ReadTouch()
        {
            // The on-screen zoom buttons work in Build and Drive mode.
            if (HeldZoom != 0f) Zoom(-HeldZoom * stickZoomSpeed * Time.unscaledDeltaTime);

            if (touch == null) return;

            // Dragging across the whole screen width turns the camera about 270 degrees.
            float degreesPerPixel = 270f / Mathf.Max(1, Screen.width);
            Vector2 orbit = touch.OrbitDelta;
            if (orbit != Vector2.zero) Orbit(orbit.x * degreesPerPixel, -orbit.y * degreesPerPixel);

            // Pinching changes the distance by the same factor the fingers moved.
            if (!Mathf.Approximately(touch.ZoomFactor, 1f))
                targetDistance = Mathf.Clamp(targetDistance * touch.ZoomFactor, minDistance, maxDistance);

            // Two fingers drag the world along with them (not while following a vehicle).
            if (touch.PanDelta != Vector2.zero && !IsFollowing)
            {
                float worldPerPixel = 2f * targetDistance / Mathf.Max(1, Screen.height);
                Pan(-touch.PanDelta * worldPerPixel);
            }
        }

        private void UpdateFollow()
        {
            // Follow freely (no focus limits): vehicles can drive far beyond the build area.
            targetFocus = followTarget.position + Vector3.up;

            if (followHeading == null || Time.unscaledTime - lastManualOrbitTime < autoAlignDelay) return;
            Vector3 heading = followHeading();
            heading.y = 0f;
            if (heading.sqrMagnitude < 0.0001f) return;

            float behindYaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
            targetYaw = Mathf.MoveTowardsAngle(targetYaw, behindYaw, autoAlignSpeed * Time.unscaledDeltaTime);
        }

        // Camera moves after everything else this frame, so it never lags a moving target.
        private void LateUpdate()
        {
            // Frame-rate independent smoothing: same feel at 30 or 144 FPS.
            float t = 1f - Mathf.Exp(-sharpness * Time.unscaledDeltaTime);
            yaw = Mathf.LerpAngle(yaw, targetYaw, t);
            pitch = Mathf.Lerp(pitch, targetPitch, t);
            distance = Mathf.Lerp(distance, targetDistance, t);
            focus = Vector3.Lerp(focus, targetFocus, t);
            ApplyTransform();
        }

        private void ReadMouse()
        {
            Vector2 delta = pointerDelta.ReadValue<Vector2>();
            bool rightHeld = orbitButton.IsPressed();
            bool wantsPan = panButton.IsPressed() || (rightHeld && panModifier.IsPressed());

            if (wantsPan && !IsFollowing)
            {
                Pan(-delta * mousePanSpeed * targetDistance);
            }
            else if (rightHeld)
            {
                Orbit(delta.x * mouseOrbitSpeed, -delta.y * mouseOrbitSpeed);
            }

            // Scroll values differ between platforms/mice, so we only use the direction:
            // each scroll "tick" zooms by one fixed step.
            float scroll = scrollZoom.ReadValue<float>();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                Zoom(-Mathf.Sign(scroll) * scrollZoomStep);
            }
        }

        private void ReadGamepad()
        {
            float dt = Time.unscaledDeltaTime;

            Vector2 orbit = stickOrbit.ReadValue<Vector2>();
            Orbit(orbit.x * stickOrbitSpeed * dt, -orbit.y * stickOrbitSpeed * dt);

            // While following, the left stick and triggers drive the vehicle instead.
            if (IsFollowing) return;

            Vector2 pan = stickPan.ReadValue<Vector2>();
            Pan(pan * stickPanSpeed * targetDistance * dt);

            // Right trigger = zoom in, left trigger = zoom out.
            float zoom = stickZoom.ReadValue<float>();
            Zoom(-zoom * stickZoomSpeed * dt);
        }

        private void Orbit(float yawDelta, float pitchDelta)
        {
            if (Mathf.Abs(yawDelta) > 0.001f || Mathf.Abs(pitchDelta) > 0.001f) lastManualOrbitTime = Time.unscaledTime;
            targetYaw += yawDelta;
            targetPitch = Mathf.Clamp(targetPitch + pitchDelta, minPitch, maxPitch);
        }

        /// <param name="amount">Fraction of the current distance; positive zooms out.</param>
        private void Zoom(float amount)
        {
            // Multiplying (instead of adding) makes zoom feel even at every distance.
            targetDistance = Mathf.Clamp(targetDistance * (1f + amount), minDistance, maxDistance);
        }

        /// <param name="screenMove">x = right, y = forward, in world units.</param>
        private void Pan(Vector2 screenMove)
        {
            // Pan along the ground, relative to where the camera is looking (ignores pitch).
            Quaternion flatRotation = Quaternion.Euler(0f, targetYaw, 0f);
            Vector3 right = flatRotation * Vector3.right;
            Vector3 forward = flatRotation * Vector3.forward;
            targetFocus = ClampFocus(targetFocus + right * screenMove.x + forward * screenMove.y);
        }

        private Vector3 ClampFocus(Vector3 point)
        {
            Vector3 min = focusLimits.min, max = focusLimits.max;
            return new Vector3(
                Mathf.Clamp(point.x, min.x, max.x),
                Mathf.Clamp(point.y, min.y, max.y),
                Mathf.Clamp(point.z, min.z, max.z));
        }

        private void ApplyTransform()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
        }
    }
}
