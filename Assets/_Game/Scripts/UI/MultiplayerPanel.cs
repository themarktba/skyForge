using System.Collections.Generic;
using SkyForge.Networking;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkyForge.UI
{
    /// <summary>
    /// The "Play together" window: host a game, join one by code or from a list, or leave.
    /// While in a game it shows the join code and how many players are in.
    /// </summary>
    public sealed class MultiplayerPanel
    {
        private readonly MultiplayerSession session;
        private readonly NetworkBuildSync sync;
        private readonly VisualElement panel;
        private readonly VisualElement offlinePage, onlinePage;
        private readonly TextField gameNameField, codeField;
        private readonly ScrollView gameList;
        private readonly Label message, codeLabel, playersLabel, guestHint;
        private readonly Button copyButton;
        private bool searching;

        public bool IsOpen => !panel.ClassListContains("hidden");

        public MultiplayerPanel(VisualElement parent, MultiplayerSession session, NetworkBuildSync sync)
        {
            this.session = session;
            this.sync = sync;

            panel = new VisualElement();
            panel.AddToClassList("panel");
            panel.AddToClassList("mp-panel");
            panel.AddToClassList("hidden");
            parent.Add(panel);

            var header = Row(panel);
            var title = new Label("Play together");
            title.AddToClassList("panel-title");
            header.Add(title);
            SmallButton(header, "Close", Close);

            // ----- Not in a game -----
            offlinePage = new VisualElement();
            panel.Add(offlinePage);

            Section(offlinePage, "Host a game online (up to 4 players)");
            var hostRow = Row(offlinePage);
            gameNameField = new TextField { value = "My SkyForge game", maxLength = 40 };
            gameNameField.AddToClassList("name-field");
            hostRow.Add(gameNameField);
            SmallButton(hostRow, "Host", () => session.HostOnline(gameNameField.value)).AddToClassList("accent");

            Section(offlinePage, "Join a friend");
            var joinRow = Row(offlinePage);
            codeField = new TextField { value = "", maxLength = 12 };
            codeField.AddToClassList("name-field");
            codeField.textEdition.placeholder = "Join code";
            joinRow.Add(codeField);
            SmallButton(joinRow, "Join", () => session.JoinByCode(codeField.value)).AddToClassList("accent");
            SmallButton(joinRow, "Find games", FindGames).AddToClassList("wide-button");
            gameList = new ScrollView();
            gameList.AddToClassList("build-list");
            offlinePage.Add(gameList);

            Section(offlinePage, "This computer (for testing with several windows)");
            var localRow = Row(offlinePage);
            SmallButton(localRow, "Host here", session.HostLocal).AddToClassList("wide-button");
            SmallButton(localRow, "Join here", session.JoinLocal).AddToClassList("wide-button");

            // ----- In a game -----
            onlinePage = new VisualElement();
            panel.Add(onlinePage);
            var codeRow = Row(onlinePage);
            codeLabel = new Label();
            codeLabel.AddToClassList("mp-code");
            codeRow.Add(codeLabel);
            copyButton = SmallButton(codeRow, "Copy", () => GUIUtility.systemCopyBuffer = session.JoinCode);
            playersLabel = new Label();
            playersLabel.AddToClassList("mp-info");
            onlinePage.Add(playersLabel);
            guestHint = new Label("You're building in the host's game. Only the host can load or start a new build; you can still save a copy.");
            guestHint.AddToClassList("hint");
            guestHint.AddToClassList("mp-info");
            onlinePage.Add(guestHint);
            Button leave = SmallButton(Row(onlinePage), "Leave game", session.Leave);
            leave.AddToClassList("danger");
            leave.AddToClassList("wide-button");

            message = new Label();
            message.AddToClassList("panel-message");
            panel.Add(message);

            // Clicking anywhere else in the window gives the keyboard back to the game.
            panel.RegisterCallback<PointerDownEvent>(evt =>
            {
                var target = evt.target as VisualElement;
                if (target == null || !(gameNameField.Contains(target) || target == gameNameField)) gameNameField.Blur();
                if (target == null || !(codeField.Contains(target) || target == codeField)) codeField.Blur();
            }, TrickleDown.TrickleDown);

            session.Changed += Refresh;
            sync.StateChanged += Refresh;
            Refresh();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            panel.RemoveFromClassList("hidden");
            Refresh();
        }

        public void Close()
        {
            panel.AddToClassList("hidden");
            gameNameField.Blur();
            codeField.Blur();
        }

        public void Refresh()
        {
            MultiplayerSession.Status status = session.Current;
            bool inGame = status == MultiplayerSession.Status.Hosting || status == MultiplayerSession.Status.Joined;
            offlinePage.EnableInClassList("hidden", inGame);
            offlinePage.SetEnabled(status == MultiplayerSession.Status.Offline);
            onlinePage.EnableInClassList("hidden", !inGame);

            bool hasCode = !string.IsNullOrEmpty(session.JoinCode);
            codeLabel.text = hasCode ? $"Join code:  {session.JoinCode}"
                : session.IsOnline ? $"Online game: {session.GameName}"
                : "Playing on this computer";
            copyButton.EnableInClassList("hidden", !hasCode);
            string who = status == MultiplayerSession.Status.Hosting ? "You're the host." : "";
            playersLabel.text = sync.IsJoining
                ? "Getting the build from the host..."
                : $"Players: {sync.PlayerCount} / {MultiplayerSession.MaxPlayers}   {who}";
            guestHint.EnableInClassList("hidden", !sync.IsGuest);

            message.text = session.Message;
            message.EnableInClassList("error", session.MessageIsError);
        }

        private async void FindGames()
        {
            if (searching) return;
            searching = true;
            gameList.Clear();
            gameList.Add(Hint("Looking for games..."));

            IList<ISessionInfo> games = await session.FindGamesAsync();
            searching = false;
            gameList.Clear();
            if (games.Count == 0)
            {
                gameList.Add(Hint("No open games found."));
                return;
            }
            foreach (ISessionInfo game in games)
            {
                var row = Row(gameList);
                row.AddToClassList("build-row");
                var label = new Label($"{game.Name}   ({game.MaxPlayers - game.AvailableSlots} / {game.MaxPlayers})");
                label.AddToClassList("build-name");
                row.Add(label);
                ISessionInfo captured = game;
                SmallButton(row, "Join", () => session.JoinById(captured.Id, captured.Name)).SetEnabled(game.AvailableSlots > 0);
            }
        }

        // ---------- Small builders ----------

        private static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            parent.Add(row);
            return row;
        }

        private static void Section(VisualElement parent, string text)
        {
            var label = new Label(text);
            label.AddToClassList("mp-section");
            parent.Add(label);
        }

        private static Label Hint(string text)
        {
            var label = new Label(text);
            label.AddToClassList("hint");
            return label;
        }

        private static Button SmallButton(VisualElement parent, string text, System.Action onClick)
        {
            var button = new Button(onClick) { text = text, focusable = false };
            button.AddToClassList("small-button");
            parent.Add(button);
            return button;
        }
    }
}
