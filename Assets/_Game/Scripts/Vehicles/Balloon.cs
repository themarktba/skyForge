using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A helium block: pulls its body straight up with a set lift (in kg it can hold up).
    /// Like a real balloon it gets weaker high up: full lift below its float height, fading to nothing
    /// a few metres above it. So a build that is light enough rises and then hovers at about that height
    /// instead of flying away forever. Air drag stops it bobbing up and down.
    /// It pushes where it sits: a balloon on top keeps a build upright, one on the side tips it over.
    /// </summary>
    public class Balloon : MonoBehaviour
    {
        /// <summary>Lift fades from full to nothing over this many metres, centred on the float height.</summary>
        public const float FadeBand = 6f;
        /// <summary>Sideways air drag per kg of lift, in newtons per m/s (low, so propellers can push an airship).</summary>
        public const float SideDragPerKg = 0.4f;
        /// <summary>Up / down drag per kg of lift: much stronger, so a build settles at its height instead of bobbing.</summary>
        public const float UpDownDragPerKg = 1.5f;
        /// <summary>
        /// The most drag one physics step may use, as a share of what would stop the balloon's body dead.
        /// Physics moves in small steps: drag that is too strong for a light body overshoots every step and
        /// makes it shake (a 1 kg balloon on a rope is very light). Half is always safe.
        /// </summary>
        private const float MaxStopShare = 0.5f;

        private Rigidbody body;
        private float liftKg;
        private float floatHeight;
        private int balloonsOnBody = 1;
        // Bodies the up / down drag is spread over: its own body, plus anything tied to it by rope.
        private Rigidbody[] steadied;
        private int balloonsSharing = 1;

        /// <summary>The force applied in the last physics step (for testing and debugging).</summary>
        public Vector3 LastForce { get; private set; }

        public void Init(Rigidbody vehicleBody, float liftKilograms, float heightMetres)
        {
            body = vehicleBody;
            liftKg = Mathf.Max(0f, liftKilograms);
            floatHeight = heightMetres;
        }

        /// <summary>
        /// Called for a balloon tied by rope to other bodies: its up / down drag is spread over all of them
        /// (by weight), so it also steadies what hangs from it. <paramref name="balloonsInGroup"/> balloons share them.
        /// </summary>
        public void SetTiedBodies(Rigidbody[] bodies, int balloonsInGroup)
        {
            steadied = bodies;
            balloonsSharing = Mathf.Max(1, balloonsInGroup);
        }

        private void Start()
        {
            // Balloons on the same body share its "safe drag" (see MaxStopShare).
            if (body != null) balloonsOnBody = Mathf.Max(1, body.GetComponentsInChildren<Balloon>().Length);
            if (steadied == null)
            {
                steadied = new[] { body };
                balloonsSharing = balloonsOnBody;
            }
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

        /// <summary>
        /// Drag strength (newtons per m/s) that is safe for one physics step of <paramref name="step"/> seconds:
        /// the wanted <paramref name="drag"/>, but never more than <see cref="MaxStopShare"/> of what would stop
        /// <paramref name="massKg"/> dead in that step.
        /// </summary>
        public static float SafeDrag(float drag, float massKg, float step)
        {
            return Mathf.Min(drag, MaxStopShare * massKg / step);
        }

        private void FixedUpdate()
        {
            if (body == null || body.isKinematic) return; // a co-op guest only shows what the host simulates
            Vector3 point = transform.position;
            Vector3 lift = Vector3.up * LiftForce(liftKg, point.y, floatHeight);

            float step = Time.fixedDeltaTime;

            // Sideways drag: on its own body, where the balloon is. Capped so it can't make a light body shake.
            Vector3 velocity = body.GetPointVelocity(point);
            Vector3 sideways = new Vector3(velocity.x, 0f, velocity.z);
            Vector3 force = lift - sideways * SafeDrag(liftKg * SideDragPerKg, body.mass / balloonsOnBody, step);

            // Up / down drag: spread over its body and everything roped to it, by weight.
            // (A 1 kg balloon alone can't safely steady a 150 kg load; spread out, it can.)
            float totalMass = 0f;
            foreach (Rigidbody rb in steadied) totalMass += rb.mass;
            float upDownDrag = SafeDrag(liftKg * UpDownDragPerKg, totalMass / balloonsSharing, step);
            foreach (Rigidbody rb in steadied)
            {
                float share = upDownDrag * rb.mass / totalMass;
                if (rb == body)
                {
                    force.y -= velocity.y * share; // at the balloon, so it also stops the build rocking
                }
                else if (!rb.isKinematic)
                {
                    rb.AddForce(Vector3.up * (-rb.linearVelocity.y * share));
                }
            }

            LastForce = force;
            body.AddForceAtPosition(force, point);
        }
    }
}
