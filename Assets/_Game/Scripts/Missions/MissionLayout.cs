using System.Collections.Generic;
using UnityEngine;

namespace SkyForge.Missions
{
    /// <summary>
    /// A mission's course as plain data, plus its rules (when you win, when you fail).
    /// Each kind of mission has its own layout: <see cref="ObstacleCourseLayout"/> (car),
    /// <see cref="GateCourseLayout"/> (plane rings, boat buoys).
    /// <see cref="Build"/> makes the course in the world; <see cref="MissionRunner"/> calls
    /// <see cref="Check"/> every physics step while the mission runs.
    /// </summary>
    public abstract class MissionLayout
    {
        /// <summary>Where the build is put at the start: the seat goes above this point, the build's floor at its height.</summary>
        public abstract Vector3 StartWorld { get; }

        /// <summary>Seconds you have (0 = no limit).</summary>
        public virtual float TimeLimit => 0f;

        /// <summary>Makes the course's objects under <paramref name="parent"/>.</summary>
        public abstract MissionCourse Build(Transform parent, CourseLook look);

        /// <summary>One physics step of the rules: still going, won or failed (and why).</summary>
        public abstract Verdict Check(MissionRun run, VehicleSnapshot vehicle, float dt);

        /// <summary>A short progress line for the mission bar, e.g. "Ring 3 of 8" ("" = nothing to show).</summary>
        public virtual string Status(MissionRun run) => "";
    }

    /// <summary>What the rules decided this step.</summary>
    public readonly struct Verdict
    {
        public enum Outcome { Going, Won, Failed }

        public readonly Outcome Result;
        /// <summary>Why it failed (shown in the result window).</summary>
        public readonly string Reason;

        private Verdict(Outcome result, string reason) { Result = result; Reason = reason; }

        public static Verdict Going => new Verdict(Outcome.Going, "");
        public static Verdict Won => new Verdict(Outcome.Won, "");
        public static Verdict Failed(string reason) => new Verdict(Outcome.Failed, reason);
    }

    /// <summary>What a mission remembers during one try (reset on Retry).</summary>
    public sealed class MissionRun
    {
        /// <summary>Seconds since the start.</summary>
        public float Time;
        /// <summary>Gate missions: the gate to go through next (0 = the first). Equal to the gate count = all done.</summary>
        public int NextGate;
        /// <summary>Boat missions: how long the seat has been under water, in seconds.</summary>
        public float UnderWater;
        /// <summary>The seat's position last step (to see it cross a gate), once there is one.</summary>
        public Vector3 PreviousSeat;
        public bool HasPreviousSeat;
        /// <summary>Course missions: how long the seat has stayed (nearly) still at a gap, and where.</summary>
        public float StuckTime;
        public Vector3 StuckAt;
    }

    /// <summary>Where the vehicle is this step, in the world. Filled in by <see cref="MissionRunner"/>.</summary>
    public sealed class VehicleSnapshot
    {
        /// <summary>The driving seat's position.</summary>
        public Vector3 Seat;
        /// <summary>The vehicle as balls (each wheel, and each part's collider): used to see what it touches.</summary>
        public readonly List<(Vector3 centre, float radius)> Balls = new List<(Vector3, float)>();
        /// <summary>Every part's collider as a world box (corners included, unlike <see cref="Balls"/>).</summary>
        public readonly List<Bounds> Boxes = new List<Bounds>();
        /// <summary>The lowest point of any part or wheel (world height).</summary>
        public float Lowest = float.MaxValue;
    }

    /// <summary>The materials courses use (any may be null: a plain colour is made instead).</summary>
    public struct CourseLook
    {
        public Material Road, Wall, Spike, Finish;
    }

    /// <summary>
    /// The course's objects in the world (a road, rings, buoys...). Removed again when the mission ends.
    /// </summary>
    public abstract class MissionCourse : MonoBehaviour
    {
        public MissionLayout Layout { get; protected set; }

        /// <summary>Called every step so the course can show progress (e.g. light up the next ring).</summary>
        public virtual void ShowProgress(MissionRun run) { }

        protected GameObject Box(string name, Material material, Vector3 position, Vector3 size, bool solid = true)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(transform, false);
            box.transform.position = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) Destroy(box.GetComponent<Collider>());
            return box;
        }

        /// <summary>A plain coloured material, for when the course wasn't given one.</summary>
        protected static Material Plain(Color color)
        {
            return new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        }

        protected static Material OrPlain(Material material, Color color) => material != null ? material : Plain(color);
    }
}
