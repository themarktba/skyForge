using System.Collections.Generic;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// The on-screen driving controls (phones and tablets). The HUD writes here while a finger holds the
    /// stick or a button; the driven <see cref="Machine"/> reads it together with the keyboard.
    /// </summary>
    public static class TouchDriveControls
    {
        /// <summary>-1..1: stick up / down.</summary>
        public static float Throttle;
        /// <summary>-1..1: stick left / right.</summary>
        public static float Steer;
        /// <summary>0..1: the Brake button.</summary>
        public static float Brake;
        /// <summary>Goes up by one for each tap on Flip.</summary>
        public static int FlipPresses;

        // Part buttons held down, by the key binding they stand for (e.g. "<Keyboard>/e").
        private static readonly HashSet<string> heldBindings = new HashSet<string>();

        public static void SetButton(string binding, bool down)
        {
            if (string.IsNullOrEmpty(binding)) return;
            if (down) heldBindings.Add(binding);
            else heldBindings.Remove(binding);
        }

        /// <summary>
        /// True if a finger presses this key binding: its own button, or (for the usual driving keys)
        /// the stick or the Brake button. So a hinge set to W moves when the stick is pushed up.
        /// </summary>
        public static bool IsDown(string binding)
        {
            if (string.IsNullOrEmpty(binding)) return false;
            // Several keys in one ("<Keyboard>/e|<Keyboard>/r"): any of them counts.
            if (binding.IndexOf(SkyForge.Building.PartConfig.KeySeparator) >= 0)
            {
                foreach (string one in SkyForge.Building.PartConfig.SplitBindings(binding))
                    if (IsDown(one)) return true;
                return false;
            }
            if (heldBindings.Contains(binding)) return true;
            switch (StickDirectionOf(binding))
            {
                case StickDirection.Up: return Throttle > 0.5f;
                case StickDirection.Down: return Throttle < -0.5f;
                case StickDirection.Left: return Steer < -0.5f;
                case StickDirection.Right: return Steer > 0.5f;
                case StickDirection.Brake: return Brake > 0.5f;
                default: return false;
            }
        }

        public enum StickDirection { None, Up, Down, Left, Right, Brake }

        /// <summary>Which on-screen control already stands for a keyboard key (None = it needs its own button).</summary>
        public static StickDirection StickDirectionOf(string binding)
        {
            switch (binding)
            {
                case "<Keyboard>/w": case "<Keyboard>/upArrow": return StickDirection.Up;
                case "<Keyboard>/s": case "<Keyboard>/downArrow": return StickDirection.Down;
                case "<Keyboard>/a": case "<Keyboard>/leftArrow": return StickDirection.Left;
                case "<Keyboard>/d": case "<Keyboard>/rightArrow": return StickDirection.Right;
                case "<Keyboard>/space": return StickDirection.Brake;
                default: return StickDirection.None;
            }
        }

        /// <summary>Lets go of everything (e.g. when leaving Drive mode).</summary>
        public static void Release()
        {
            Throttle = 0f;
            Steer = 0f;
            Brake = 0f;
            heldBindings.Clear();
        }
    }
}
