using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace SkyForge.Networking
{
    /// <summary>
    /// Starting, finding, joining and leaving games.
    ///
    /// Online games use Unity's Multiplayer Services: a "session" is a game others can find or join with
    /// a short code, and Relay carries the traffic so nobody has to open ports on their router.
    /// That needs the project linked to Unity Cloud (Edit > Project Settings > Services).
    ///
    /// "This computer" games skip all of that and connect straight to 127.0.0.1: handy for testing
    /// with Multiplayer Play Mode's virtual players, and they work without an internet connection.
    /// </summary>
    public class MultiplayerSession : MonoBehaviour
    {
        public const int MaxPlayers = 4;
        public const ushort LocalPort = 7777;

        public enum Status { Offline, Busy, Hosting, Joined }

        [SerializeField] private NetworkManager networkManager;

        public Status Current { get; private set; } = Status.Offline;
        /// <summary>The code friends type to join (online games only).</summary>
        public string JoinCode { get; private set; } = "";
        public string GameName { get; private set; } = "";
        public bool IsOnline => session != null;
        /// <summary>The latest progress or error message for the player.</summary>
        public string Message { get; private set; } = "";
        public bool MessageIsError { get; private set; }

        public event Action Changed;

        private ISession session;
        private bool leaving;

        private void Awake()
        {
            if (networkManager == null) networkManager = GetComponent<NetworkManager>();
        }

        private void OnEnable()
        {
            networkManager.OnClientStopped += OnNetworkStopped;
            networkManager.OnClientConnectedCallback += OnClientConnected;
        }

        private void OnDisable()
        {
            if (networkManager == null) return;
            networkManager.OnClientStopped -= OnNetworkStopped;
            networkManager.OnClientConnectedCallback -= OnClientConnected;
        }

        // ---------- Online (Multiplayer Services + Relay) ----------

        public async void HostOnline(string gameName)
        {
            if (!Begin("Starting an online game...")) return;
            try
            {
                await SignInAsync();
                var options = new SessionOptions
                {
                    Name = string.IsNullOrWhiteSpace(gameName) ? "SkyForge game" : gameName.Trim(),
                    MaxPlayers = MaxPlayers,
                }.WithRelayNetwork();
                IHostSession created = await MultiplayerService.Instance.CreateSessionAsync(options);
                UseSession(created);
                Finish(Status.Hosting, $"Online game started. Friends can join with the code {created.Code}.");
            }
            catch (Exception e)
            {
                Fail("Couldn't start an online game", e);
            }
        }

        public async void JoinByCode(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0)
            {
                SetMessage("Type the code your friend sees first.", true);
                return;
            }
            if (!Begin($"Joining {code}...")) return;
            try
            {
                await SignInAsync();
                UseSession(await MultiplayerService.Instance.JoinSessionByCodeAsync(code));
                if (JoinCode.Length == 0) JoinCode = code; // only the host is told the code, but we know it
                Finish(Status.Joined, "Joined! Waiting for the build...");
            }
            catch (Exception e)
            {
                Fail($"Couldn't join {code}", e);
            }
        }

        public async void JoinById(string sessionId, string sessionName)
        {
            if (!Begin($"Joining {sessionName}...")) return;
            try
            {
                await SignInAsync();
                UseSession(await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId));
                Finish(Status.Joined, "Joined! Waiting for the build...");
            }
            catch (Exception e)
            {
                Fail($"Couldn't join {sessionName}", e);
            }
        }

        /// <summary>Open online games with a free spot. Empty (with a message) if something went wrong.</summary>
        public async Task<IList<ISessionInfo>> FindGamesAsync()
        {
            try
            {
                await SignInAsync();
                QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions { Count = 20 });
                return results.Sessions;
            }
            catch (Exception e)
            {
                SetMessage(Explain("Couldn't look for games", e), true);
                return new List<ISessionInfo>();
            }
        }

        // ---------- This computer (direct connection, for testing) ----------

        public void HostLocal()
        {
            if (!Begin("Starting a game on this computer...")) return;
            Transport.SetConnectionData("127.0.0.1", LocalPort);
            if (networkManager.StartHost()) Finish(Status.Hosting, "Game started on this computer. Other windows can now Join here.");
            else Fail("Couldn't start the game (is another window already hosting?)", null);
        }

        public void JoinLocal()
        {
            if (!Begin("Joining the game on this computer...")) return;
            Transport.SetConnectionData("127.0.0.1", LocalPort);
            // StartClient only starts trying; OnClientConnected / OnNetworkStopped tell us how it went.
            if (!networkManager.StartClient()) Fail("Couldn't start connecting", null);
        }

        // ---------- Leaving ----------

        public async void Leave()
        {
            if (Current == Status.Offline || leaving) return;
            leaving = true;
            SetMessage("Leaving...", false);
            try
            {
                if (session != null) await session.LeaveAsync(); // also stops the network
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SkyForge: leaving the session failed: {e.Message}");
            }
            if (networkManager.IsListening) networkManager.Shutdown();
            ForgetSession();
            leaving = false;
            Finish(Status.Offline, "You left the game. Your copy of the build stays here.");
        }

        private void OnDestroy()
        {
            // Quitting: tell the services we're gone (best effort, no waiting).
            if (session != null) _ = session.LeaveAsync();
        }

        // ---------- Network events ----------

        private void OnClientConnected(ulong clientId)
        {
            // A "this computer" join has gone through.
            if (Current == Status.Busy && !networkManager.IsServer && clientId == networkManager.LocalClientId)
                Finish(Status.Joined, "Joined! Waiting for the build...");
        }

        private void OnNetworkStopped(bool wasHost)
        {
            if (leaving || Current == Status.Offline) return; // we stopped it ourselves
            Status before = Current;
            string reason = networkManager.DisconnectReason;
            ForgetSession();
            if (before == Status.Busy && string.IsNullOrEmpty(reason)) reason = "No game found to join.";
            else if (string.IsNullOrEmpty(reason)) reason = wasHost ? "The game stopped." : "The host ended the game.";
            Current = Status.Offline;
            SetMessage(reason + " Your copy of the build stays here.", before != Status.Hosting);
        }

        // ---------- Helpers ----------

        private UnityTransport Transport => networkManager.GetComponent<UnityTransport>();

        private void UseSession(ISession joined)
        {
            session = joined;
            JoinCode = joined.Code ?? "";
            GameName = joined.Name ?? "";
            session.RemovedFromSession += OnRemovedFromSession;
        }

        private void ForgetSession()
        {
            if (session != null) session.RemovedFromSession -= OnRemovedFromSession;
            session = null;
            JoinCode = "";
            GameName = "";
        }

        private void OnRemovedFromSession()
        {
            if (!leaving && networkManager.IsListening) networkManager.Shutdown();
        }

        /// <summary>Starts the services and signs in as an anonymous player (once).</summary>
        private static async Task SignInAsync()
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                var options = new InitializationOptions();
#if UNITY_EDITOR
                // Every editor window (including Multiplayer Play Mode's virtual players) needs its own
                // player id, or the services would think they are the same person.
                options.SetProfile(EditorProfile());
