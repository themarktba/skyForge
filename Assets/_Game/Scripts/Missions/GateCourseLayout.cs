using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Missions
{
    /// <summary>
    /// A course of gates you go through in order: rings in the sky (plane) or pairs of buoys on the
    /// lake (boat). Going through the last gate wins. All positions are world positions.
    ///
    /// The rules:
    ///   Air:   touching the ground anywhere but the runway = crashed; there is a time limit.
    ///   Water: touching a buoy, sinking (seat under water for <see cref="SinkSeconds"/>) or leaving the lake = fail.
    /// Missing a gate is not a fail: turn round and go through it.
    /// </summary>
    public sealed class GateCourseLayout : MissionLayout
    {
        public enum Kind { Air, Water }

        /// <summary>
        /// One gate. You go through it along <see cref="Forward"/> (flat). Round gates are rings of
        /// <see cref="HalfWidth"/> radius; square ones are HalfWidth either side and HalfHeight up and down.
        /// </summary>
        public readonly struct Gate
        {
            public readonly Vector3 Centre, Forward;
            public readonly float HalfWidth, HalfHeight;
            public readonly bool Round;

            public Gate(Vector3 centre, Vector3 forward, float halfWidth, float halfHeight, bool round)
            {
                Centre = centre;
                Forward = new Vector3(forward.x, 0f, forward.z).normalized;
                HalfWidth = halfWidth;
                HalfHeight = halfHeight;
                Round = round;
            }

            /// <summary>Sideways along the gate (to the right when going through it).</summary>
            public Vector3 Right => Vector3.Cross(Vector3.up, Forward).normalized;
        }

        /// <summary>Ring size: 20 m across (big: planes are hard to aim).</summary>
        public const float RingRadius = 10f;
        /// <summary>Buoy gates: 14 m between the buoys' middles.</summary>
        public const float BuoyGateHalfWidth = 7f;
        public const float BuoyRadius = 0.5f;
        /// <summary>How far a buoy reaches above and below the water.</summary>
        public const float BuoyAbove = 1.2f, BuoyBelow = 1f;
        /// <summary>Lower than this above the ground counts as touching it (metres).</summary>
        public const float GroundTouch = 0.3f;
        /// <summary>Seat under water for this long = sunk.</summary>
        public const float SinkSeconds = 5f;
        /// <summary>Seat this far above the water = out of it (e.g. up the ramp).</summary>
        public const float OutOfWaterHeight = 3f;

        public Kind Type;
        public Vector3 Start;
        public readonly List<Gate> Gates = new List<Gate>();
        public float Limit;

        /// <summary>Air: the runway (X/Z) where touching the ground is fine.</summary>
        public Rect Runway;
        /// <summary>Water: the lake (X/Z) and its surface height.</summary>
        public Rect Lake;
        public float WaterSurface;
        /// <summary>Water: where each buoy stands (on the water surface).</summary>
        public readonly List<Vector3> Buoys = new List<Vector3>();
        /// <summary>Water: the dock you start next to (X/Z), built against the lake's south wall.</summary>
        public Rect Dock;

        public override Vector3 StartWorld => Start;
        public override float TimeLimit => Limit;

        /// <summary>
        /// Mission 2: a runway west of the build zone, then 8 rings northwards in a gentle S-curve
        /// (bending right, then left) that also goes gently up and down. 4 minutes.
        /// Planes turn slowly, so each ring is only 7° round from the one before, 75 m on.
        /// </summary>
        public static GateCourseLayout HoopRun()
        {
            var layout = new GateCourseLayout
            {
                Type = Kind.Air,
                Runway = new Rect(-212f, -460f, 24f, 260f), // x -212..-188, z -460..-200
                Start = new Vector3(-200f, 0f, -445f),
                Limit = 240f,
            };
            const float spacing = 75f;
            float[] turns = { 0f, 7f, 7f, 7f, -7f, -7f, -7f, -7f };  // degrees, + = right
            float[] heights = { 18f, 20f, 22f, 24f, 22f, 20f, 22f, 24f };
            var centres = new Vector3[turns.Length];
            Vector2 flat = new Vector2(-200f, -90f); // the first ring: straight on from the runway
            float heading = 0f;                      // 0 = north (+Z)
            for (int i = 0; i < turns.Length; i++)
            {
                heading += turns[i];
                if (i > 0) flat += spacing * new Vector2(Mathf.Sin(heading * Mathf.Deg2Rad), Mathf.Cos(heading * Mathf.Deg2Rad));
                centres[i] = new Vector3(flat.x, heights[i], flat.y);
            }
            AddGates(layout, RingRadius, RingRadius, true, centres);
            return layout;
        }

        /// <summary>
        /// Mission 3: start at a dock in the lake's south-west corner, zig-zag north through 5 buoy gates.
        /// The lake and its water height match the test scene (see TestSceneBuilder).
        /// </summary>
        public static GateCourseLayout BuoySlalom()
        {
            const float surface = -0.6f;
            var layout = new GateCourseLayout
            {
                Type = Kind.Water,
                Lake = new Rect(-50f, 70f, 100f, 100f),
                WaterSurface = surface,
                Dock = new Rect(-34f, 70f, 8f, 5f),
                Start = new Vector3(-27f, surface, 80f),
            };
            AddGates(layout, BuoyGateHalfWidth, 3f, false,
                new Vector3(-27f, surface, 98f),
                new Vector3(-23f, surface, 116f),
                new Vector3(-27f, surface, 134f),
                new Vector3(-23f, surface, 152f),
                new Vector3(-25f, surface, 164f));
            foreach (Gate gate in layout.Gates)
            {
                layout.Buoys.Add(gate.Centre - gate.Right * gate.HalfWidth);
                layout.Buoys.Add(gate.Centre + gate.Right * gate.HalfWidth);
            }
            return layout;
        }

        /// <summary>Adds gates at <paramref name="centres"/>; each faces the way from the one before it (the first from the start).</summary>
        private static void AddGates(GateCourseLayout layout, float halfWidth, float halfHeight, bool round, params Vector3[] centres)
        {
            Vector3 previous = layout.Start;
            foreach (Vector3 centre in centres)
            {
                layout.Gates.Add(new Gate(centre, centre - previous, halfWidth, halfHeight, round));
                previous = centre;
            }
        }

        public override MissionCourse Build(Transform parent, CourseLook look) => GateCourse.Create(parent, this, look);

        public override Verdict Check(MissionRun run, VehicleSnapshot vehicle, float dt)
        {
            Vector3 seat = vehicle.Seat;
            if (Limit > 0f && run.Time > Limit) return Verdict.Failed("Out of time.");

            // Through the next gate?
            if (run.HasPreviousSeat && run.NextGate < Gates.Count && CrossesGate(run.PreviousSeat, seat, Gates[run.NextGate]))
            {
                run.NextGate++;
            }
            run.PreviousSeat = seat;
            run.HasPreviousSeat = true;
            if (run.NextGate >= Gates.Count) return Verdict.Won;

            if (Type == Kind.Air)
            {
                if (vehicle.Lowest < GroundTouch && !Runway.Contains(new Vector2(seat.x, seat.z)))
                {
                    return Verdict.Failed("You crashed into the ground.");
                }
                return Verdict.Going;
            }

            foreach (Vector3 buoy in Buoys)
            {
                foreach (var (centre, radius) in vehicle.Balls)
                {
                    if (TouchesBuoy(centre, radius, buoy)) return Verdict.Failed("You hit a buoy.");
                }
                foreach (Bounds box in vehicle.Boxes)
                {
                    if (BoxTouchesBuoy(box, buoy)) return Verdict.Failed("You hit a buoy.");
                }
            }
            if (!Lake.Contains(new Vector2(seat.x, seat.z)) || seat.y > WaterSurface + OutOfWaterHeight)
            {
                return Verdict.Failed("You left the lake.");
            }
            run.UnderWater = seat.y < WaterSurface ? run.UnderWater + dt : 0f;
            if (run.UnderWater >= SinkSeconds) return Verdict.Failed("Your boat sank.");
            return Verdict.Going;
        }

        public override string Status(MissionRun run)
        {
            int shown = Mathf.Min(run.NextGate + 1, Gates.Count);
            string what = Type == Kind.Air ? "Ring" : "Gate";
            return $"{what} {shown} of {Gates.Count}";
        }

        /// <summary>
        /// True if moving from <paramref name="from"/> to <paramref name="to"/> goes through
        /// <paramref name="gate"/> the right way (along its Forward) inside its opening.
        /// </summary>
        public static bool CrossesGate(Vector3 from, Vector3 to, Gate gate)
        {
            float before = Vector3.Dot(from - gate.Centre, gate.Forward);
            float after = Vector3.Dot(to - gate.Centre, gate.Forward);
            if (!(before < 0f && after >= 0f)) return false; // didn't cross its plane forwards

            // Where it crossed the plane, measured from the gate's middle.
            Vector3 crossing = Vector3.Lerp(from, to, before / (before - after)) - gate.Centre;
            float sideways = Vector3.Dot(crossing, gate.Right);
            float up = crossing.y;
            if (gate.Round) return sideways * sideways + up * up <= gate.HalfWidth * gate.HalfWidth;
            return Mathf.Abs(sideways) <= gate.HalfWidth && Mathf.Abs(up) <= gate.HalfHeight;
        }

        /// <summary>True if a part's box (its world bounds, a little generous on a turned part) touches the buoy.</summary>
        public static bool BoxTouchesBuoy(Bounds box, Vector3 buoy)
        {
            if (box.min.y > buoy.y + BuoyAbove || box.max.y < buoy.y - BuoyBelow) return false;
            float dx = Mathf.Max(box.min.x - buoy.x, 0f, buoy.x - box.max.x); // flat distance from the buoy's middle to the box
            float dz = Mathf.Max(box.min.z - buoy.z, 0f, buoy.z - box.max.z);
            return dx * dx + dz * dz < (BuoyRadius + 0.05f) * (BuoyRadius + 0.05f);
        }

        /// <summary>True if a ball touches the buoy standing at <paramref name="buoy"/> (a post, as wide as the buoy).</summary>
        public static bool TouchesBuoy(Vector3 point, float radius, Vector3 buoy)
        {
            if (point.y - radius > buoy.y + BuoyAbove) return false; // above it
            if (point.y + radius < buoy.y - BuoyBelow) return false; // below it
            var flat = new Vector2(point.x - buoy.x, point.z - buoy.z);
            return flat.magnitude < BuoyRadius + radius;
        }
    }
}
