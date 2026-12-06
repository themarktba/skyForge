using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Networking
{
    /// <summary>
    /// Makes the host's vehicle look smooth on a guest's screen.
    ///
    /// Positions arrive about 25 times a second, a little irregularly. Instead of jumping to each one,
    /// the guest shows the vehicle a short moment in the past (<see cref="Delay"/>) and blends between the
    /// two positions around that moment. That small delay hides late or lost messages.
    /// Pure C#, so it can be tested on its own.
    /// </summary>
    public sealed class PoseInterpolator
    {
        /// <summary>How far behind the newest message the guest shows things (seconds).</summary>
        public float Delay = 0.1f;
        /// <summary>If the guest's clock drifts further than this from the host's, it jumps instead of easing.</summary>
        public float SnapDistance = 0.5f;

        private sealed class Frame
        {
            public int Tick;
            public float Time;
            public BodyPose[] Poses;
        }

        private readonly List<Frame> frames = new List<Frame>(); // oldest first
        private int bodyCount;
        private float latestTime = float.MinValue;
        private bool started;

        /// <summary>The host-clock moment currently shown.</summary>
        public float RenderTime { get; private set; }
        public bool HasData => frames.Count > 0;
        public int BodyCount => bodyCount;

        public void Clear()
        {
            frames.Clear();
            started = false;
            bodyCount = 0;
            latestTime = float.MinValue;
        }

        /// <summary>Adds (part of) one host message. Bodies a message doesn't mention keep their last position.</summary>
        public void Add(int tick, float time, int firstBody, IReadOnlyList<BodyPose> poses, int totalBodies)
        {
            if (totalBodies != bodyCount)
            {
                // A different vehicle: start over.
                Clear();
                bodyCount = totalBodies;
            }
            if (frames.Count > 0 && tick < frames[0].Tick) return; // too old to matter

            Frame frame = frames.Find(f => f.Tick == tick);
            if (frame == null)
            {
                frame = new Frame { Tick = tick, Time = time, Poses = new BodyPose[totalBodies] };
                // Start from the closest earlier frame, so a lost chunk doesn't leave bodies at the origin.
                Frame earlier = null;
                foreach (Frame f in frames) if (f.Tick < tick) earlier = f;
                for (int i = 0; i < totalBodies; i++)
                    frame.Poses[i] = earlier != null ? earlier.Poses[i] : poses.Count > 0 ? poses[0] : new BodyPose(Vector3.zero, Quaternion.identity);

                int index = frames.Count;
                while (index > 0 && frames[index - 1].Tick > tick) index--;
                frames.Insert(index, frame);
            }
            for (int i = 0; i < poses.Count && firstBody + i < totalBodies; i++) frame.Poses[firstBody + i] = poses[i];
            latestTime = Mathf.Max(latestTime, time);
        }

        /// <summary>
        /// Moves the guest's clock on and fills in where every body should be drawn now, and how fast it moves.
        /// Returns false while there is nothing to show yet.
        /// </summary>
        public bool Sample(float deltaTime, BodyPose[] poses, Vector3[] velocities, Vector3[] angularVelocities)
        {
            if (frames.Count == 0) return false;

            float target = latestTime - Delay;
            if (!started || Mathf.Abs(RenderTime + deltaTime - target) > SnapDistance)
            {
                RenderTime = target;
                started = true;
            }
            else
            {
                // Move with real time, and ease gently towards the target so we don't drift.
                RenderTime += deltaTime;
                RenderTime += (target - RenderTime) * Mathf.Clamp01(deltaTime * 2f);
            }

            // The newest frame at or before RenderTime, and the one after it (if there is one).
            int index = 0;
            for (int i = 0; i < frames.Count; i++) if (frames[i].Time <= RenderTime) index = i;
            Frame a = frames[index];
            Frame b = index + 1 < frames.Count && frames[index].Time <= RenderTime ? frames[index + 1] : a;
            float span = b.Time - a.Time;
            float t = span > 0.0001f ? Mathf.Clamp01((RenderTime - a.Time) / span) : 1f;
            // Speed: from the same two frames, or (past the newest one) from the last two we have.
            Frame speedFrom = a, speedTo = b;
            if (b == a && index > 0) speedFrom = frames[index - 1];
            float speedSpan = speedTo.Time - speedFrom.Time;

            int count = Mathf.Min(bodyCount, poses.Length);
            for (int i = 0; i < count; i++)
            {
                BodyPose from = a.Poses[i], to = b.Poses[i];
                poses[i] = new BodyPose(Vector3.Lerp(from.Position, to.Position, t), Quaternion.Slerp(from.Rotation, to.Rotation, t));
                if (speedSpan > 0.0001f)
                {
                    BodyPose s0 = speedFrom.Poses[i], s1 = speedTo.Poses[i];
                    velocities[i] = (s1.Position - s0.Position) / speedSpan;
                    (s1.Rotation * Quaternion.Inverse(s0.Rotation)).ToAngleAxis(out float angle, out Vector3 axis);
                    if (angle > 180f) angle -= 360f;
                    angularVelocities[i] = float.IsInfinity(axis.x) || float.IsNaN(axis.x) ? Vector3.zero : axis * (angle * Mathf.Deg2Rad / speedSpan);
                }
                else
                {
                    velocities[i] = Vector3.zero;
                    angularVelocities[i] = Vector3.zero;
                }
            }

            // Forget frames we've passed (keep the one just before RenderTime for blending).
            while (frames.Count > 2 && frames[1].Time <= RenderTime) frames.RemoveAt(0);
            return true;
        }
    }
}
