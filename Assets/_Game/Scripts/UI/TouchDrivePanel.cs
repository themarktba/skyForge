using System.Collections.Generic;
using SkyForge.Vehicles;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkyForge.UI
{
    /// <summary>
    /// On-screen driving controls for phones and tablets (Drive mode):
    ///   - bottom left: a stick (up / down = throttle, left / right = steer),
    ///   - bottom right: Brake and Flip, and above them one button per part key (thrusters, hinges...).
    /// Each control follows its own finger, so you can steer and fire a thruster at the same time.
    /// Everything is written to <see cref="TouchDriveControls"/>, which the driven machine reads.
    /// </summary>
    public sealed class TouchDrivePanel
    {
        private const float StickRadius = 130f;  // matches .stick in BuildHud.uss
        private const float KnobTravel = 100f;   // how far the knob can move from the centre

        private readonly VisualElement root;
        private readonly VisualElement knob;
        private readonly VisualElement partButtons;
        private int stickPointer = -1;
        private Machine shownMachine;

        public TouchDrivePanel(VisualElement parent)
        {
            // Invisible full-screen box: touches between the controls go through to the world.
            root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.AddToClassList("touch-drive");
            parent.Add(root);

            // ---- Stick ----
            var stick = new VisualElement();
            stick.AddToClassList("stick");
            knob = new VisualElement { pickingMode = PickingMode.Ignore };
            knob.AddToClassList("stick-knob");
            stick.Add(knob);
            root.Add(stick);
            stick.RegisterCallback<PointerDownEvent>(e =>
            {
                if (stickPointer != -1) return;
                stickPointer = e.pointerId;
                stick.CapturePointer(e.pointerId);
                MoveStick(stick, e.localPosition);
            });
            stick.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.pointerId == stickPointer) MoveStick(stick, e.localPosition);
            });
            stick.RegisterCallback<PointerUpEvent>(e => ReleaseStick(stick, e.pointerId));
            stick.RegisterCallback<PointerCancelEvent>(e => ReleaseStick(stick, e.pointerId));
            stick.RegisterCallback<PointerCaptureOutEvent>(e => ReleaseStick(stick, stickPointer));

            // ---- Buttons (bottom right) ----
            var right = new VisualElement { pickingMode = PickingMode.Ignore };
            right.AddToClassList("touch-buttons");
            root.Add(right);
            partButtons = new VisualElement { pickingMode = PickingMode.Ignore };
            partButtons.AddToClassList("touch-part-buttons");
            right.Add(partButtons);

            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("row");
            right.Add(row);
            AddHoldButton(row, "Flip", down => { if (down) TouchDriveControls.FlipPresses++; }).AddToClassList("flip-button");
            AddHoldButton(row, "Brake", down => TouchDriveControls.Brake = down ? 1f : 0f).AddToClassList("brake-button");

            Show(false);
        }

        /// <summary>Shows or hides the controls (and lets go of everything when hidden).</summary>
        public void Show(bool show)
        {
            root.EnableInClassList("hidden", !show);
            if (!show)
            {
                stickPointer = -1;
                knob.style.translate = new Translate(0, 0);
                TouchDriveControls.Release();
            }
        }

        /// <summary>Makes one button per part key of the machine you drive (none when riding along).</summary>
        public void SetMachine(Machine machine)
        {
            if (machine == shownMachine && partButtons.childCount > 0) return;
            shownMachine = machine;
            partButtons.Clear();
            TouchDriveControls.Release();
            if (machine == null) return;
            foreach (var (binding, label) in machine.TouchButtons)
            {
                string captured = binding;
                AddHoldButton(partButtons, label, down => TouchDriveControls.SetButton(captured, down));
            }
        }

        private void MoveStick(VisualElement stick, Vector2 local)
        {
            // From the centre of the stick, limited to the knob's travel.
            Vector2 offset = local - new Vector2(StickRadius, StickRadius);
            offset = Vector2.ClampMagnitude(offset, KnobTravel);
            knob.style.translate = new Translate(offset.x, offset.y);
            // Panel y points down, so up on the stick is a negative y.
            TouchDriveControls.Steer = offset.x / KnobTravel;
            TouchDriveControls.Throttle = -offset.y / KnobTravel;
        }

        private void ReleaseStick(VisualElement stick, int pointerId)
        {
            if (pointerId != stickPointer || stickPointer == -1) return;
            if (stick.HasPointerCapture(pointerId)) stick.ReleasePointer(pointerId);
            stickPointer = -1;
            knob.style.translate = new Translate(0, 0);
            TouchDriveControls.Throttle = 0f;
            TouchDriveControls.Steer = 0f;
        }

        /// <summary>A button that is "down" for as long as a finger stays on it (a normal Button only reacts to taps).</summary>
        internal static VisualElement AddHoldButton(VisualElement parent, string text, System.Action<bool> changed)
        {
            var button = new VisualElement();
            button.AddToClassList("hold-button");
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            button.Add(label);
            parent.Add(button);

            var fingers = new HashSet<int>();
            void Update()
            {
                bool down = fingers.Count > 0;
                if (button.ClassListContains("pressed") == down) return;
                button.EnableInClassList("pressed", down);
                changed(down);
            }
            button.RegisterCallback<PointerDownEvent>(e =>
            {
                fingers.Add(e.pointerId);
                button.CapturePointer(e.pointerId);
                Update();
            });
            void Lift(int pointerId)
            {
                if (!fingers.Remove(pointerId)) return;
                if (button.HasPointerCapture(pointerId)) button.ReleasePointer(pointerId);
                Update();
            }
            button.RegisterCallback<PointerUpEvent>(e => Lift(e.pointerId));
            button.RegisterCallback<PointerCancelEvent>(e => Lift(e.pointerId));
            button.RegisterCallback<PointerCaptureOutEvent>(e => Lift(e.pointerId));
            return button;
        }
    }
}
