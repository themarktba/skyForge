using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A wing: air moving through its flat side (local Y) pushes back on it.
    /// Parts only turn in 90° steps, so every wing has a small built-in lift angle (like the curved shape
    /// of a real wing): a level wing whose front edge (+Z, the metal edge) faces forward lifts at speed.
    /// Flying backwards pushes it down instead. Under water it works as a rudder / keel.
    /// </summary>
    public class Wing : MonoBehaviour
    {
        private const float BaseLift = 3f;        // about right for a 1 m² plate in air
        private const float BuiltInAngle = 5f;    // degrees, front edge up

        private Rigidbody body;
        private float liftFactor;

        /// <summary>The force applied in the last physics step (for testing and debugging).</summary>
        public Vector3 LastForce { get; private set; }

        public void Init(Rigidbody vehicleBody, float liftMultiplier)
        {
            body = vehicleBody;
            liftFactor = BaseLift * liftMultiplier;
        }

        private void FixedUpdate()
        {
            if (body == null) return;
            Vector3 point = transform.position;
            float factor = liftFactor;
            if (WaterVolume.TryGetSurface(point, out float surface) && point.y < surface) factor *= Aero.WaterMultiplier;

            // Tip the "flat side" back a little: as if the front edge were raised by BuiltInAngle.
            Vector3 normal = Quaternion.AngleAxis(-BuiltInAngle, transform.right) * transform.up;
            LastForce = Aero.WingForce(body.GetPointVelocity(point), normal, factor);
            body.AddForceAtPosition(LastForce, point);
        }
    }
}
