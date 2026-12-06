using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.VehiclePhysics
{
    /// <summary>
    /// Makes a rigid body float. Each part is one "sample point" with its own lift (the part's buoyancy).
    /// Every physics step, each sample under water pushes up (more the deeper it is, up to fully under)
    /// and is slowed down by water drag. Pushing at each part's own position makes a lopsided boat
    /// tilt and settle naturally.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Buoyancy : MonoBehaviour
    {
        [Tooltip("Water drag per part, in newtons per m/s of speed.")]
        [SerializeField] private float dragPerPart = 15f;
        [Tooltip("Up/down damping per kg of lift, so floating things settle instead of bobbing for ages.")]
        [SerializeField] private float bobDamping = 6f;

        private readonly List<(Vector3 localPoint, float liftKg)> samples = new List<(Vector3, float)>();
        private Rigidbody body;

        /// <summary>True if any part was in water during the last physics step.</summary>
        public bool InWater { get; private set; }
        public int SampleCount => samples.Count;

        private void Awake() => body = GetComponent<Rigidbody>();

        /// <param name="localPoint">The part's centre, in this body's local space.</param>
        /// <param name="liftKg">How many kg it holds up when fully under water.</param>
        public void AddSample(Vector3 localPoint, float liftKg) => samples.Add((localPoint, liftKg));

        private void FixedUpdate()
        {
            InWater = false;
            float gravity = -UnityEngine.Physics.gravity.y;
            foreach (var (localPoint, liftKg) in samples)
            {
                Vector3 point = transform.TransformPoint(localPoint);
                if (!WaterVolume.TryGetSurface(point, out float surface)) continue;

                float submerged = WaterVolume.SubmergedFraction(point.y, surface);
                if (submerged <= 0f) continue;
                InWater = true;

                // A part only dipped a little in the water still feels most of the drag
                // (a floating boat sits high, but water still slows it), so drag ramps up quickly.
                float wetness = Mathf.Min(1f, submerged * 4f);
                Vector3 velocity = body.GetPointVelocity(point);

                Vector3 lift = Vector3.up * (liftKg * gravity * submerged);
                Vector3 drag = -velocity * (dragPerPart * wetness);
                Vector3 bob = Vector3.up * (-velocity.y * liftKg * bobDamping * wetness);
                body.AddForceAtPosition(lift + drag + bob, point);
            }
        }
    }
}
