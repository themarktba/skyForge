using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A helium balloon: pulls its body straight up with a set lift (in kg it can hold up).
    /// Like a real balloon it gets weaker high up: full lift below its float height, fading to nothing
    /// a few metres above it. So a build that is light enough rises and then hovers at about that height
    /// instead of flying away forever. Air drag stops it bobbing up and down.
    /// It pushes where it sits: a balloon on top keeps a build upright, one on the side tips it over.
    /// </summary>
    public class Balloon : MonoBehaviour
    {
        /// <summary>Lift fades from full to nothing over this many metres, centred on the float height.</summary>
        public const float FadeBand = 6f;
        /// <summary>Air drag per kg of lift, in newtons per m/s (a big soft balloon is slow in air).</summary>
        private const float DragPerKg = 0.4f;

        private Rigidbody body;
        private float liftKg;
        private float floatHeight;

        /// <summary>The force applied in the last physics step (for testing and debugging).</summary>
        public Vector3 LastForce { get; private set; }

        public void Init(Rigidbody vehicleBody, float liftKilograms, float heightMetres)
        {
            body = vehicleBody;
            liftKg = Mathf.Max(0f, liftKilograms);
            floatHeight = heightMetres;
        }

        /// <summary>
        /// How much of its lift a balloon has at <paramref name="height"/>: 1 well below its float height,
        /// 0.5 right at it, 0 well above it.
        /// </summary>
        public static float LiftFraction(float height, float floatHeight)
        {
            return Mathf.Clamp01(0.5f - (height - floatHeight) / FadeBand);
        }

        /// <summary>The upward pull, in newtons, of a balloon lifting <paramref name="liftKg"/> at a height.</summary>
        public static float LiftForce(float liftKg, float height, float floatHeight)
        {
            return liftKg * -Physics.gravity.y * LiftFraction(height, floatHeight);
        }

        private void FixedUpdate()
        {
            if (body == null || body.isKinematic) return; // a co-op guest only shows what the host simulates
            Vector3 point = transform.position;
            Vector3 lift = Vector3.up * LiftForce(liftKg, point.y, floatHeight);
            Vector3 drag = -body.GetPointVelocity(point) * (liftKg * DragPerKg);
            LastForce = lift + drag;
            body.AddForceAtPosition(LastForce, point);
        }
    }
}
