using System.Collections.Generic;

namespace SkyForge.Missions
{
    /// <summary>
    /// One mission: a challenge you drive your build through. Completing it the first time pays its
    /// <see cref="Reward"/> in coins. Each mission has a course (see <see cref="ObstacleCourseLayout"/>).
    /// </summary>
    public sealed class MissionDefinition
    {
        /// <summary>Saved in the progress file: never change it once a mission is out.</summary>
        public readonly string Id;
        public readonly string Title;
        public readonly string Description;
        public readonly int Reward;
        public readonly ObstacleCourseLayout Course;

        public MissionDefinition(string id, string title, string description, int reward, ObstacleCourseLayout course)
        {
            Id = id;
            Title = title;
            Description = description;
            Reward = reward;
            Course = course;
        }
    }

    /// <summary>Every mission in the game, in the order the Missions window lists them.</summary>
    public static class MissionCatalog
    {
        public static readonly IReadOnlyList<MissionDefinition> All = new[]
        {
            new MissionDefinition("obstacle-course", "Obstacle Course",
                "Build a car that gets past the spikes and jumps the gap. Touch a spike or fall and you fail.",
                100, ObstacleCourseLayout.FirstCourse()),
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
