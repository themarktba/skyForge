using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Drives a hinge or motor part's <see cref="HingeJoint"/> from its keys.
    ///   Hinge: the keys move a target angle; a strong spring pulls the joint to it (within ±limit).
    ///          With "return to centre" on, letting go swings it back to 0.
    ///   Motor: the keys spin it forwards / backwards at the set speed; letting go holds it still.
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
        public HingeJoint Joint { get; private set; }
        /// <summary>Hinge: the angle it is trying to reach, in degrees.</summary>
        public float TargetAngle { get; private set; }

        private float speed;     // hinge: degrees/second the target moves; motor: degrees/second it spins
        private float limit;     // hinge only, degrees either way
        private bool selfCentre; // hinge only
        private float strength;  // motor: max torque; hinge: spring stiffness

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

        public void InitMotor(HingeJoint joint, float degreesPerSecond, float maxTorque)
        {
            Type = Kind.Motor;
            Joint = joint;
            speed = degreesPerSecond;
            strength = maxTorque;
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
                // Letting go = target speed 0, so the motor holds its position like a brake.
                Joint.motor = new JointMotor { targetVelocity = Input * speed, force = strength, freeSpin = false };
            }
        }
    }
}
