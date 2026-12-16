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
        /// How a push at some point of a machine turns it, split into the three ways a plane can turn.
        /// Each result is the lever arm in metres (0 = that push doesn't turn the machine that way):
        ///   pitch &gt; 0: lifts the nose,  roll &gt; 0: lifts the right side (rolls left),  yaw &gt; 0: swings the nose left.
        /// Flaps use it to work out by themselves which way to tilt for each key.
        /// </summary>
        /// <param name="offset">From the machine's balance point to where the push happens.</param>
        /// <param name="push">Direction of the push (unit length).</param>
        /// <param name="forward">The machine's forward (unit, level).</param>
        /// <param name="up">The machine's up (unit).</param>
        public static void TurnArms(Vector3 offset, Vector3 push, Vector3 forward, Vector3 up,
            out float pitch, out float roll, out float yaw)
        {
            Vector3 right = Vector3.Cross(up, forward);
            Vector3 torque = Vector3.Cross(offset, push);
            // A torque spins the machine; the point at "direction" then moves along torque x direction.
            pitch = Vector3.Dot(Vector3.Cross(torque, forward), up);  // nose moves up
            roll = Vector3.Dot(Vector3.Cross(torque, right), up);     // right side moves up
            yaw = -Vector3.Dot(Vector3.Cross(torque, forward), right); // nose moves left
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
