using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace SkyForge.Core
{
    /// <summary>
    /// Turns fingers on the screen into simple gestures, once per frame, for the camera and the build tools:
    ///   - one finger dragging        = orbit the camera,
    ///   - two fingers pinching       = zoom, moving together = pan,
    ///   - one finger held still      = "hover" (the build tools show the ghost part under it),
    ///   - lifting it without dragging = tap (use the tool there).
    /// Fingers that start on the HUD (buttons, the drive stick) are left to the HUD.
    /// Runs before other scripts, so they all see this frame's gestures.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class TouchGestures : MonoBehaviour
    {
        [Tooltip("How far (in inches of screen) a finger may move and still count as a tap.")]
        [SerializeField] private float tapSlopInches = 0.12f;

        private sealed class Finger
        {
            public Vector2 Start;
            public bool Dragged;   // moved far enough to be a drag (never a tap)
            public bool OnHud;     // started on a button: not ours
        }

        private readonly Dictionary<int, Finger> fingers = new Dictionary<int, Finger>();
        private readonly List<Touch> worldTouches = new List<Touch>();

        /// <summary>Set by the HUD: true when a screen position is over one of its panels.</summary>
        public Func<Vector2, bool> IsOverUI { get; set; }

        /// <summary>True once a finger has touched the screen (and no mouse has been used since).</summary>
        public bool IsTouching { get; private set; }

        // ---- This frame's gestures ----
        /// <summary>One-finger drag, in pixels.</summary>
        public Vector2 OrbitDelta { get; private set; }
        /// <summary>Two-finger move, in pixels.</summary>
        public Vector2 PanDelta { get; private set; }
        /// <summary>Pinch: below 1 = fingers spread (zoom in), above 1 = pinched together (zoom out).</summary>
        public float ZoomFactor { get; private set; } = 1f;
        /// <summary>A finger rests on the world without dragging: where.</summary>
        public bool HasHover { get; private set; }
        public Vector2 HoverPosition { get; private set; }
        /// <summary>A finger was lifted without dragging this frame: where.</summary>
        public bool Tapped { get; private set; }
        public Vector2 TapPosition { get; private set; }

        private void OnEnable() => EnhancedTouchSupport.Enable();
        private void OnDisable() => EnhancedTouchSupport.Disable();

        private void Update()
        {
            OrbitDelta = Vector2.zero;
            PanDelta = Vector2.zero;
            ZoomFactor = 1f;
            HasHover = false;
            Tapped = false;

            // Using the mouse switches back to mouse controls.
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 0.5f || mouse.leftButton.wasPressedThisFrame) && Touch.activeTouches.Count == 0)
                IsTouching = false;

            float dpi = Screen.dpi > 0f ? Screen.dpi : 160f;
            float slop = tapSlopInches * dpi;

            worldTouches.Clear();
            foreach (Touch touch in Touch.activeTouches)
            {
                int id = touch.touchId;
                if (touch.phase == TouchPhase.Began || !fingers.ContainsKey(id))
                {
                    IsTouching = true;
                    fingers[id] = new Finger
                    {
                        Start = touch.screenPosition,
                        OnHud = IsOverUI != null && IsOverUI(touch.screenPosition),
                    };
                }
                Finger finger = fingers[id];
                if (finger.OnHud) continue;
                if ((touch.screenPosition - finger.Start).magnitude > slop) finger.Dragged = true;

                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    if (!finger.Dragged && touch.phase == TouchPhase.Ended && CountWorldFingers() == 1)
                    {
                        Tapped = true;
                        TapPosition = touch.screenPosition;
                    }
                    continue;
                }
                worldTouches.Add(touch);
            }

            // Forget fingers that have gone.
            RemoveLiftedFingers();

            if (worldTouches.Count == 1)
            {
                Touch touch = worldTouches[0];
                Finger finger = fingers[touch.touchId];
                if (finger.Dragged) OrbitDelta = touch.delta;
                else
                {
                    HasHover = true;
                    HoverPosition = touch.screenPosition;
                }
            }
            else if (worldTouches.Count >= 2)
            {
                Touch a = worldTouches[0], b = worldTouches[1];
                // Two fingers are never a tap.
                fingers[a.touchId].Dragged = true;
                fingers[b.touchId].Dragged = true;

                Vector2 previousA = a.screenPosition - a.delta, previousB = b.screenPosition - b.delta;
                float before = Vector2.Distance(previousA, previousB);
                float now = Vector2.Distance(a.screenPosition, b.screenPosition);
                if (before > 1f && now > 1f) ZoomFactor = before / now;
                PanDelta = (a.delta + b.delta) * 0.5f;
            }
        }

        private int CountWorldFingers()
        {
            int count = 0;
            foreach (Touch touch in Touch.activeTouches)
            {
                if (fingers.TryGetValue(touch.touchId, out Finger finger) && !finger.OnHud) count++;
            }
            return count;
        }

        private readonly List<int> lifted = new List<int>();

        private void RemoveLiftedFingers()
        {
            lifted.Clear();
            foreach (int id in fingers.Keys)
            {
                bool stillDown = false;
                foreach (Touch touch in Touch.activeTouches)
                {
                    if (touch.touchId == id && touch.phase != TouchPhase.Ended && touch.phase != TouchPhase.Canceled) stillDown = true;
                }
                if (!stillDown) lifted.Add(id);
            }
            foreach (int id in lifted) fingers.Remove(id);
        }
    }
}
