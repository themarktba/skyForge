using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A set of rigid bodies joined by hinges / motors: one "machine" the player controls as a whole.
    /// (A build without joints is just one body, and so one machine.)
    ///
    /// If the machine has the driver's seat, this reads all of its controls:
    ///   - the Drive keys (W/S, A/D, Space) for every wheel on every body,
    ///   - each thruster's / propeller's / hinge's / motor's / flap's own keys, as set with the Configure tool,
    ///   - R to flip the whole machine upright.
    /// Parts that aren't connected to the seat can't be controlled.
    /// </summary>
    public class Machine : MonoBehaviour
    {
        private const float FallLimit = -30f; // below this height the machine is put back where it started

        private readonly List<VehicleController> bodies = new List<VehicleController>();
        private readonly List<(Vector3 position, Quaternion rotation)> spawnPoses = new List<(Vector3, Quaternion)>();
        private readonly List<(Thruster thruster, InputAction key)> thrusters = new List<(Thruster, InputAction)>();
        private readonly List<(JointActuator actuator, InputAction plus, InputAction minus)> actuators =
            new List<(JointActuator, InputAction, InputAction)>();
        private readonly List<(Propeller propeller, InputAction forward, InputAction reverse)> propellers =
            new List<(Propeller, InputAction, InputAction)>();
        private readonly List<(Flap flap, InputAction firstKey, InputAction secondKey)> flaps =
            new List<(Flap, InputAction, InputAction)>();
        private readonly List<InputAction> ownedActions = new List<InputAction>();
        private readonly List<string> keyHints = new List<string>();

        /// <summary>Short "part: keys" lines for the HUD, e.g. "Hinge: E / Q".</summary>
        public IReadOnlyList<string> KeyHints => keyHints;

        private VehicleController seatBody;
        private InputActionMap driveMap;
        private InputAction throttleAction, steerAction, handbrakeAction, resetAction;

        /// <summary>True for the machine with the driver's seat (the one you control).</summary>
        public bool HasDriver { get; private set; }
        /// <summary>The seat (or the first body, if there is no seat): the camera follows it.</summary>
        public Transform Seat { get; private set; }
        public IReadOnlyList<VehicleController> Bodies => bodies;
        public int ThrusterCount => thrusters.Count;
        public int ActuatorCount => actuators.Count;
        public int PropellerCount => propellers.Count;
        public int FlapCount => flaps.Count;

        public Vector3 Forward => seatBody != null ? seatBody.Forward : Vector3.forward;
        public float ForwardSpeed => seatBody != null ? seatBody.ForwardSpeed : 0f;

        /// <param name="seat">The driver's seat, or null if nobody drives this machine.</param>
        /// <param name="seatBodyController">The body the seat is welded to (or the first body).</param>
        public void Init(IEnumerable<VehicleController> machineBodies, Transform seat, VehicleController seatBodyController, InputActionAsset controls)
        {
            bodies.AddRange(machineBodies);
            foreach (VehicleController body in bodies) spawnPoses.Add((body.transform.position, body.transform.rotation));
            seatBody = seatBodyController;
            HasDriver = seat != null;
            Seat = seat != null ? seat : seatBody.transform;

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

        public void AddThruster(Thruster thruster, string binding, string label)
        {
            thrusters.Add((thruster, HasDriver ? CreateKey(binding) : null));
            if (HasDriver) AddHint($"{label}: {KeyName(binding)}");
        }

        public void AddActuator(JointActuator actuator, string plusBinding, string minusBinding, string label)
        {
            actuators.Add((actuator, HasDriver ? CreateKey(plusBinding) : null, HasDriver ? CreateKey(minusBinding) : null));
            if (HasDriver) AddHint($"{label}: {KeyName(plusBinding)} / {KeyName(minusBinding)}");
        }

        public void AddPropeller(Propeller propeller, string forwardBinding, string reverseBinding, string label)
        {
            propellers.Add((propeller, HasDriver ? CreateKey(forwardBinding) : null, HasDriver ? CreateKey(reverseBinding) : null));
            if (HasDriver) AddHint($"{label}: {KeyName(forwardBinding)} / {KeyName(reverseBinding)}");
        }

        public void AddFlap(Flap flap, string firstBinding, string secondBinding, string label)
        {
            flaps.Add((flap, HasDriver ? CreateKey(firstBinding) : null, HasDriver ? CreateKey(secondBinding) : null));
            if (!HasDriver) return;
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

        private void AddHint(string hint)
        {
            if (!keyHints.Contains(hint)) keyHints.Add(hint); // ten thrusters on one key = one line
        }

        private static string KeyName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "(none)";
            return InputControlPath.ToHumanReadableString(path,
                InputControlPath.HumanReadableStringOptions.OmitDevice | InputControlPath.HumanReadableStringOptions.UseShortNames);
        }

        /// <summary>A one-key action for a part's binding (e.g. "&lt;Keyboard&gt;/e").</summary>
        private InputAction CreateKey(string binding)
        {
            if (string.IsNullOrEmpty(binding)) return null;
            var action = new InputAction(type: InputActionType.Button, binding: binding);
            action.Enable();
            ownedActions.Add(action);
            return action;
        }

        private void OnDestroy()
        {
            driveMap?.Disable();
            // Actions we created ourselves must be disposed, or they keep listening to the keyboard.
            foreach (InputAction action in ownedActions)
            {
                action.Disable();
                action.Dispose();
            }
            ownedActions.Clear();
        }

        private void Update()
        {
            foreach (VehicleController body in bodies)
            {
                if (body != null && body.transform.position.y < FallLimit)
                {
                    ResetToSpawn();
                    break;
                }
            }
            if (!HasDriver) return;

            float throttle = throttleAction.ReadValue<float>();
            float steer = steerAction.ReadValue<float>();
            float brake = handbrakeAction.IsPressed() ? 1f : 0f;
            foreach (VehicleController body in bodies) body.SetDriveInput(throttle, steer, brake);

            foreach (var (thruster, key) in thrusters) thruster.Amount = key != null && key.IsPressed() ? 1f : 0f;
            foreach (var (actuator, plus, minus) in actuators)
            {
                float input = (plus != null && plus.IsPressed() ? 1f : 0f) - (minus != null && minus.IsPressed() ? 1f : 0f);
                if (actuator.FollowSteering) input += steer; // rudders and steered axles
                actuator.Input = Mathf.Clamp(input, -1f, 1f);
            }

            foreach (var (propeller, forwardKey, reverseKey) in propellers)
            {
                propeller.Input = (forwardKey != null && forwardKey.IsPressed() ? 1f : 0f) - (reverseKey != null && reverseKey.IsPressed() ? 1f : 0f);
            }

            foreach (var (flap, firstKey, secondKey) in flaps)
            {
                flap.Keys = (firstKey != null && firstKey.IsPressed() ? 1f : 0f) - (secondKey != null && secondKey.IsPressed() ? 1f : 0f);
                flap.Turn = -steer; // A (steer -1) = turn left
            }

            if (resetAction.WasPressedThisFrame()) FlipUpright();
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
