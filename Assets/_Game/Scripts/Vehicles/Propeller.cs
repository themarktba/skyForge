using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Spinning blades that push towards the part's local +Z (it pulls the vehicle the way its nose points).
    /// Hold the forward key for full thrust, the reverse key for half thrust backwards.
    /// Thrust fades as the vehicle approaches the propeller's top speed.
    ///
    /// The water propeller uses this too (<see cref="InitWater"/>): it only pushes while it is under water,
    /// and A / D swing its push left / right (like an outboard motor) so a boat can steer without a rudder.
    /// Put it at the back: A swings the push so the back goes right and the nose turns left.
    /// </summary>
    public class Propeller : MonoBehaviour
    {
        private const float AirTopSpeed = 45f;   // m/s (about 160 km/h)
        private const float WaterTopSpeed = 14f; // m/s (about 50 km/h)

        /// <summary>-1..1 from the keys (set by the Machine).</summary>
        public float Input { get; set; }
        /// <summary>-1..1 from A / D (set by the Machine). Only a water propeller with a steer angle uses it.</summary>
        public float Steer { get; set; }
        public bool WaterOnly => waterOnly;

        private Rigidbody body;
        private float power;
        private Transform blades;
        private float bladeSpeed; // degrees per second, eases up and down
        private bool waterOnly;
        private float steerAngle; // degrees the push swings at full A / D (0 = doesn't steer)

        public void Init(Rigidbody vehicleBody, float powerNewtons)
        {
            body = vehicleBody;
            power = powerNewtons;
            blades = transform.Find("Blades");
        }

        /// <summary>Sets it up as a water propeller: pushes only under water, and swings up to <paramref name="steerDegrees"/> with A / D.</summary>
        public void InitWater(Rigidbody vehicleBody, float powerNewtons, float steerDegrees)
        {
            Init(vehicleBody, powerNewtons);
            waterOnly = true;
            steerAngle = steerDegrees;
        }

        /// <summary>True while the propeller's middle is under the water surface.</summary>
        public bool IsUnderWater => WaterVolume.TryGetSurface(transform.position, out float surface) && transform.position.y < surface;

        private void FixedUpdate()
        {
            if (body == null || Mathf.Approximately(Input, 0f)) return;
            if (waterOnly && !IsUnderWater) return; // just spins in the air

            // A (steer -1) swings the push to the right: pushes the back right, so the nose turns left.
            Vector3 forward = Quaternion.AngleAxis(-Steer * steerAngle, transform.up) * transform.forward;
            float axialSpeed = Vector3.Dot(body.GetPointVelocity(transform.position), forward);
            float thrust = Aero.PropellerThrust(power, Input, axialSpeed, waterOnly ? WaterTopSpeed : AirTopSpeed);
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
