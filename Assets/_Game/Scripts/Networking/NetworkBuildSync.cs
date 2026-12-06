using System;
using SkyForge.Building;
using Unity.Netcode;
using UnityEngine;

namespace SkyForge.Networking
{
    /// <summary>
    /// Connects co-op building to Netcode for GameObjects. It only carries bytes:
    /// all the rules live in <see cref="BuildSyncHost"/> and <see cref="BuildSyncClient"/>.
    ///
    /// It sits on a NetworkObject placed in the scene, so it exists on every player as soon as they connect.
    ///   - On the host: every connected player gets the build and every change.
    ///   - On a client: its own changes go to the host; the host's copy wins whenever two changes clash.
    /// The part limit is the host's (see hostPartLimit).
    /// </summary>
    public class NetworkBuildSync : NetworkBehaviour
    {
        [SerializeField] private BuildController controller;

        private BuildSyncHost host;
        private BuildSyncClient client;
        // Players in the game, including the host (kept by the host, read by everyone).
        private readonly NetworkVariable<int> playerCount = new NetworkVariable<int>(1);
        // The host's part limit (250 on a phone, 500 on a PC). Everyone in the game uses it, so a part
        // the host accepts is never refused by a guest.
        private readonly NetworkVariable<int> hostPartLimit = new NetworkVariable<int>(0);
        private int ownPartLimit; // a guest's own limit, given back when it leaves

        /// <summary>True on a client in a game (not the host, not playing alone).</summary>
        public bool IsGuest => IsSpawned && !IsServer;
        /// <summary>True on a client that is still waiting for the host's build.</summary>
        public bool IsJoining => client != null && !client.HasJoined;
        public int PlayerCount => IsSpawned ? playerCount.Value : 1;

        /// <summary>Raised when any of the values above change.</summary>
        public event Action StateChanged;

        private BuildModel Model => controller.Model;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                host = new BuildSyncHost(Model, SendToClient);
                foreach (ulong id in NetworkManager.ConnectedClientsIds)
                {
                    if (id != NetworkManager.ServerClientId) host.AddPeer(id);
                }
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                UpdatePlayerCount();
                hostPartLimit.Value = Model.Rules.MaxParts;
            }
            else
            {
                // Our own block of part ids, so ours never clash with anybody else's.
                Model.SetIdBlock((int)(NetworkManager.LocalClientId % 2000));
                client = new BuildSyncClient(Model, SendToHost);
                client.BuildReplaced += OnBuildReplaced;
                ownPartLimit = Model.Rules.MaxParts;
                hostPartLimit.OnValueChanged += OnHostPartLimitChanged;
                if (hostPartLimit.Value > 0) Model.SetPartLimit(hostPartLimit.Value);
            }
            playerCount.OnValueChanged += OnPlayerCountChanged;
            StateChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            if (host != null)
            {
                host.Dispose();
                host = null;
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                    NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
                }
            }
            if (client != null)
            {
                // Leaving a game: you keep your copy of the build and carry on alone.
                client.BuildReplaced -= OnBuildReplaced;
                client.Dispose();
                client = null;
                Model.SetIdBlock(0);
                hostPartLimit.OnValueChanged -= OnHostPartLimitChanged;
                Model.SetPartLimit(ownPartLimit);
            }
            playerCount.OnValueChanged -= OnPlayerCountChanged;
            StateChanged?.Invoke();
        }

        // Late in the frame, so everything changed this frame goes out together.
        private void LateUpdate()
        {
            host?.Flush();
            client?.Flush();
        }

        // ---------- Players coming and going (host only) ----------

        private void OnClientConnected(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return;
            host?.AddPeer(clientId);
            UpdatePlayerCount();
        }

        private void OnClientDisconnected(ulong clientId)
        {
            host?.RemovePeer(clientId);
            UpdatePlayerCount();
        }

        private void UpdatePlayerCount()
        {
            playerCount.Value = (host?.PeerCount ?? 0) + 1;
        }

        private void OnPlayerCountChanged(int previous, int current) => StateChanged?.Invoke();

        private void OnHostPartLimitChanged(int previous, int current)
        {
            if (current > 0) Model.SetPartLimit(current);
        }

        private void OnBuildReplaced()
        {
            // Undo steps belong to the old build.
            controller.History.Clear();
            StateChanged?.Invoke();
        }

        // ---------- Sending bytes ----------

        private void SendToClient(ulong clientId, byte[] data)
        {
            ToClientRpc(data, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void SendToHost(byte[] data) => ToHostRpc(data);

        [Rpc(SendTo.Server)]
        private void ToHostRpc(byte[] data, RpcParams rpcParams = default)
        {
            host?.Receive(rpcParams.Receive.SenderClientId, data);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void ToClientRpc(byte[] data, RpcParams rpcParams = default)
        {
            client?.Receive(data);
        }
    }
}
