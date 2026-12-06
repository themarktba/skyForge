using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A flap: a wing whose back half tilts up and down (the "Surface" child), so the pilot can steer in the air.
    ///
    /// You don't have to tell a flap what it is. When the machine spawns, each flap looks at where it sits
    /// compared to the machine's balance point and works out which way to tilt:
    ///   - lying flat behind (or in front of) the balance point, like a tail: its keys lift / drop the nose,
    ///   - standing upright, like a fin: its keys swing the nose right / left,
    ///   - anywhere else: its keys just tilt it (back edge up / down),
    ///   - and with "Turn with A / D": on the side of a wing A / D roll the plane (left and right flaps
    ///     tilt opposite ways); standing upright A / D swing the nose (a rudder).
    /// Left alone it lies flat, with no built-in lift angle, so a flap on a tail also keeps a plane steady.
    /// Under water it works the same, much stronger: a flap on the back of a boat is a rudder.
    /// </summary>
    public class Flap : MonoBehaviour
    {
        private const float BaseLift = 3f;        // same plate strength as a wing
        private const float TiltSpeed = 120f;     // degrees per second the surface moves
        private const float MinArm = 0.4f;        // metres: closer than this to the balance point = no effect that way

        /// <summary>What the flap's own two keys do, worked out from where it sits.</summary>
        public enum KeyJob { None, NoseUpDown, NoseRightLeft, Tilt }

        /// <summary>-1..1 from the flap's own keys: +1 = first key ("Nose up / right"), -1 = second key.</summary>
        public float Keys { get; set; }
        /// <summary>-1..1: +1 = turn left (from A / D).</summary>
        public float Turn { get; set; }

        /// <summary>Current tilt in degrees: + = back edge down (more lift on the flap's top side).</summary>
        public float Angle { get; private set; }
        /// <summary>Which way the flap tilts for its first key and for turn-left (+1, -1, or 0 = doesn't take part).</summary>
        public float KeySign { get; private set; }
        public float TurnSign { get; private set; }
        public KeyJob KeysDo { get; private set; }
        public Vector3 LastForce { get; private set; }

        private Rigidbody body;
        private Transform surface;
        private float liftFactor, maxAngle;

        /// <param name="liftMultiplier">"Lift" setting.</param>
        /// <param name="maxAngleDegrees">"Max angle" setting: how far the surface tilts at full input.</param>
        public void Init(Rigidbody vehicleBody, float liftMultiplier, float maxAngleDegrees)
        {
            body = vehicleBody;
            surface = transform.Find("Surface");
            liftFactor = BaseLift * liftMultiplier;
            maxAngle = maxAngleDegrees;
        }

        /// <summary>
        /// Works out which way to tilt for each control, from where the flap sits on the machine.
        /// </summary>
        /// <param name="centreWorld">The whole machine's balance point.</param>
        /// <param name="forwardWorld">The machine's forward (the seat's facing).</param>
        /// <param name="useKeys">"Use its keys" setting.</param>
        /// <param name="useTurn">"Turn with A / D" setting.</param>
        /// <param name="invert">"Reverse" setting: tilts the other way.</param>
        public void SetupControl(Vector3 centreWorld, Vector3 forwardWorld, bool useKeys, bool useTurn, bool invert)
        {
            KeySign = 0f;
            TurnSign = 0f;
            KeysDo = KeyJob.None;
            float flip = invert ? -1f : 1f;
            if (useKeys)
            {
                // Until we know better: the first key lifts the back edge (negative tilt).
                KeysDo = KeyJob.Tilt;
                KeySign = -flip;
            }
            Vector3 up = Vector3.up; // machines spawn upright
            Vector3 forward = Vector3.ProjectOnPlane(forwardWorld, up).normalized;
            if (forward.sqrMagnitude < 0.5f) forward = Vector3.forward;

            // Air only flows over a flap that faces forward or backward. One facing backward pushes the other way.
            float facing = Vector3.Dot(transform.forward, forward);
            if (Mathf.Abs(facing) < 0.5f) return; // sideways: no air over it, the keys still tilt it
            Vector3 push = transform.up * Mathf.Sign(facing); // where tilting the back edge down pushes the machine

            Aero.TurnArms(transform.position - centreWorld, push, forward, up, out float pitch, out float roll, out float yaw);
            bool lyingFlat = Mathf.Abs(Vector3.Dot(transform.up, up)) > 0.7f;

            if (useKeys && lyingFlat && Sign(pitch) != 0f)
            {
                KeysDo = KeyJob.NoseUpDown;
                KeySign = Sign(pitch) * flip;
            }
            else if (useKeys && !lyingFlat && Sign(yaw) != 0f)
            {
                KeysDo = KeyJob.NoseRightLeft;
                KeySign = -Sign(yaw) * flip; // first key = nose right (yaw arm counts "nose left")
            }
            if (useTurn) TurnSign = Sign(lyingFlat ? roll : yaw) * flip;
        }

        private static float Sign(float arm) => Mathf.Abs(arm) < MinArm ? 0f : Mathf.Sign(arm);

        private void FixedUpdate()
        {
            if (body == null) return;
            float dt = Time.fixedDeltaTime;
            float target = Mathf.Clamp(KeySign * Keys + TurnSign * Turn, -1f, 1f) * maxAngle;
            Angle = Mathf.MoveTowards(Angle, target, TiltSpeed * dt);

            Vector3 point = transform.position;
            float factor = liftFactor;
            if (WaterVolume.TryGetSurface(point, out float waterHeight) && point.y < waterHeight) factor *= Aero.WaterMultiplier;

            // Tilting the back edge down tips the flat side back, just like a wing's built-in angle.
            Vector3 normal = Quaternion.AngleAxis(-Angle, transform.right) * transform.up;
            LastForce = Aero.WingForce(body.GetPointVelocity(point), normal, factor);
            body.AddForceAtPosition(LastForce, point);
        }

        private void Update()
        {
            // The visible surface follows the tilt (its pivot is the hinge line across the middle).
            if (surface != null) surface.localRotation = Quaternion.AngleAxis(-Angle, Vector3.right);
        }
    }
}
