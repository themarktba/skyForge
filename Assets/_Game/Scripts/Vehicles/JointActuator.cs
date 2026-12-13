using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Drives a hinge or motor part's <see cref="HingeJoint"/> from its keys.
    ///   Hinge: the keys move a target angle; a strong spring pulls the joint to it (within ±limit).
    ///          With "return to centre" on, letting go swings it back to 0.
    ///   Motor: the keys spin it forwards / backwards at the set speed; letting go holds it still.
    ///          With "return to 0°" on, letting go turns it back to where it started instead.
    ///          With a max angle (above 0) it can only turn that far either way from where it started.
    /// The <see cref="Machine"/> sets <see cref="Input"/> (-1..1) every frame.
    /// </summary>
    public class JointActuator : MonoBehaviour
    {
        public enum Kind { Hinge, Motor }

        /// <summary>-1..1 from the part's two keys.</summary>
        public float Input { get; set; }
        /// <summary>Hinge setting: also turns with the steering keys (A/D), e.g. for a rudder.</summary>
        public bool FollowSteering { get; set; }
        public Kind Type { get; private set; }

        /// <summary>Motor returning to 0°: degrees/second of speed per degree it is away from 0.</summary>
        private const float ReturnGain = 6f;
        public HingeJoint Joint { get; private set; }
        /// <summary>Hinge: the angle it is trying to reach, in degrees.</summary>
        public float TargetAngle { get; private set; }

        private float speed;     // hinge: degrees/second the target moves; motor: degrees/second it spins
        private float limit;     // degrees either way; motor: 0 = no limit
        private bool selfCentre; // hinge: return to centre; motor: return to 0°
        private float strength;  // motor: max torque; hinge: spring stiffness

        private Quaternion startRotation; // motor: the turning side's rotation (relative to the base) at the start

        /// <summary>The turning side's rotation as seen from the base (or the world if there is no base).</summary>
        private Quaternion RelativeRotation()
        {
            Quaternion turning = Joint.transform.rotation;
            return Joint.connectedBody != null ? Quaternion.Inverse(Joint.connectedBody.rotation) * turning : turning;
        }

        /// <summary>
        /// How far the motor has turned from where it started, -180..180 degrees.
        /// Worked out from the two sides' rotations instead of HingeJoint.angle, which can briefly read NaN
        /// (and a NaN sent to the motor breaks the whole vehicle).
        /// </summary>
        private float MotorAngle()
        {
            // The turn since the start, in the turning side's own axes; its twist around the hinge axis is the angle.
            Quaternion turn = Quaternion.Inverse(startRotation) * RelativeRotation();
            Vector3 axis = Joint.axis.normalized;
            float along = turn.x * axis.x + turn.y * axis.y + turn.z * axis.z;
            float degrees = 2f * Mathf.Atan2(along, turn.w) * Mathf.Rad2Deg;
            return Mathf.DeltaAngle(0f, degrees); // wrap to -180..180
        }

        public void InitHinge(HingeJoint joint, float degreesPerSecond, float limitDegrees, bool returnToCentre, float springStrength)
        {
            Type = Kind.Hinge;
            Joint = joint;
            speed = degreesPerSecond;
            limit = limitDegrees;
            selfCentre = returnToCentre;
            strength = springStrength;

            joint.useLimits = true;
            joint.limits = new JointLimits { min = -limit, max = limit };
            joint.useSpring = true;
            joint.spring = new JointSpring { spring = strength, damper = strength * 0.08f, targetPosition = 0f };
        }

        public void InitMotor(HingeJoint joint, float degreesPerSecond, float maxTorque, bool returnToZero = false,
            float maxAngle = 0f)
        {
            Type = Kind.Motor;
            limit = maxAngle;
            selfCentre = returnToZero;
            Joint = joint;
            speed = degreesPerSecond;
            strength = maxTorque;
            startRotation = RelativeRotation(); // needs Joint set first
            joint.useMotor = true;
            joint.motor = new JointMotor { targetVelocity = 0f, force = strength, freeSpin = false };
        }

        private void FixedUpdate()
        {
            if (Joint == null) return;
            float dt = Time.fixedDeltaTime;

            if (Type == Kind.Hinge)
            {
                if (Mathf.Abs(Input) > 0.01f) TargetAngle += Input * speed * dt;
                else if (selfCentre) TargetAngle = Mathf.MoveTowards(TargetAngle, 0f, speed * dt);
                TargetAngle = Mathf.Clamp(TargetAngle, -limit, limit);

                JointSpring spring = Joint.spring;
                spring.targetPosition = TargetAngle;
                Joint.spring = spring;
            }
            else
            {
                float velocity = Input * speed;
                if (Mathf.Abs(Input) <= 0.01f && selfCentre)
                {
                    // Turn back towards 0° (the shorter way round), slowing down as it gets close.
                    velocity = Mathf.Clamp(-MotorAngle() * ReturnGain, -speed, speed);
                }
                if (limit > 0f)
                {
                    // Near the max angle it slows down and stops at it (and pushes back if it went past).
                    float angle = MotorAngle();
                    velocity = Mathf.Min(velocity, (limit - angle) * ReturnGain);
                    velocity = Mathf.Max(velocity, (-limit - angle) * ReturnGain);
                }
                // Otherwise letting go = target speed 0, so the motor holds its position like a brake.
                Joint.motor = new JointMotor { targetVelocity = velocity, force = strength, freeSpin = false };
            }
        }
    }
}
