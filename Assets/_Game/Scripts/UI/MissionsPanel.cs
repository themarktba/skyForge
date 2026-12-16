using SkyForge.Missions;
using UnityEngine.UIElements;
using UnityEngine;

namespace SkyForge.UI
{
    /// <summary>
    /// Everything missions show on screen:
    ///   - the "Missions" window (from the top bar): each mission, its reward or best time, and Start;
    ///   - while a mission runs, a small bar with its name, the time, Retry and Give up;
    ///   - when it ends, a result window: "Mission complete! +100 coins" or why it failed, with Retry / Back to build.
    /// </summary>
    public sealed class MissionsPanel
    {
        private readonly MissionRunner runner;
        private readonly VisualElement window;
        private readonly ScrollView list;
        private readonly Label message;
        private readonly Label coinsLabel;
        private readonly VisualElement runBar;
        private readonly Label runTitle, runTime;
        private readonly VisualElement result;
        private readonly Label resultTitle, resultText;
        private readonly Button resultRetry; // "Retry", or "Next level" after clearing a level

        public bool IsOpen => !window.ClassListContains("hidden");

        public MissionsPanel(VisualElement parent, MissionRunner runner)
        {
            this.runner = runner;

            // ---- The Missions window ----
            window = Panel(parent, "missions-panel");
            window.AddToClassList("hidden");
            var header = Row(window);
            var title = new Label("Missions");
            title.AddToClassList("panel-title");
            header.Add(title);
            coinsLabel = new Label();
            coinsLabel.AddToClassList("coins");
            header.Add(coinsLabel);
            AddButton(header, "Close", Close, "small-button");

            message = new Label();
            message.AddToClassList("panel-message");
            message.AddToClassList("error");
            window.Add(message);

            list = new ScrollView();
            list.AddToClassList("build-list");
            window.Add(list);

            // ---- While a mission runs ----
            runBar = Panel(parent, "mission-bar");
            runTitle = new Label();
            runTitle.AddToClassList("mission-title");
            runBar.Add(runTitle);
            runTime = new Label();
            runTime.AddToClassList("mission-time");
            runBar.Add(runTime);
            // Retry is here too: a car stuck on an edge (wheels in the air) can't drive itself free.
            AddButton(runBar, "Retry", runner.Retry, "small-button");
            AddButton(runBar, "Give up", runner.End, "small-button").AddToClassList("danger");

            // ---- When it ends ----
            result = Panel(parent, "mission-result");
            resultTitle = new Label();
            resultTitle.AddToClassList("mission-result-title");
            result.Add(resultTitle);
            resultText = new Label();
            resultText.AddToClassList("panel-message");
            result.Add(resultText);
            var buttons = Row(result);
            resultRetry = AddButton(buttons, "Retry", runner.Retry, "small-button");
            resultRetry.AddToClassList("accent");
            AddButton(buttons, "Back to build", runner.End, "small-button").AddToClassList("wide-button");

            runner.Changed += Refresh;
            Refresh();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            message.text = "";
            message.AddToClassList("hidden");
            FillList();
            window.RemoveFromClassList("hidden");
        }

        public void Close() => window.AddToClassList("hidden");

        /// <summary>Every frame: the running clock and progress.</summary>
        public void Update()
        {
            if (runner.Current == MissionRunner.State.Running) runTime.text = BarText();
        }

        /// <summary>The mission bar's line, e.g. "12.3 s   Ring 3 of 8   2:48 left".</summary>
        private string BarText()
        {
            string text = Seconds(runner.Time);
            if (runner.Status.Length > 0) text += "   " + runner.Status;
            float left = runner.TimeLeft;
            if (left >= 0f) text += $"   {Mathf.FloorToInt(left / 60f)}:{Mathf.FloorToInt(left % 60f):00} left";
            return text;
        }

        /// <summary>The coins line for the top bar, e.g. "Coins 100".</summary>
        public string CoinsText => $"Coins {runner.Progress.Coins}";

