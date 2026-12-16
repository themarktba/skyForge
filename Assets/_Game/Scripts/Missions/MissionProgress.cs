using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SkyForge.Missions
{
    /// <summary>
    /// The player's coins and which missions they have done (with their best time).
    /// Saved as a small JSON file next to the saved builds. Coins have no use yet.
    /// </summary>
    [Serializable]
    public sealed class MissionProgress
    {
        [Serializable]
        public sealed class Entry
        {
            public string id;
            public float bestTime;
            /// <summary>Missions with levels: the highest level cleared (0 = none).</summary>
            public int level;
        }

        // Plain fields so JsonUtility can save them.
        public int coins;
        public List<Entry> completed = new List<Entry>();

        public int Coins => coins;

        public bool IsCompleted(string missionId) => FindEntry(missionId) != null;

        /// <summary>Best time in seconds, or 0 if not done yet.</summary>
        public float BestTime(string missionId) => FindEntry(missionId)?.bestTime ?? 0f;

        /// <summary>
        /// Records a win. Pays the reward only the first time, so coins can't be farmed by replaying.
        /// Returns the coins paid (0 if it was already done). Keeps the best time either way.
        /// </summary>
        public int RecordWin(MissionDefinition mission, float seconds)
        {
            Entry entry = FindEntry(mission.Id);
            if (entry != null)
            {
                if (seconds < entry.bestTime) entry.bestTime = seconds;
                return 0;
            }
            completed.Add(new Entry { id = mission.Id, bestTime = seconds });
            coins += mission.Reward;
            return mission.Reward;
        }

        /// <summary>Missions with levels: the highest level cleared (0 = none yet). The next try is this + 1.</summary>
        public int Level(string missionId) => FindEntry(missionId)?.level ?? 0;

        /// <summary>
        /// Records clearing <paramref name="level"/> of a mission with levels. Pays that level's reward the first
        /// time it is cleared, and moves you up to it. Returns the coins paid (0 for a level already done).
        /// </summary>
        public int RecordLevel(MissionDefinition mission, int level, float seconds)
        {
            Entry entry = FindEntry(mission.Id);
            if (entry == null)
            {
                entry = new Entry { id = mission.Id, bestTime = seconds };
                completed.Add(entry);
            }
            if (level <= entry.level) return 0;
            entry.level = level;
            entry.bestTime = seconds; // the time of the highest level
            int reward = mission.RewardFor(level);
            coins += reward;
            return reward;
        }

        private Entry FindEntry(string missionId) => completed.Find(e => e.id == missionId);

        public string ToJson() => JsonUtility.ToJson(this, prettyPrint: true);

        /// <summary>Reads saved progress; anything broken or missing starts fresh.</summary>
        public static MissionProgress FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new MissionProgress();
            try
            {
                var progress = JsonUtility.FromJson<MissionProgress>(json) ?? new MissionProgress();
                progress.completed ??= new List<Entry>();
                progress.completed.RemoveAll(e => e == null || string.IsNullOrEmpty(e.id));
                progress.coins = Mathf.Max(0, progress.coins);
                return progress;
            }
            catch (ArgumentException)
            {
                return new MissionProgress();
            }
        }
    }

    /// <summary>Loads and saves <see cref="MissionProgress"/> in one file.</summary>
    public sealed class MissionProgressStore
    {
        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "progress.json");

        private readonly string path;

        public MissionProgressStore(string filePath)
        {
            path = filePath;
        }

        public MissionProgress Load()
        {
            return File.Exists(path) ? MissionProgress.FromJson(File.ReadAllText(path, Encoding.UTF8)) : new MissionProgress();
        }

        public void Save(MissionProgress progress)
        {
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            File.WriteAllText(path, progress.ToJson(), Encoding.UTF8);
        }
    }
}
