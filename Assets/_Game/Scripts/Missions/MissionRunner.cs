using System;
using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Core;
using SkyForge.Parts;
using SkyForge.Vehicles;
using UnityEngine;

namespace SkyForge.Missions
{
    /// <summary>
    /// Runs a mission: builds its course, puts your build at the start and drives it, then asks the
    /// mission's rules (<see cref="MissionLayout.Check"/>) every physics step whether you won (coins, the
    /// first time) or failed. Retry starts it again; Give up (or going back to Build) ends it and removes the course.
    /// Solo only (in co-op, Drive and Build go through the host).
    /// </summary>
    public class MissionRunner : MonoBehaviour
    {
        public enum State { Idle, Running, Won, Failed }

        [SerializeField] private GameModeController modes;
        [Tooltip("Course look (any can be left empty: a plain colour is used).")]
        [SerializeField] private Material roadMaterial;
        [SerializeField] private Material wallMaterial;
        [SerializeField] private Material spikeMaterial;
        [SerializeField] private Material finishMaterial;

        private readonly List<RaycastWheel> wheels = new List<RaycastWheel>();
        private readonly List<Collider> partColliders = new List<Collider>();
        private readonly VehicleSnapshot snapshot = new VehicleSnapshot();
        private MissionCourse course;
        private MissionRun run = new MissionRun();
        private MissionLayout layout; // this try's course (missions with levels have one per level)
        private MissionProgressStore store;
        private bool switchingModes; // true while we start / stop driving ourselves

        public State Current { get; private set; } = State.Idle;
        public MissionDefinition Mission { get; private set; }
        /// <summary>Seconds since the start.</summary>
        public float Time => run.Time;
        /// <summary>Progress for the mission bar, e.g. "Ring 3 of 8" ("" = nothing to show).</summary>
        public string Status => layout != null ? layout.Status(run) : "";
        /// <summary>Missions with levels: the level being tried (1 = the first).</summary>
        public int Level { get; private set; }
        /// <summary>Seconds left, or -1 if the mission has no time limit.</summary>
        public float TimeLeft => layout != null && layout.TimeLimit > 0f ? Mathf.Max(0f, layout.TimeLimit - run.Time) : -1f;
        /// <summary>Why it failed, for the result window.</summary>
        public string FailReason { get; private set; } = "";
        /// <summary>Coins paid for the last win (0 if the mission was already done).</summary>
        public int LastReward { get; private set; }
        public MissionProgress Progress { get; private set; }

        /// <summary>Raised when the state changes (started, won, failed, ended).</summary>
        public event Action Changed;

        private void Awake()
        {
            store = new MissionProgressStore(MissionProgressStore.DefaultPath);
            Progress = store.Load();
        }

        private void OnEnable()
        {
            if (modes != null) modes.ModeChanged += OnModeChanged;
        }

        private void OnDisable()
        {
            if (modes != null) modes.ModeChanged -= OnModeChanged;
        }

        /// <summary>
        /// Starts <paramref name="mission"/> with the current build. Returns an error message for the player,
        /// or null if it started.
        /// </summary>
        public string Begin(MissionDefinition mission)
        {
            if (modes.IsCoop) return "Missions are for playing alone: leave the co-op game first.";
            if (modes.Model.Count == 0) return "Build something first.";
            if (!TryFindSeat(modes.Model, out Vector3 seatPosition)) return "Your build needs a Seat to drive.";
            string banned = BannedPartNames(mission, modes.Model);
            if (banned != null) return $"No flying parts in this mission: take off the {banned}.";

            ClearCourse();
            Mission = mission;
            Level = Progress.Level(mission.Id) + 1; // after a win this is the next, harder level
            layout = mission.CourseFor(Level);
            course = layout.Build(transform, new CourseLook
            {
                Road = roadMaterial, Wall = wallMaterial, Spike = spikeMaterial, Finish = finishMaterial,
            });

            // Move the build so its seat lands on the start mark (its ground level = the start's height).
            Vector3 start = layout.StartWorld;
            Vector3 offset = new Vector3(start.x - seatPosition.x, start.y, start.z - seatPosition.z);
            switchingModes = true;
            bool started = modes.EnterDriveAt(offset);
            switchingModes = false;
            if (!started)
            {
                ClearCourse();
                return "Couldn't start driving.";
            }

            CollectVehicleParts();
            run = new MissionRun();
            FailReason = "";
            LastReward = 0;
            SetState(State.Running);
            return null;
        }

        /// <summary>Same mission again, from the start.</summary>
        public void Retry()
        {
            MissionDefinition mission = Mission;
            if (mission == null) return;
            string error = Begin(mission);
            if (error != null) End();
        }

        /// <summary>Stops the mission and goes back to Build mode.</summary>
        public void End()
        {
            if (Current == State.Idle) return;
            ClearCourse();
            Mission = null;
            layout = null;
            SetState(State.Idle);
            if (modes.Mode == GameMode.Drive)
            {
                switchingModes = true;
                modes.EnterBuild();
                switchingModes = false;
            }
        }

