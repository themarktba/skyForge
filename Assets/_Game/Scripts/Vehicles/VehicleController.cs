using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Sits on each spawned rigid body (next to its Rigidbody) and runs that body's wheels.
    /// It doesn't read any keys itself: the <see cref="Machine"/> the body belongs to passes in
    /// throttle / steering / brake (or nothing, for a machine without a seat).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        // Tuning. Kept here (not per part) until wheels get their own settings.
        private const float DriveAcceleration = 9f; // m/s² at full throttle, from standstill
        // Engine push fades to zero at this speed. With rolling resistance, a plain car tops out near 60 km/h.
        private const float TopSpeed = 28f;         // m/s
        private const float MaxSteer = 32f;         // degrees at low speed...
        private const float HighSpeedSteer = 10f;   // ...narrowing to this at top speed
        private const float SteerSpeed = 160f;      // degrees per second the wheels turn

        private readonly List<RaycastWheel> wheels = new List<RaycastWheel>();
        private Rigidbody body;
        private Vector3 forwardLocal = Vector3.forward;
        private float throttle, steerInput, steer, brake;

        // Co-op guests: the host runs the physics and sends where this body is (see SetRemotePose).
        private Vector3 remoteVelocity, remoteAngularVelocity;

        public Rigidbody Body => body;
        /// <summary>True on a co-op guest: this body is placed by the host's messages, not by physics.</summary>
        public bool IsRemote { get; private set; }
        public IReadOnlyList<RaycastWheel> Wheels => wheels;

        /// <summary>The machine's forward direction, in world space.</summary>
        public Vector3 Forward => transform.TransformDirection(forwardLocal);

        /// <summary>Speed along the forward direction, in m/s (negative when reversing).</summary>
        public float ForwardSpeed => body != null ? Vector3.Dot(Velocity, Forward) : 0f;

        /// <summary>How fast the body moves (from physics, or from the host's messages on a guest).</summary>
        public Vector3 Velocity => IsRemote ? remoteVelocity : body.linearVelocity;

        /// <summary>How fast a point of the body moves (wheels use it for spinning and grip).</summary>
        public Vector3 PointVelocity(Vector3 worldPoint)
        {
            if (!IsRemote) return body.GetPointVelocity(worldPoint);
            return remoteVelocity + Vector3.Cross(remoteAngularVelocity, worldPoint - body.worldCenterOfMass);
        }

        /// <summary>Stops physics moving this body: from now on it goes where <see cref="SetRemotePose"/> says.</summary>
        public void MakeRemote()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            IsRemote = true;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.None; // we smooth it ourselves
        }

        /// <summary>Puts a remote body where the host says it is, moving at the given speed.</summary>
        public void SetRemotePose(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 angularVelocity)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            remoteVelocity = velocity;
            remoteAngularVelocity = angularVelocity;
        }

        /// <param name="forwardWorld">Which way is "forward" for the whole machine (the seat's facing).</param>
        /// <param name="centreWorld">The machine's balance point: wheels in front of it steer.</param>
        /// <param name="wheelMassShare">How much mass each wheel of the machine carries.</param>
        public void Init(Vector3 forwardWorld, Vector3 centreWorld, float wheelMassShare)
        {
            body = GetComponent<Rigidbody>();
            forwardLocal = transform.InverseTransformDirection(forwardWorld);
            forwardLocal.y = 0f;
            if (forwardLocal.sqrMagnitude < 0.01f) forwardLocal = Vector3.forward; // seat built facing up/down
            forwardLocal.Normalize();

            Vector3 centreLocal = transform.InverseTransformPoint(centreWorld);
            GetComponentsInChildren(wheels);
            foreach (RaycastWheel wheel in wheels) wheel.Init(this, wheelMassShare, DriveAcceleration, forwardLocal, centreLocal);
        }

        /// <summary>Called by the Machine every frame. throttle/steer -1..1, brake 0..1.</summary>
        public void SetDriveInput(float newThrottle, float newSteer, float newBrake)
        {
            throttle = newThrottle;
            steerInput = newSteer;
            brake = newBrake;
        }

        private void FixedUpdate()
        {
            if (body == null || wheels.Count == 0) return;
            float dt = Time.fixedDeltaTime;
            float speed = ForwardSpeed;
            float speedFraction = Mathf.Clamp01(Mathf.Abs(speed) / TopSpeed);

            // Pressing against the direction you're moving brakes first; once (almost) stopped, it reverses.
            float drive = throttle;
            float wheelBrake = brake;
            bool pressingAgainstMotion = Mathf.Abs(speed) > 1f && Mathf.Sign(throttle) != Mathf.Sign(speed) && Mathf.Abs(throttle) > 0.1f;
            if (pressingAgainstMotion)
            {
                drive = 0f;
                wheelBrake = Mathf.Max(wheelBrake, Mathf.Abs(throttle));
            }

            // Less push near top speed, so the car settles at it instead of speeding up forever.
            if (Mathf.Sign(drive) == Mathf.Sign(speed)) drive *= 1f - speedFraction;
            if (speed < 0f && drive < 0f) drive *= 0.6f; // reversing is slower

            // Steering eases towards the input, and gets gentler at speed so the car stays stable.
            float maxSteer = Mathf.Lerp(MaxSteer, HighSpeedSteer, speedFraction);
            steer = Mathf.MoveTowards(steer, steerInput * maxSteer, SteerSpeed * dt);

            // Front wheels steer. Rear wheels only steer (the other way, like a forklift) when there are
            // no front wheels at all. Switching steering off on a wheel (Configure tool) keeps it straight.
            bool anyFrontWheels = false;
            foreach (RaycastWheel wheel in wheels) anyFrontWheels |= wheel.ForwardOffset > 0.25f;

            foreach (RaycastWheel wheel in wheels)
            {
                float steerFactor = 0f;
                if (wheel.SteeringEnabled)
                {
                    steerFactor = anyFrontWheels
                        ? (wheel.ForwardOffset > 0.25f ? 1f : 0f)
                        : (wheel.ForwardOffset < -0.25f ? -1f : 0f);
                    if (wheel.ReverseSteering) steerFactor = -steerFactor;
                }

                wheel.Throttle = drive;
                wheel.Brake = wheelBrake;
                wheel.SteerAngle = steer * steerFactor;
                wheel.Simulate(dt);
            }
        }
    }
}
