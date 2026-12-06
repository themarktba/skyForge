using UnityEngine;

namespace SkyForge.VehiclePhysics
{
    /// <summary>
    /// The simple maths behind wings and propellers, kept apart from MonoBehaviours so it can be tested.
    /// </summary>
    public static class Aero
    {
        /// <summary>Water is far denser than air, so a wing under water (a rudder or keel) pushes much harder.</summary>
        public const float WaterMultiplier = 30f;

        /// <summary>
        /// Flat-plate wing: it pushes back against the air flowing *through* it.
        /// A wing tilted a little nose-up while moving forward gets pushed up (lift) and a bit back (drag).
        /// Force = -normal x (speed through the plate) x (total speed) x liftFactor.
        /// </summary>
        /// <param name="velocity">How the wing moves through the air (world space, m/s).</param>
        /// <param name="normal">The wing's flat side direction (its local up), unit length.</param>
        /// <param name="liftFactor">Strength: about 3 for a 1 m² plate in air.</param>
        public static Vector3 WingForce(Vector3 velocity, Vector3 normal, float liftFactor)
        {
            float throughPlate = Vector3.Dot(velocity, normal);
            return -normal * (throughPlate * velocity.magnitude * liftFactor);
        }

        /// <summary>
        /// Propeller thrust falls off as the air (or water) already rushes past at its top speed,
        /// so a propeller plane has a natural top speed. Reversing gives less thrust.
        /// </summary>
        /// <param name="input">-1..1 from the keys.</param>
        /// <param name="axialSpeed">Speed along the thrust direction, m/s.</param>
        public static float PropellerThrust(float power, float input, float axialSpeed, float topSpeed)
        {
            if (Mathf.Approximately(input, 0f)) return 0f;
            float speedInPushDirection = axialSpeed * Mathf.Sign(input);
            float falloff = Mathf.Clamp01(1f - speedInPushDirection / topSpeed);
            float strength = input > 0f ? 1f : 0.5f;
            return power * input * strength * falloff;
        }
    }
}
