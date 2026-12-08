using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// The Gyroscope part: twists its body back towards a set tilt, like a self-levelling toy.
    ///   - Its arrow (local +Z) says which way is "nose". Nose tilt and roll are set with the Configure tool
    ///     (0° and 0° = level).
    ///   - It never fights turning left or right (yaw), so cars and planes still steer.
    ///   - Its key switches it on and off (e.g. off for stunts).
    /// It works like a spring with a damper: the further off it is, the harder it pushes, and it brakes
    /// the tipping speed so the build settles instead of wobbling. Its push grows with the weight of its
    /// body (so it can hold up a nose that is a bit heavy), but it is capped: a big crash still knocks
    /// the build over, and it can't lift a whole car off the ground.
    /// </summary>
    public class GyroStabilizer : MonoBehaviour
    {
        /// <summary>Twist per radian of tilt, per kg of its body, at strength 1 (N·m).</summary>
        public const float StiffnessPerKg = 40f;
        /// <summary>The most it can twist, per kg of its body, at strength 1 (N·m).</summary>
        public const float MaxTorquePerKg = 20f;

        private Rigidbody body;
        private float pitch, roll, strength;
        private Transform spinner;
        private Quaternion localRotation; // the part's turn inside its body

        /// <summary>Switched by its key (see <see cref="Machine"/>).</summary>
        public bool On { get; set; } = true;

        /// <summary>The twist applied in the last physics step (N·m, for testing).</summary>
        public Vector3 LastTorque { get; private set; }

        public void Init(Rigidbody vehicleBody, float pitchDegrees, float rollDegrees, float strengthMultiplier, bool startOn)
        {
            body = vehicleBody;
            pitch = pitchDegrees;
            roll = rollDegrees;
            strength = Mathf.Max(0f, strengthMultiplier);
            On = startOn;
            spinner = transform.Find("Spinner");
            localRotation = Quaternion.Inverse(body.transform.rotation) * transform.rotation;
        }

        /// <summary>
        /// The "up" the gyro wants: level, then tipped nose-up by <paramref name="pitchDegrees"/> and rolled
        /// right by <paramref name="rollDegrees"/>, keeping the heading the part points at right now.
        /// </summary>
        public static Vector3 TargetUp(Vector3 partForward, float pitchDegrees, float rollDegrees)
        {
            Vector3 heading = new Vector3(partForward.x, 0f, partForward.z);
            if (heading.sqrMagnitude < 0.0001f) heading = Vector3.forward; // pointing straight up / down
            // Unity: a positive X angle tips the nose down, a positive Z angle rolls left.
            Quaternion wanted = Quaternion.LookRotation(heading.normalized, Vector3.up) * Quaternion.Euler(-pitchDegrees, 0f, -rollDegrees);
            return wanted * Vector3.up;
        }

        /// <summary>
        /// The twist (N·m) that turns <paramref name="currentUp"/> towards <paramref name="targetUp"/>,
        /// minus the tipping speed (spin around world up, i.e. steering, is left alone).
        /// </summary>
        /// <param name="mass">The body's mass (kg): heavier bodies get a stronger push.</param>
        /// <param name="inertia">How hard the body is to turn (kg·m², roughly): sets the braking so it settles.</param>
        public static Vector3 Correction(Vector3 currentUp, Vector3 targetUp, Vector3 angularVelocity, float strength,
            float mass, float inertia)
        {
            if (strength <= 0f || mass <= 0f) return Vector3.zero;
            float k = StiffnessPerKg * mass * strength;
            float damping = 2f * Mathf.Sqrt(k * Mathf.Max(0.01f, inertia)); // "critical damping": settles without overshooting

            // Axis to turn around, and how far (radians).
            Vector3 axis = Vector3.Cross(currentUp, targetUp);
            float angle = Vector3.Angle(currentUp, targetUp) * Mathf.Deg2Rad;
            if (axis.sqrMagnitude > 1e-8f) axis.Normalize();
            else axis = Vector3.zero; // already there (or exactly upside down: any push will start it turning)
            if (axis == Vector3.zero && angle > 1f) axis = Vector3.Cross(currentUp, Vector3.right).normalized;

            Vector3 tipping = angularVelocity - Vector3.Project(angularVelocity, Vector3.up);
            Vector3 torque = axis * (angle * k) - tipping * damping;
            return Vector3.ClampMagnitude(torque, MaxTorquePerKg * mass * strength);
        }

        private void FixedUpdate()
        {
            LastTorque = Vector3.zero;
            if (!On || body == null || body.isKinematic) return; // a co-op guest only shows what the host simulates
            // Where the part points right now, from the physics body (the drawn one lags a little behind).
            Quaternion partRotation = body.rotation * localRotation;
            Vector3 inertia = body.inertiaTensor;
            LastTorque = Correction(partRotation * Vector3.up, TargetUp(partRotation * Vector3.forward, pitch, roll),
                body.angularVelocity, strength, body.mass, (inertia.x + inertia.y + inertia.z) / 3f);
            body.AddTorque(LastTorque);
        }

        private void Update()
        {
            // The ring spins while it's on, so you can see it working.
            if (spinner != null && On) spinner.Rotate(0f, 720f * Time.deltaTime, 0f, Space.Self);
        }
    }
}