        private void FixedUpdate()
        {
            if (Current != State.Running) return;
            float dt = UnityEngine.Time.fixedDeltaTime;
            run.Time += dt;

            Machine driven = modes.Driven;
            if (driven == null || driven.Seat == null)
            {
                Fail("You left the driver's seat.");
                return;
            }
            TakeSnapshot(driven.Seat.position);
            Verdict verdict = layout.Check(run, snapshot, dt);
            if (course != null) course.ShowProgress(run);

            if (verdict.Result == Verdict.Outcome.Failed)
            {
                Fail(verdict.Reason);
            }
            else if (verdict.Result == Verdict.Outcome.Won)
            {
                LastReward = Mission.HasLevels ? Progress.RecordLevel(Mission, Level, run.Time) : Progress.RecordWin(Mission, run.Time);
                store.Save(Progress);
                SetState(State.Won);
            }
        }

        /// <summary>
        /// Where the vehicle is this step: the seat, every wheel and part as a ball (a part counts as a ball
        /// half its smallest side, so a long plank doesn't become a huge ball), and its lowest point.
        /// </summary>
        private void TakeSnapshot(Vector3 seat)
        {
            snapshot.Seat = seat;
            snapshot.Balls.Clear();
            snapshot.Boxes.Clear();
            snapshot.Lowest = float.MaxValue;
            foreach (RaycastWheel wheel in wheels)
            {
                if (wheel == null) continue;
                Vector3 centre = wheel.transform.position;
                snapshot.Balls.Add((centre, RaycastWheel.Radius));
                snapshot.Lowest = Mathf.Min(snapshot.Lowest, centre.y - RaycastWheel.Radius);
            }
            foreach (Collider part in partColliders)
            {
                if (part == null) continue;
                Bounds bounds = part.bounds;
                float radius = Mathf.Min(bounds.extents.x, bounds.extents.y, bounds.extents.z);
                snapshot.Balls.Add((bounds.center, radius));
                snapshot.Boxes.Add(bounds);
                snapshot.Lowest = Mathf.Min(snapshot.Lowest, bounds.min.y);
            }
        }

        private void Fail(string reason)
        {
            FailReason = reason;
            StopVehicles();
            SetState(State.Failed);
        }

        /// <summary>
        /// After a fail you can't drive on: the controls are cut and every body is frozen where it is.
        /// Retry builds a fresh car at the start; Back to build removes it.
        /// </summary>
        private void StopVehicles()
        {
            foreach (Machine machine in modes.Spawner.Machines)
            {
                if (machine == null) continue;
                machine.InputMode = Machine.InputSource.None;
                foreach (VehicleController body in machine.Bodies)
                {
                    if (body == null || body.Body == null) continue;
                    body.Body.linearVelocity = Vector3.zero;
                    body.Body.angularVelocity = Vector3.zero;
                    body.Body.isKinematic = true;
                }
            }
        }

        /// <summary>Going back to Build some other way (Enter, the Build button) ends the mission too.</summary>
        private void OnModeChanged(GameMode mode)
        {
            if (switchingModes || mode != GameMode.Build || Current == State.Idle) return;
            ClearCourse();
            Mission = null;
            layout = null;
            SetState(State.Idle);
        }

        private void CollectVehicleParts()
        {
            wheels.Clear();
            partColliders.Clear();
            foreach (VehicleController body in modes.Spawner.Bodies)
            {
                if (body == null) continue;
                wheels.AddRange(body.GetComponentsInChildren<RaycastWheel>());
                partColliders.AddRange(body.GetComponentsInChildren<Collider>());
            }
        }

        /// <summary>The names of the parts in the build that the mission bans (e.g. "Propeller, Wing"), or null if none.</summary>
        private static string BannedPartNames(MissionDefinition mission, BuildModel model)
        {
            var names = new SortedSet<string>();
            foreach (PlacedPart part in model.Parts)
            {
                if (model.Catalog.TryGet(part.PartId, out PartDefinition definition) && mission.Bans(definition.Function))
                    names.Add(definition.DisplayName);
            }
            return names.Count > 0 ? string.Join(", ", names) : null;
        }

        /// <summary>The driving seat's position as built: the first seat (lowest id), like Drive mode picks.</summary>
        private static bool TryFindSeat(BuildModel model, out Vector3 position)
        {
            position = Vector3.zero;
            int bestId = int.MaxValue;
            foreach (PlacedPart part in model.Parts)
            {
                if (!model.Catalog.TryGet(part.PartId, out PartDefinition definition) || definition.Function != PartFunction.Seat) continue;
                if (part.Id >= bestId) continue;
                bestId = part.Id;
                position = BuildGrid.CellToWorld(part.Cell);
            }
            return bestId != int.MaxValue;
        }

        private void ClearCourse()
        {
            if (course != null) Destroy(course.gameObject);
            course = null;
            wheels.Clear();
            partColliders.Clear();
        }

        private void SetState(State state)
        {
            Current = state;
            Changed?.Invoke();
        }
    }
}