        private void FillList()
        {
            coinsLabel.text = CoinsText;
            list.Clear();
            foreach (MissionDefinition mission in MissionCatalog.All)
            {
                var row = new VisualElement();
                row.AddToClassList("build-row");
                row.AddToClassList("mission-row");
                list.Add(row);

                var top = Row(row);
                var name = new Label(mission.Title);
                name.AddToClassList("build-name");
                top.Add(name);
                bool done = runner.Progress.IsCompleted(mission.Id);
                Label reward;
                if (mission.HasLevels)
                {
                    // e.g. "Level 2 done · next: 10 m gap, 100 coins"
                    int cleared = runner.Progress.Level(mission.Id);
                    string next = $"next: {mission.LevelText(cleared + 1)}, {mission.RewardFor(cleared + 1)} coins";
                    reward = new Label(cleared > 0 ? $"Level {cleared} done · {next}" : char.ToUpper(next[0]) + next.Substring(1));
                    reward.AddToClassList("coins");
                }
                else
                {
                    reward = new Label(done ? $"Done!  Best {Seconds(runner.Progress.BestTime(mission.Id))}" : $"{mission.Reward} coins");
                    reward.AddToClassList(done ? "mission-done" : "coins");
                }
                top.Add(reward);
                MissionDefinition captured = mission;
                AddButton(top, "Start", () => StartMission(captured), "small-button").AddToClassList("accent");

                var description = new Label(mission.Description);
                description.AddToClassList("mission-description");
                row.Add(description);
            }
        }

        private void StartMission(MissionDefinition mission)
        {
            string error = runner.Begin(mission);
            if (error == null)
            {
                Close();
                return;
            }
            message.text = error;
            message.RemoveFromClassList("hidden");
        }

        private void Refresh()
        {
            coinsLabel.text = CoinsText;
            MissionRunner.State state = runner.Current;
            runBar.EnableInClassList("hidden", state == MissionRunner.State.Idle);
            result.EnableInClassList("hidden", state != MissionRunner.State.Won && state != MissionRunner.State.Failed);
            if (runner.Mission != null) runTitle.text = runner.Mission.Title;
            runTime.text = BarText();

            bool nextLevel = state == MissionRunner.State.Won && runner.Mission != null && runner.Mission.HasLevels;
            resultRetry.text = nextLevel ? "Next level" : "Retry";

            if (nextLevel)
            {
                MissionDefinition mission = runner.Mission;
                resultTitle.text = $"Level {runner.Level} cleared!";
                resultTitle.RemoveFromClassList("failed");
                string paid = runner.LastReward > 0 ? $"+{runner.LastReward} coins!   " : "";
                resultText.text = $"{paid}Next: {mission.LevelText(runner.Level + 1)} for {mission.RewardFor(runner.Level + 1)} coins.";
            }
            else if (state == MissionRunner.State.Won)
            {
                resultTitle.text = "Mission complete!";
                resultTitle.RemoveFromClassList("failed");
                resultText.text = runner.LastReward > 0
                    ? $"Time {Seconds(runner.Time)}.   +{runner.LastReward} coins!"
                    : $"Time {Seconds(runner.Time)}.   (You already got the coins for this one.)";
            }
            else if (state == MissionRunner.State.Failed)
            {
                resultTitle.text = "Mission failed";
                resultTitle.AddToClassList("failed");
                resultText.text = runner.FailReason;
            }
        }

        private static string Seconds(float seconds) => $"{seconds:0.0} s";

        private static VisualElement Panel(VisualElement parent, string cssClass)
        {
            var element = new VisualElement();
            element.AddToClassList("panel");
            element.AddToClassList(cssClass);
            parent.Add(element);
            return element;
        }

        private static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            parent.Add(row);
            return row;
        }

        private static Button AddButton(VisualElement parent, string text, System.Action onClick, string cssClass)
        {
            var button = new Button(onClick) { text = text, focusable = false };
            button.AddToClassList(cssClass);
            parent.Add(button);
            return button;
        }
    }
}
