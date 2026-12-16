using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A simple, predictable wheel built from one raycast instead of Unity's WheelCollider.
    ///
    /// Every physics step it:
    ///   1. casts a ray down from the wheel to find the ground,
    ///   2. pushes the vehicle up like a spring (suspension),
    ///   3. pushes along the ground: drive / brake forwards, grip sideways (so the car doesn't slide),
    ///   4. moves and spins the visible tyre.
    ///
    /// The wheel's axle is the part's local X axis, so it rolls along the part's local Z.
    /// <see cref="VehicleController"/> sets the wheels up and calls <see cref="Simulate"/>.
    /// </summary>
    public class RaycastWheel : MonoBehaviour
    {
        // Sizes in metres. A wheel fills one 1x1x1 cell.
        public const float Radius = 0.5f;
        private const float TravelUp = 0.25f;   // how far the wheel can be pushed up into the car
        private const float TravelDown = 0.25f; // how far it can drop below where it was built
        // Spring squash when standing still. Less than TravelDown, so the wheels hold the vehicle
        // 0.15 m higher than it was built: blocks built on the floor don't scrape the ground.
        private const float RestCompression = 0.1f;

        [Tooltip("Sideways grip: 1 = cancel all sliding in one step, lower = more drift.")]
        [SerializeField] private float sideGrip = 0.6f;
        [Tooltip("Tyre friction: the most grip force is this times the load on the wheel.")]
        [SerializeField] private float friction = 1.3f;
        [Tooltip("Suspension damping (0 = bouncy, 1 = no bounce).")]
        [SerializeField] private float dampingRatio = 0.45f;

        // ---- Set by VehicleController ----
        /// <summary>-1..1: positive pushes the vehicle forward.</summary>
        public float Throttle { get; set; }
        /// <summary>0..1</summary>
        public float Brake { get; set; }
        /// <summary>Degrees around the vehicle's up axis.</summary>
        public float SteerAngle { get; set; }

        // ---- Player settings (Configure tool) ----
        /// <summary>Takes part in steering (front wheels steer; see VehicleController).</summary>
        public bool SteeringEnabled { get; set; } = true;
        /// <summary>Steers the opposite way.</summary>
        public bool ReverseSteering { get; set; }
        /// <summary>Gets engine power. Off = rolls freely (still brakes).</summary>
        public bool MotorEnabled { get; set; } = true;

        /// <summary>False if the wheel was built lying flat (axle pointing up) and so can't roll.</summary>
        public bool CanRoll { get; private set; }
        public bool IsGrounded { get; private set; }
        /// <summary>Where the wheel sits along the vehicle's forward axis (+ = in front of the balance point).</summary>
        public float ForwardOffset { get; private set; }

        private Rigidbody body;
        private VehicleController owner;
        private Transform visual;
        private float springRate, damperRate, massShare, maxDriveForce, brakeForce;
        private float driveSign = 1f; // makes "forward" match the seat even if the wheel was built backwards
        private float spinDegrees;
        private readonly RaycastHit[] hits = new RaycastHit[8];

        /// <param name="massShare">Mass this wheel carries (vehicle mass / wheel count).</param>
        /// <param name="driveAcceleration">Top acceleration the wheels give the vehicle, in m/s².</param>
        /// <param name="forwardLocal">The vehicle's forward direction, in the body's local space.</param>
        /// <param name="centreLocal">The whole machine's balance point, in the body's local space (front wheels steer).</param>
        public void Init(VehicleController vehicle, float massShare, float driveAcceleration, Vector3 forwardLocal, Vector3 centreLocal)
        {
            owner = vehicle;
            body = vehicle.Body;
            visual = transform.Find("Visual");
            this.massShare = Mathf.Max(0.1f, massShare);

            // Spring chosen so that standing still, weight = spring rate x RestCompression.
            float weight = this.massShare * -UnityEngine.Physics.gravity.y;
            springRate = weight / RestCompression;
            damperRate = 2f * dampingRatio * Mathf.Sqrt(springRate * this.massShare);
            maxDriveForce = this.massShare * driveAcceleration;
            brakeForce = this.massShare * 12f;

            Vector3 axleLocal = body.transform.InverseTransformDirection(transform.right);
            CanRoll = Mathf.Abs(axleLocal.y) < 0.7f;

            Vector3 rollLocal = Vector3.Cross(axleLocal, Vector3.up);
            float alignment = Vector3.Dot(rollLocal, forwardLocal);
            driveSign = alignment < -0.1f ? -1f : 1f;

            Vector3 offset = body.transform.InverseTransformPoint(transform.position) - centreLocal;
            ForwardOffset = Vector3.Dot(offset, forwardLocal);
        }

        /// <summary>Runs one physics step. Called from VehicleController.FixedUpdate.</summary>
        public void Simulate(float dt)
        {
            if (body == null || !CanRoll) return;

            Vector3 up = body.transform.up;
            Vector3 anchor = transform.position; // the wheel centre as built
            Vector3 rayStart = anchor + up * TravelUp;
            float rayLength = TravelUp + TravelDown + Radius;

            IsGrounded = FindGround(rayStart, -up, rayLength, out RaycastHit hit);
            if (!IsGrounded)
            {
                UpdateVisual(anchor - up * TravelDown, up, dt, freeSpin: true);
                return;
            }

            // ---- Suspension: a spring + damper pushing the body up ----
            float compression = rayLength - hit.distance; // metres
            Vector3 pointVelocity = owner.PointVelocity(hit.point);
            float compressionSpeed = -Vector3.Dot(pointVelocity, up);
            float load = Mathf.Max(0f, springRate * compression + damperRate * compressionSpeed);
            body.AddForceAtPosition(up * load, anchor);

            // ---- Directions along the ground ----
            Vector3 axle = transform.right;
            Vector3 roll = Quaternion.AngleAxis(SteerAngle, up) * Vector3.Cross(axle, up) * driveSign;
            roll = Vector3.ProjectOnPlane(roll, hit.normal).normalized;
            Vector3 side = Vector3.Cross(hit.normal, roll);

            float forwardSpeed = Vector3.Dot(pointVelocity, roll);
            float sideSpeed = Vector3.Dot(pointVelocity, side);

            // Sideways: the force that would stop this wheel's sliding in one step (scaled by grip).
            float sideForce = -sideSpeed * massShare / dt * sideGrip;

            // Forwards: engine, brakes, and a little rolling resistance so the car coasts to a stop.
            float engine = MotorEnabled ? Throttle * maxDriveForce : 0f;
            float forwardForce = engine - forwardSpeed * massShare * 0.15f;
            if (Brake > 0f)
            {
                // Never brake harder than what would stop the wheel this step (or it would roll backwards).
                float stopForce = Mathf.Abs(forwardSpeed) * massShare / dt;
                forwardForce -= Mathf.Sign(forwardSpeed) * Mathf.Min(brakeForce * Brake, stopForce);
            }

            // The tyre can only push as hard as friction allows (more weight on the wheel = more grip).
            Vector3 grip = Vector3.ClampMagnitude(roll * forwardForce + side * sideForce, friction * load);

            // Pushing at the wheel centre rather than at the ground contact makes the vehicle
            // much less likely to tip over in turns (a common, friendly game-physics trick).
            body.AddForceAtPosition(grip, anchor);

            Vector3 wheelCentre = hit.point + hit.normal * Radius;
            // driveSign undoes the flip above, so the tyre spins the way it is really rolling.
            spinDegrees += forwardSpeed * driveSign * dt / Radius * Mathf.Rad2Deg;
            UpdateVisual(wheelCentre, up, dt, freeSpin: false);
        }

        /// <summary>Closest hit that isn't part of our own vehicle.</summary>
        private bool FindGround(Vector3 origin, Vector3 direction, float length, out RaycastHit closest)
        {
            closest = default;
            int count = UnityEngine.Physics.RaycastNonAlloc(origin, direction, hits, length,
                UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].rigidbody == body) continue;
                if (!found || hits[i].distance < closest.distance)
                {
                    closest = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private void UpdateVisual(Vector3 centre, Vector3 up, float dt, bool freeSpin)
        {
            if (visual == null) return;
            if (freeSpin && MotorEnabled) spinDegrees += Throttle * 720f * dt * driveSign; // spin in the air when revving

            Quaternion steer = Quaternion.AngleAxis(SteerAngle, up);
            visual.SetPositionAndRotation(centre, steer * transform.rotation * Quaternion.AngleAxis(spinDegrees, Vector3.right));
        }
    }
}
