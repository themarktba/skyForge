using System;
using System.Collections.Generic;
using SkyForge.Parts;

namespace SkyForge.Missions
{
    /// <summary>
    /// One mission: a challenge you drive your build through. Completing it the first time pays its
    /// <see cref="Reward"/> in coins. Each mission has a course with its own rules (see <see cref="MissionLayout"/>).
    ///
    /// A mission can also have levels (<see cref="HasLevels"/>): each time you clear one, the next is harder
    /// (e.g. a wider gap) and pays <see cref="RewardFor"/> coins. And it can ban parts (e.g. everything that flies).
    /// </summary>
    public sealed class MissionDefinition
    {
        /// <summary>Saved in the progress file: never change it once a mission is out.</summary>
        public readonly string Id;
        public readonly string Title;
        public readonly string Description;
        public readonly int Reward;
        /// <summary>The course (for a mission with levels: level 1's).</summary>
        public readonly MissionLayout Course;

        private Func<int, MissionLayout> levelCourse; // level (1, 2, ...) -> its course
        private Func<int, string> levelText;          // level -> a short description, e.g. "7 m gap"
        private Func<int, int> levelReward;           // level -> coins for clearing it
        private readonly HashSet<PartFunction> banned = new HashSet<PartFunction>();

        public MissionDefinition(string id, string title, string description, int reward, MissionLayout course)
        {
            Id = id;
            Title = title;
            Description = description;
            Reward = reward;
            Course = course;
        }

        /// <summary>A mission with endless levels: <paramref name="course"/> makes the course for each level.</summary>
        public static MissionDefinition WithLevels(string id, string title, string description,
            Func<int, MissionLayout> course, Func<int, string> text, Func<int, int> reward)
        {
            return new MissionDefinition(id, title, description, reward(1), course(1))
            {
                levelCourse = course, levelText = text, levelReward = reward,
            };
        }

        /// <summary>Parts of these kinds can't be in your build for this mission.</summary>
        public MissionDefinition Banning(params PartFunction[] functions)
        {
            banned.UnionWith(functions);
            return this;
        }

        public bool HasLevels => levelCourse != null;
        public bool Bans(PartFunction function) => banned.Contains(function);

        /// <summary>The course for <paramref name="level"/> (missions without levels always have the same one).</summary>
        public MissionLayout CourseFor(int level) => HasLevels ? levelCourse(Math.Max(1, level)) : Course;
        public int RewardFor(int level) => HasLevels ? levelReward(Math.Max(1, level)) : Reward;
        public string LevelText(int level) => HasLevels ? levelText(Math.Max(1, level)) : "";
    }

    /// <summary>Every mission in the game, in the order the Missions window lists them.</summary>
    public static class MissionCatalog
    {
        public static readonly IReadOnlyList<MissionDefinition> All = new[]
        {
            new MissionDefinition("obstacle-course", "Obstacle Course",
                "Build a car that gets past the spikes and jumps the gap. Touch a spike or fall and you fail.",
                100, ObstacleCourseLayout.FirstCourse()),
            new MissionDefinition("hoop-run", "Hoop Run",
                "Build a plane. Take off from the runway and fly through every ring in order. Crash or run out of time and you fail.",
                150, GateCourseLayout.HoopRun()),
            new MissionDefinition("buoy-slalom", "Buoy Slalom",
                "Build a boat. Steer between each pair of buoys in order across the lake. Hit a buoy, sink or leave the lake and you fail.",
                150, GateCourseLayout.BuoySlalom()),
            MissionDefinition.WithLevels("gap-jump", "Gap Jump",
                "Build a car that jumps the gap. Every time you make it, the gap gets 3 m wider. No flying parts allowed!",
                level => ObstacleCourseLayout.GapJump(ObstacleCourseLayout.GapForLevel(level), level),
                level => $"{ObstacleCourseLayout.GapForLevel(level):0} m gap",
                level => 25 + 25 * level)
                .Banning(PartFunction.Propeller, PartFunction.Thruster, PartFunction.Helium, PartFunction.Wing, PartFunction.Flap),
        };

        public static MissionDefinition Find(string id)
        {
            foreach (MissionDefinition mission in All)
            {
                if (mission.Id == id) return mission;
            }
            return null;
        }
    }
}
