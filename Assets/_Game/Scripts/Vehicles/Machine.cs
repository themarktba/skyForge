using System.Collections.Generic;
using SkyForge.Building;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A set of rigid bodies joined by hinges / motors: one "machine" the player controls as a whole.
    /// (A build without joints is just one body, and so one machine.)
    ///
    /// A machine with a seat can be driven. Whoever sits in its first seat controls:
    ///   - the Drive keys (W/S, A/D, Space) for every wheel on every body,
    ///   - each thruster's / propeller's / hinge's / motor's / flap's own keys, as set with the Configure tool,
    ///   - R to flip the whole machine upright.
    /// On a phone the same controls come from the on-screen stick and buttons (<see cref="TouchDriveControls"/>).
    /// Parts that aren't connected to a seat can't be controlled.
    ///
    /// Where the controls come from is set by <see cref="InputMode"/>: your own keyboard, another player
    /// (co-op: the host drives a guest's machine with the keys the guest sends), or nobody.
    /// </summary>
    public class Machine : MonoBehaviour
    {
        public enum InputSource { None, Local, Remote }

        private const float FallLimit = -30f; // below this height the machine is put back where it started

        private readonly List<VehicleController> bodies = new List<VehicleController>();
        private readonly List<(Vector3 position, Quaternion rotation)> spawnPoses = new List<(Vector3, Quaternion)>();
        // Each part remembers its key "slots": positions in keySlots (and bits in DriveInput.Keys). -1 = no key.
        private readonly List<(Thruster thruster, int key)> thrusters = new List<(Thruster, int)>();
        private readonly List<(JointActuator actuator, int plus, int minus)> actuators = new List<(JointActuator, int, int)>();
        private readonly List<(Propeller propeller, int forward, int reverse)> propellers = new List<(Propeller, int, int)>();
        private readonly List<(Flap flap, int firstKey, int secondKey)> flaps = new List<(Flap, int, int)>();
        // Gyroscopes switch on / off each time their key goes down (wasDown remembers last frame).
        private readonly List<(GyroStabilizer gyro, int key, bool wasDown)> gyros = new List<(GyroStabilizer, int, bool)>();
        private readonly List<(Disconnector disconnector, int key)> disconnectors = new List<(Disconnector, int)>();
        private readonly List<(Piston piston, int key)> pistons = new List<(Piston, int)>();
        private readonly List<InputAction> keySlots = new List<InputAction>();
        private readonly List<string> keyBindings = new List<string>(); // the binding of each slot
        private readonly List<(string binding, string label)> touchButtons = new List<(string, string)>();
        private readonly List<string> keyHints = new List<string>();
        private readonly List<int> seatIds = new List<int>();

        /// <summary>Short "part: keys" lines for the HUD, e.g. "Hinge: E / Q".</summary>
        public IReadOnlyList<string> KeyHints => keyHints;

        /// <summary>
        /// The on-screen buttons this machine needs on a phone: one per part key that the stick and
        /// Brake button don't already cover. Label = key and part, e.g. "E\nHinge +".
        /// </summary>
        public IReadOnlyList<(string binding, string label)> TouchButtons => touchButtons;

        private VehicleController seatBody;
        private InputActionMap driveMap;
        private InputAction throttleAction, steerAction, handbrakeAction, resetAction;
        // Every car shares the one "Drive" key map (WASD, Space, R), so it is switched off only when the
        // last car using it is gone. (Unity destroys an old car a moment after a new one is built, e.g. on
        // Retry: switching the map off then would leave the new car without WASD.)
        private static int driveMapUsers;
        private bool usesDriveMap;
        private byte localResetCount;
        private int lastTouchFlips = -1;
        private byte lastResetCount;
        private InputSource lastSource;

        /// <summary>True if the machine has a seat, so someone can drive it.</summary>
        public bool CanBeDriven { get; private set; }
        /// <summary>The seats on this machine (part ids, lowest first). The first one drives.</summary>
        public IReadOnlyList<int> SeatIds => seatIds;
        /// <summary>The driving seat (or the first body, if there is no seat): the camera follows it.</summary>
        public Transform Seat { get; private set; }
        public IReadOnlyList<VehicleController> Bodies => bodies;
        public int ThrusterCount => thrusters.Count;
        public int ActuatorCount => actuators.Count;
        public int PropellerCount => propellers.Count;
        public int FlapCount => flaps.Count;

        /// <summary>Where the controls come from (only for a machine that can be driven).</summary>
        public InputSource InputMode { get; set; } = InputSource.None;
        /// <summary>The controls to use while <see cref="InputMode"/> is Remote.</summary>
        public DriveInput RemoteInput { get; set; }
        /// <summary>The controls used this frame (whatever their source).</summary>
        public DriveInput CurrentInput { get; private set; }
        /// <summary>
        /// False on a co-op guest: the host runs the physics and sends where every body is, so this copy
        /// only shows the machine (flaps tilt, propellers spin) and never moves or resets it itself.
        /// </summary>
        public bool Simulate { get; set; } = true;

        public Vector3 Forward => seatBody != null ? seatBody.Forward : Vector3.forward;
        public float ForwardSpeed => seatBody != null ? seatBody.ForwardSpeed : 0f;

        /// <param name="seats">The seats on this machine (id and object), or none.</param>
        /// <param name="seatBodyController">The body the driving seat is welded to (or the first body).</param>
        public void Init(IEnumerable<VehicleController> machineBodies, IEnumerable<(int id, Transform seat)> seats,
            VehicleController seatBodyController, InputActionAsset controls)
        {
            bodies.AddRange(machineBodies);
            foreach (VehicleController body in bodies) spawnPoses.Add((body.transform.position, body.transform.rotation));
            seatBody = seatBodyController;

            Transform drivingSeat = null;
            foreach (var (id, seat) in seats)
            {
                if (seatIds.Count == 0 || id < seatIds[0]) drivingSeat = seat;
                seatIds.Add(id);
            }
            seatIds.Sort();
            CanBeDriven = seatIds.Count > 0;
            Seat = drivingSeat != null ? drivingSeat : seatBody.transform;

            if (CanBeDriven && controls != null)
            {
                driveMap = controls.FindActionMap("Drive", throwIfNotFound: true);
                throttleAction = driveMap.FindAction("Throttle", true);
                steerAction = driveMap.FindAction("Steer", true);
                handbrakeAction = driveMap.FindAction("Handbrake", true);
                resetAction = driveMap.FindAction("Reset", true);
                driveMap.Enable();
                usesDriveMap = true;
                driveMapUsers++;
            }
        }

        public void AddThruster(Thruster thruster, string binding, string label)
        {
            thrusters.Add((thruster, CreateKey(binding, label)));
            if (CanBeDriven) AddHint($"{label}: {KeyName(binding)}");
        }

        public void AddActuator(JointActuator actuator, string plusBinding, string minusBinding, string label)
        {
            actuators.Add((actuator, CreateKey(plusBinding, label + " +"), CreateKey(minusBinding, label + " -")));
            if (CanBeDriven) AddHint($"{label}: {KeyName(plusBinding)} / {KeyName(minusBinding)}");
        }

        public void AddPropeller(Propeller propeller, string forwardBinding, string reverseBinding, string label)
        {
            propellers.Add((propeller, CreateKey(forwardBinding, label + " +"), CreateKey(reverseBinding, label + " -")));
            if (CanBeDriven) AddHint($"{label}: {KeyName(forwardBinding)} / {KeyName(reverseBinding)}");
        }

        public void AddFlap(Flap flap, string firstBinding, string secondBinding, string label)
        {
            flaps.Add((flap, CreateKey(firstBinding, label + " +"), CreateKey(secondBinding, label + " -")));
            if (!CanBeDriven) return;
            string keys = $"{KeyName(firstBinding)} / {KeyName(secondBinding)}";
            // If the same keys already steer the nose, a plain "tilt" line for them would only confuse.
            string tiltHint = $"{label} tilt: {keys}";
            bool keysSteerNose = keyHints.Exists(h => h.StartsWith(label + " nose") && h.EndsWith(": " + keys));
            switch (flap.KeysDo)
            {
                case Flap.KeyJob.NoseUpDown:
                    keyHints.Remove(tiltHint);
                    AddHint($"{label} nose up / down: {keys}");
                    break;
                case Flap.KeyJob.NoseRightLeft:
                    keyHints.Remove(tiltHint);
                    AddHint($"{label} nose right / left: {keys}");
                    break;
                case Flap.KeyJob.Tilt:
                    if (!keysSteerNose) AddHint(tiltHint);
                    break;
            }
            if (flap.TurnSign != 0f) AddHint($"{label} turn: A / D");
        }

        public void AddGyro(GyroStabilizer gyro, string toggleBinding, string label)
        {
            gyros.Add((gyro, CreateKey(toggleBinding, label + " on/off"), false));
            if (CanBeDriven && !string.IsNullOrEmpty(toggleBinding)) AddHint($"{label} on / off: {KeyName(toggleBinding)}");
        }

        public void AddDisconnector(Disconnector disconnector, string releaseBinding, string label)
        {
            disconnectors.Add((disconnector, CreateKey(releaseBinding, label)));
            if (CanBeDriven && !string.IsNullOrEmpty(releaseBinding)) AddHint($"{label} let go: {KeyName(releaseBinding)}");
        }

        public void AddPiston(Piston piston, string extendBinding, string label)
        {
            pistons.Add((piston, CreateKey(extendBinding, label)));
            if (CanBeDriven && !string.IsNullOrEmpty(extendBinding)) AddHint($"{label} out / in: {KeyName(extendBinding)}");
        }

        private void AddHint(string hint)
        {
            if (!keyHints.Contains(hint)) keyHints.Add(hint); // ten thrusters on one key = one line
        }

        /// <summary>A key's name for the HUD; several keys read "E or R".</summary>
        private static string KeyName(string binding)
        {
            List<string> paths = PartConfig.SplitBindings(binding);
            if (paths.Count == 0) return "(none)";
            return string.Join(" or ", paths.ConvertAll(path => InputControlPath.ToHumanReadableString(path,
                InputControlPath.HumanReadableStringOptions.OmitDevice | InputControlPath.HumanReadableStringOptions.UseShortNames)));
        }

        /// <summary>
        /// One action for a part's keys (e.g. "&lt;Keyboard&gt;/e", or several joined by "|": any of them
        /// presses it). Returns its slot, or -1. It is one slot (one bit) however many keys it has.
        /// Every player builds the same machine the same way, so the slots match on every computer.
        /// </summary>
        private int CreateKey(string binding, string label)
        {
            List<string> paths = PartConfig.SplitBindings(binding);
            if (!CanBeDriven || paths.Count == 0 || keySlots.Count >= DriveInput.MaxKeys) return -1;
            var action = new InputAction(type: InputActionType.Button);
            foreach (string path in paths) action.AddBinding(path);
            action.Enable();
            AddTouchButton(paths, label);
            keySlots.Add(action);
            keyBindings.Add(binding);
            return keySlots.Count - 1;
        }

        /// <summary>
        /// One on-screen button per action, for its first key (parts sharing a key share the button).
        /// None if one of its keys is already on the stick or the Brake button.
        /// </summary>
        private void AddTouchButton(List<string> paths, string label)
        {
            foreach (string path in paths)
                if (TouchDriveControls.StickDirectionOf(path) != TouchDriveControls.StickDirection.None) return;
            string first = paths[0];
            if (touchButtons.Exists(b => b.binding == first)) return;
            touchButtons.Add((first, $"{KeyName(first)}\n<size=75%>{label}</size>"));
        }

        private void OnDestroy()
        {
            if (usesDriveMap)
            {
                usesDriveMap = false;
                driveMapUsers--;
                if (driveMapUsers <= 0)
                {
                    driveMapUsers = 0;
                    driveMap.Disable();
                }
            }
            // Actions we created ourselves must be disposed, or they keep listening to the keyboard.
            foreach (InputAction action in keySlots)
            {
                action.Disable();
                action.Dispose();
            }
            keySlots.Clear();
        }

        /// <summary>What this computer's keyboard / gamepad says right now.</summary>
        public DriveInput ReadLocalInput()
        {
            var input = new DriveInput();
            if (!CanBeDriven || throttleAction == null) return input;
            // Keyboard / gamepad and the on-screen controls add up.
            input.Throttle = Mathf.Clamp(throttleAction.ReadValue<float>() + TouchDriveControls.Throttle, -1f, 1f);
            input.Steer = Mathf.Clamp(steerAction.ReadValue<float>() + TouchDriveControls.Steer, -1f, 1f);
            input.Brake = Mathf.Max(handbrakeAction.IsPressed() ? 1f : 0f, TouchDriveControls.Brake);

            if (resetAction.WasPressedThisFrame()) localResetCount++;
            // A tap on the Flip button counts like R (only taps made while we're reading).
            if (lastTouchFlips >= 0 && TouchDriveControls.FlipPresses != lastTouchFlips) localResetCount++;
            lastTouchFlips = TouchDriveControls.FlipPresses;
            input.ResetCount = localResetCount;

            for (int i = 0; i < keySlots.Count; i++)
                input.SetKey(i, keySlots[i].IsPressed() || TouchDriveControls.IsDown(keyBindings[i]));
            return input;
        }

        private void Update()
        {
            if (Simulate)
            {
                foreach (VehicleController body in bodies)
                {
                    if (body != null && body.transform.position.y < FallLimit)
                    {
                        ResetToSpawn();
                        break;
                    }
                }
            }
            if (!CanBeDriven) return;

            InputSource source = InputMode;
            DriveInput input = source == InputSource.Local ? ReadLocalInput()
                : source == InputSource.Remote ? RemoteInput
                : new DriveInput { ResetCount = lastResetCount };
            // A new source counts its R presses from its own number: no flip just for switching.
            if (source != lastSource) lastResetCount = input.ResetCount;
            lastSource = source;
            CurrentInput = input;
            Apply(input);

            if (input.ResetCount != lastResetCount)
            {
                lastResetCount = input.ResetCount;
                if (Simulate) FlipUpright();
            }
        }

        /// <summary>Passes the controls on to the wheels and parts.</summary>
        private void Apply(DriveInput input)
        {
            float steer = input.Steer;
            foreach (VehicleController body in bodies) body.SetDriveInput(input.Throttle, steer, input.Brake);

            foreach (var (thruster, key) in thrusters) thruster.Amount = input.IsKeyDown(key) ? 1f : 0f;
            foreach (var (actuator, plus, minus) in actuators)
            {
                float value = (input.IsKeyDown(plus) ? 1f : 0f) - (input.IsKeyDown(minus) ? 1f : 0f);
                if (actuator.FollowSteering) value += steer; // rudders and steered axles
                actuator.Input = Mathf.Clamp(value, -1f, 1f);
            }
            foreach (var (propeller, forwardKey, reverseKey) in propellers)
            {
                propeller.Input = (input.IsKeyDown(forwardKey) ? 1f : 0f) - (input.IsKeyDown(reverseKey) ? 1f : 0f);
                propeller.Steer = steer; // water propellers swing their push with A / D
            }
            foreach (var (flap, firstKey, secondKey) in flaps)
            {
                flap.Keys = (input.IsKeyDown(firstKey) ? 1f : 0f) - (input.IsKeyDown(secondKey) ? 1f : 0f);
                flap.Turn = -steer; // A (steer -1) = turn left
            }
            for (int i = 0; i < gyros.Count; i++)
            {
                var (gyro, key, wasDown) = gyros[i];
                bool down = input.IsKeyDown(key);
                if (down && !wasDown) gyro.On = !gyro.On; // each press flips it
                gyros[i] = (gyro, key, down);
            }
            foreach (var (disconnector, key) in disconnectors) disconnector.SetKey(input.IsKeyDown(key));
            foreach (var (piston, key) in pistons) piston.SetKey(input.IsKeyDown(key));
        }

        /// <summary>
        /// Puts the machine back on its wheels: lifted 2 m, upright, facing the same way.
        /// Every body turns around the seat body together, so joints stay where they belong.
        /// </summary>
        public void FlipUpright()
        {
            Transform pivot = seatBody.transform;
            Vector3 forward = seatBody.Forward;
            Vector3 heading = new Vector3(forward.x, 0f, forward.z);
            if (heading.sqrMagnitude < 0.01f) heading = new Vector3(pivot.up.x, 0f, pivot.up.z); // nose straight up/down
            if (heading.sqrMagnitude < 0.01f) heading = Vector3.forward;

            // Rotation that makes "up" up again while keeping the heading.
            Vector3 localForward = pivot.InverseTransformDirection(forward);
            Quaternion target = Quaternion.LookRotation(heading.normalized, Vector3.up) *
                                Quaternion.Inverse(Quaternion.LookRotation(new Vector3(localForward.x, 0f, localForward.z).normalized, Vector3.up));
            Quaternion delta = target * Quaternion.Inverse(pivot.rotation);

            Vector3 centre = pivot.position;
            Vector3 lift = Vector3.up * 2f;
            foreach (VehicleController body in bodies)
            {
                Transform t = body.transform;
                Place(body, centre + lift + delta * (t.position - centre), delta * t.rotation);
            }
        }

        private void ResetToSpawn()
        {
            for (int i = 0; i < bodies.Count; i++) Place(bodies[i], spawnPoses[i].position, spawnPoses[i].rotation);
        }

        private static void Place(VehicleController body, Vector3 position, Quaternion rotation)
        {
            Rigidbody rb = body.Body;
            rb.position = position;
            rb.rotation = rotation;
            body.transform.SetPositionAndRotation(position, rotation);
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }
}
