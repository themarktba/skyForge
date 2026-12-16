using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A spring (suspension): the part on its top face can squash in or stretch out along the spring, up to
    /// its travel either way, and is pushed back to where it was built. Damping makes the bounce die down.
    ///
    /// Its stiffness is worked out from the machine's weight, shared between all its springs, so that at
    /// stiffness 1x the springs squash about 40% of their travel just holding the machine up. That way the
    /// default works for a light kart and a heavy truck alike.
    /// </summary>
    public class SuspensionSpring : MonoBehaviour
    {
        /// <summary>At 1x, holding up its share of the weight squashes the spring this much of its travel.</summary>
        public const float RestSquash = 0.4f;
        private const float PlateHeight = 0.44f;  // the moving plate's height above the part's centre, as built
        private const float CoilBottom = -0.1f;   // where the coil starts (see the prefab)

        private ConfigurableJoint joint;
        private Transform plate, coil;

        public float Stiffness { get; private set; }
        public float Damping { get; private set; }
        /// <summary>How far the moving plate is from where it was built (minus = squashed).</summary>
        public float Offset => plate != null ? SlideJoint.Offset(transform, plate, PlateHeight) : 0f;

        /// <summary>Spring stiffness (newtons per metre) so that <paramref name="loadKg"/> squashes it RestSquash of its travel.</summary>
        public static float StiffnessFor(float loadKg, float travel, float stiffnessScale)
        {
            return loadKg * -Physics.gravity.y / (RestSquash * Mathf.Max(0.01f, travel)) * stiffnessScale;
        }

        /// <summary>Damper (newtons per m/s) for a spring holding <paramref name="loadKg"/>: at 1x, half of "no bounce at all".</summary>
        public static float DampingFor(float stiffness, float loadKg, float dampingScale)
        {
            return dampingScale * Mathf.Sqrt(stiffness * Mathf.Max(0.1f, loadKg));
        }

        /// <param name="loadKg">This spring's share of the machine's weight.</param>
        public void Init(ConfigurableJoint slideJoint, float loadKg, float travel, float stiffnessScale, float dampingScale,
            Transform movingPlate)
        {
            joint = slideJoint;
            plate = movingPlate;
            coil = transform.Find("Coil");
            Stiffness = StiffnessFor(loadKg, travel, stiffnessScale);
            Damping = DampingFor(Stiffness, loadKg, dampingScale);
            joint.xDrive = new JointDrive { positionSpring = Stiffness, positionDamper = Damping, maximumForce = float.MaxValue };
            joint.targetPosition = SlideJoint.Target(0f, -travel, travel);
        }

        private void LateUpdate()
        {
            SlideJoint.StretchTo(coil, transform, plate, PlateHeight - CoilBottom);
        }
    }
}
