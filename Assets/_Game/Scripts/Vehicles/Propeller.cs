using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Spinning blades that push towards the part's local +Z (it pulls the vehicle the way its nose points).
    /// Hold the forward key for full thrust, the reverse key for half thrust backwards.
    /// Thrust fades as the vehicle approaches the propeller's top speed.
    /// </summary>
    public class Propeller : MonoBehaviour
    {
        private const float TopSpeed = 45f; // m/s (about 160 km/h)

        /// <summary>-1..1 from the keys (set by the Machine).</summary>
        public float Input { get; set; }

        private Rigidbody body;
        private float power;
        private Transform blades;
        private float bladeSpeed; // degrees per second, eases up and down

        public void Init(Rigidbody vehicleBody, float powerNewtons)
        {
            body = vehicleBody;
            power = powerNewtons;
            blades = transform.Find("Blades");
        }

        private void FixedUpdate()
        {
            if (body == null || Mathf.Approximately(Input, 0f)) return;
            Vector3 forward = transform.forward;
            float axialSpeed = Vector3.Dot(body.GetPointVelocity(transform.position), forward);
            float thrust = Aero.PropellerThrust(power, Input, axialSpeed, TopSpeed);
            body.AddForceAtPosition(forward * thrust, transform.position);
        }

        private void Update()
        {
            if (blades == null) return;
            bladeSpeed = Mathf.MoveTowards(bladeSpeed, Input * 1800f, 2400f * Time.deltaTime);
            blades.Rotate(Vector3.forward, bladeSpeed * Time.deltaTime, Space.Self);
        }
    }
}
