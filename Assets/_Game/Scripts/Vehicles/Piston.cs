using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A piston: the part on its top face slides straight out (up to its length) and back in.
    ///   "Hold to extend" on:  out while the key is held, back in when it is let go.
    ///   "Hold to extend" off: each press of the key switches between out and in.
    /// It moves at a set speed; a stiff joint drive holds the part where the piston says.
    /// The <see cref="Machine"/> calls <see cref="SetKey"/> every frame.
    /// </summary>
    public class Piston : MonoBehaviour
    {
        /// <summary>Drive stiffness per kg of the heavier side, per metre of error (newtons), at strength 1x.</summary>
        public const float StiffnessPerKg = 3000f;
        /// <summary>Height of the moving plate above the part's centre, as built (see the prefab).</summary>
        private const float PlateHeight = 0.44f;
        /// <summary>Length of the rod as built: from its base (0.05) to the plate.</summary>
        private const float RodLength = PlateHeight - 0.05f;

        private ConfigurableJoint joint;
        private float length, speed;
        private bool hold;
        private bool wasDown;
        private Transform plate, rod;

        /// <summary>True while it is going out (or is out).</summary>
        public bool Extending { get; private set; }
        /// <summary>Where it is trying to be: metres out, 0..length.</summary>
        public float Target { get; private set; }
        /// <summary>How far out the moving plate really is (metres).</summary>
        public float Extension => plate != null ? SlideJoint.Offset(transform, plate, PlateHeight) : 0f;
        public float Length => length;

        public void Init(ConfigurableJoint slideJoint, float lengthMetres, float metresPerSecond, float strength,
            bool holdToExtend, float heavierMass, float reducedMass, Transform movingPlate)
        {
            joint = slideJoint;
            length = lengthMetres;
            speed = metresPerSecond;
            hold = holdToExtend;
            plate = movingPlate;
            rod = transform.Find("Rod");

            float stiffness = StiffnessPerKg * heavierMass * strength;
            joint.xDrive = new JointDrive
            {
                positionSpring = stiffness,
                positionDamper = 2f * Mathf.Sqrt(stiffness * reducedMass), // critically damped: no wobble
                maximumForce = float.MaxValue,
            };
            joint.targetPosition = SlideJoint.Target(0f, 0f, length);
        }

        /// <summary>The piston's key, every frame.</summary>
        public void SetKey(bool down)
        {
            if (hold) Extending = down;
            else if (down && !wasDown) Extending = !Extending; // each press switches
            wasDown = down;
        }

        /// <summary>One step of the target moving towards fully out (or in) at <paramref name="speed"/>.</summary>
        public static float StepTarget(float target, bool extending, float length, float speed, float dt)
        {
            return Mathf.MoveTowards(target, extending ? length : 0f, speed * dt);
        }

        private void FixedUpdate()
        {
            if (joint == null) return;
            Target = StepTarget(Target, Extending, length, speed, Time.fixedDeltaTime);
            joint.targetPosition = SlideJoint.Target(Target, 0f, length);
        }

        private void LateUpdate()
        {
            SlideJoint.StretchTo(rod, transform, plate, RodLength);
        }
    }
}
