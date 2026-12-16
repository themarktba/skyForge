using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Missions
{
    /// <summary>
    /// Where everything on an obstacle course is, as plain data (no GameObjects), plus the rules:
    /// touching a spike, falling off and crossing the finish.
    ///
    /// Positions are "course space": metres from the middle of the start line, on top of the deck
    /// (y = 0 is the road). The course runs towards +Z, the way a seat faces when it is built unturned.
    /// <see cref="ObstacleCourse"/> builds it in the world at <see cref="Origin"/>.
    /// </summary>
    public sealed class ObstacleCourseLayout : MissionLayout
    {
        /// <summary>A straight piece of road: from <see cref="StartZ"/> to <see cref="EndZ"/>, full width.</summary>
        public readonly struct Deck
        {
            public readonly float StartZ, EndZ;
            /// <summary>How much lower this piece's top is than the normal road (0 = level).</summary>
            public readonly float Drop;
            public Deck(float startZ, float endZ, float drop = 0f) { StartZ = startZ; EndZ = endZ; Drop = drop; }
        }

        /// <summary>A ramp: rises from 0 to <see cref="Height"/> between StartZ and EndZ.</summary>
        public readonly struct Ramp
        {
            public readonly float StartZ, EndZ, Height, Width;
            public Ramp(float startZ, float endZ, float height, float width) { StartZ = startZ; EndZ = endZ; Height = height; Width = width; }
        }

        /// <summary>Spike size: a pointed metal cone this wide at the bottom and this tall.</summary>
        public const float SpikeWidth = 0.8f;
        public const float SpikeHeight = 1f;
        /// <summary>The seat this far below the road = fell off (into the gap or over the side).</summary>
        public const float FallDepth = 2.5f;

        /// <summary>Where course space (0,0,0) is in the world.</summary>
        public Vector3 Origin;
        /// <summary>How high the road is above the ground: the gap drops this far.</summary>
        public float DeckHeight = 3f;
        public float Width = 8f;
        /// <summary>Where the seat is put at the start (course space).</summary>
        public Vector3 Start = new Vector3(0f, 0f, -4f);
        /// <summary>Crossing this Z (with the seat on the road) wins.</summary>
        public float FinishZ;
        public readonly List<Deck> Decks = new List<Deck>();
        public readonly List<Ramp> Ramps = new List<Ramp>();
        /// <summary>Spike positions: the middle of each spike's base, on the road.</summary>
        public readonly List<Vector3> Spikes = new List<Vector3>();

        /// <summary>
        /// Mission 1: three rows of spikes to steer around (gap right, gap left, gap in the middle),
        /// then a ramp and a 4 m gap, then the finish.
        /// East of the build zone (the lake is to the north), so it doesn't get in the way of normal driving.
        /// </summary>
        public static ObstacleCourseLayout FirstCourse()
        {
            var layout = new ObstacleCourseLayout { Origin = new Vector3(70f, 0f, -20f), FinishZ = 105f };
            layout.Decks.Add(new Deck(-10f, 68f));
            layout.Decks.Add(new Deck(72f, 135f));            // the 4 m gap is between 68 and 72; room to stop after the finish
            layout.Ramps.Add(new Ramp(56f, 68f, 1.2f, 6f));    // a gentle ramp right up to the edge

            // Row 1: spikes on the left, way through on the right.
            foreach (float x in new[] { -3.5f, -2.6f, -1.7f, -0.8f }) layout.Spikes.Add(new Vector3(x, 0f, 15f));
            // Row 2: spikes on the right, way through on the left.
            foreach (float x in new[] { 0.8f, 1.7f, 2.6f, 3.5f }) layout.Spikes.Add(new Vector3(x, 0f, 27f));
            // Row 3: spikes at both sides, way through in the middle.
            foreach (float x in new[] { -3.5f, -2.6f, 2.6f, 3.5f }) layout.Spikes.Add(new Vector3(x, 0f, 39f));
            return layout;
        }

        /// <summary>Shown in the mission bar (e.g. "Level 2 · 7 m gap").</summary>
        public string StatusText = "";

        /// <summary>Gap Jump: level 1 is a 4 m gap, and each level is 3 m wider.</summary>
        public static float GapForLevel(int level) => 4f + 3f * (Mathf.Max(1, level) - 1);

        /// <summary>
        /// The Gap Jump course: a long flat run-up on a tall road (6 m, so falling in is clear), a gap of
        /// <paramref name="gap"/> metres, then the landing road with the finish 20 m on. No ramp: speed is everything.
        /// The landing road is 1.5 m lower: a car leaving a flat edge drops nose-first, and would otherwise
        /// hit the landing road's side instead of its top.
        /// East of the obstacle course.
        /// </summary>
        public static ObstacleCourseLayout GapJump(float gap, int level)
        {
            const float edge = 60f; // where the run-up road ends
            var layout = new ObstacleCourseLayout
            {
                Origin = new Vector3(110f, 0f, -40f),
                DeckHeight = 6f,
                Width = 10f,
                FinishZ = edge + gap + 20f,
                StatusText = $"Level {level} · {gap:0} m gap",
            };
            layout.Decks.Add(new Deck(-10f, edge));
            layout.Decks.Add(new Deck(edge + gap, edge + gap + 60f, drop: 1.5f));
            return layout;
        }

        public override string Status(MissionRun run) => StatusText;

        /// <summary>How much lower the road is at <paramref name="z"/> (0 off the road pieces or where it is level).</summary>
        public float DropAt(float z)
        {
            foreach (Deck deck in Decks)
                if (z >= deck.StartZ && z <= deck.EndZ) return deck.Drop;
            return 0f;
        }

        public override Vector3 StartWorld => ToWorld(Start);

        public override MissionCourse Build(Transform parent, CourseLook look) => ObstacleCourse.Create(parent, this, look);

        /// <summary>The rules: touch a spike or fall = fail; past the finish line = win.</summary>
        public override Verdict Check(MissionRun run, VehicleSnapshot vehicle, float dt)
        {
            foreach (var (centre, radius) in vehicle.Balls)
            {
                Vector3 point = ToCourse(centre);
                foreach (Vector3 spike in Spikes)
                {
                    if (TouchesSpike(point, radius, spike)) return Verdict.Failed("Ouch! You touched a spike.");
                }
            }
            Vector3 seat = ToCourse(vehicle.Seat);
            if (HasFallen(seat) || IsBelowRoad(seat)) return Verdict.Failed("You fell off the course.");

            // Hanging into a gap with the wheels in the air (or caught on a step), the car can't drive out:
            // if it sits still at a gap for a few seconds, that's a fail too.
            if (IsAtGap(seat) && Vector3.Distance(seat, run.StuckAt) < StuckMove)
            {
                run.StuckTime += dt;
                if (run.StuckTime >= StuckSeconds) return Verdict.Failed("You got stuck in the gap.");
            }
            else
            {
                run.StuckTime = 0f;
                run.StuckAt = seat;
            }
            if (IsPastFinish(seat)) return Verdict.Won;
            return Verdict.Going;
        }

        /// <summary>Sitting still (moving less than this) at a gap for <see cref="StuckSeconds"/> = stuck.</summary>
        public const float StuckMove = 0.5f;
        public const float StuckSeconds = 3f;

        /// <summary>True if the seat is over a gap between two road pieces, or within 4 m of one.</summary>
        public bool IsAtGap(Vector3 seatCoursePoint)
        {
            for (int i = 1; i < Decks.Count; i++)
            {
                float from = Decks[i - 1].EndZ, to = Decks[i].StartZ;
                if (to > from && seatCoursePoint.z > from - 4f && seatCoursePoint.z < to + 4f) return true;
            }
            return false;
        }

        /// <summary>
        /// True if the seat is more than half a metre below the road under it (over a gap: below the normal road level).
        /// A seat always sits above the road, so this means the car dropped into a gap and got wedged there
        /// (stuck nose-down between two road pieces, not deep enough for <see cref="HasFallen"/>).
        /// </summary>
        public bool IsBelowRoad(Vector3 seatCoursePoint)
        {
            float top = 0f; // over a gap: the normal road level
            foreach (Deck deck in Decks)
                if (seatCoursePoint.z >= deck.StartZ && seatCoursePoint.z <= deck.EndZ) top = -deck.Drop;
            return seatCoursePoint.y < top - 0.5f;
        }

        public Vector3 ToWorld(Vector3 coursePoint) => Origin + Vector3.up * DeckHeight + coursePoint;
        public Vector3 ToCourse(Vector3 worldPoint) => worldPoint - Origin - Vector3.up * DeckHeight;

        /// <summary>
        /// True if a ball (a wheel, or a corner of a part) at <paramref name="coursePoint"/> with
        /// <paramref name="radius"/> touches the spike standing at <paramref name="spike"/>.
        /// The spike counts as a cylinder as wide as its base: simple, and a little generous.
        /// </summary>
        public static bool TouchesSpike(Vector3 coursePoint, float radius, Vector3 spike)
        {
            float bottom = coursePoint.y - radius;
            if (bottom > spike.y + SpikeHeight) return false; // above its tip
            if (coursePoint.y + radius < spike.y) return false; // below it (under the road)
            var flat = new Vector2(coursePoint.x - spike.x, coursePoint.z - spike.z);
            return flat.magnitude < SpikeWidth * 0.5f + radius;
        }

        /// <summary>True once the seat has dropped well below the road (into the gap, or off the side).</summary>
        public static bool HasFallen(Vector3 seatCoursePoint) => seatCoursePoint.y < -FallDepth;

        /// <summary>True when the seat is past the finish line, on the road.</summary>
        public bool IsPastFinish(Vector3 seatCoursePoint)
        {
            return seatCoursePoint.z > FinishZ && Mathf.Abs(seatCoursePoint.x) < Width * 0.5f + 1f && !HasFallen(seatCoursePoint);
        }
    }
}