#endif
                await UnityServices.InitializeAsync(options);
            }
            while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

#if UNITY_EDITOR
        /// <summary>A short name made from the project folder: each virtual player's clone lives in its own folder.</summary>
        private static string EditorProfile()
        {
            uint hash = 2166136261;
            foreach (char c in Application.dataPath) hash = (hash ^ c) * 16777619;
            return "editor" + (hash % 100000);
        }
#endif

        private bool Begin(string message)
        {
            if (Current != Status.Offline || leaving) return false;
            Current = Status.Busy;
            SetMessage(message, false);
            return true;
        }

        private void Finish(Status status, string message)
        {
            Current = status;
            SetMessage(message, false);
        }

        private void Fail(string what, Exception e)
        {
            if (networkManager.IsListening) networkManager.Shutdown();
            ForgetSession();
            Current = Status.Offline;
            SetMessage(e == null ? what + "." : Explain(what, e), true);
            if (e != null) Debug.LogWarning($"SkyForge: {what}: {e}");
        }

        private static string Explain(string what, Exception e)
        {
            string text = e.Message;
            if (text.Contains("project") && (text.Contains("link") || text.Contains("ID") || text.Contains("Id")))
                text = "this project isn't linked to Unity Cloud yet (Edit > Project Settings > Services).";
            return $"{what}: {text}";
        }

        private void SetMessage(string message, bool isError)
        {
            Message = message;
            MessageIsError = isError;
            Changed?.Invoke();
        }
    }
}
