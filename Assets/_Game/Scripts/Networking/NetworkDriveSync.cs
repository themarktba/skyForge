using System.Collections.Generic;
using System.Linq;
using SkyForge.Building;
using SkyForge.Core;
using SkyForge.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace SkyForge.Networking
{
    /// <summary>
    /// Co-op driving and flying.
    ///
    ///   - Drive mode is shared: when anyone presses Drive (or Build), the host switches everyone.
    ///   - The host runs all the physics. About 25 times a second it sends every guest where each body is,
    ///     what each machine's driver is pressing, and who sits where (<see cref="DriveState"/>).
    ///   - Guests show the vehicles a moment in the past, blended smoothly (<see cref="PoseInterpolator"/>),
    ///     and send the keys they press for the machine they drive. The host drives that machine with them.
    ///   - Everyone spawns the vehicle from the exact same list of parts (sent when the drive starts), so
    ///     body number N and key number N mean the same on every computer.
    /// </summary>
    public class NetworkDriveSync : NetworkBehaviour
    {
        [SerializeField] private GameModeController modes;

        /// <summary>Send the state every this many physics steps (50 / 2 = 25 times a second).</summary>
        private const int SendEvery = 2;

        // ----- Host -----
        private readonly SeatPlan seats = new SeatPlan();
        private readonly Dictionary<ulong, DriveInput> guestInputs = new Dictionary<ulong, DriveInput>();
        private readonly List<ulong> guestOrder = new List<ulong>(); // players in the order they joined
        private List<byte[]> driveBuild;  // the parts the current drive was spawned from (for late joiners)
        private int spawnId;
        private int tick;
        private int stepCounter;

        // ----- Guest -----
        private readonly List<PlacedPart> incomingBuild = new List<PlacedPart>();
        private readonly PoseInterpolator interpolator = new PoseInterpolator();
        private int guestSpawnId = -1;
        private int lastStateTick = -1;
        private BodyPose[] poses = new BodyPose[0];
        private Vector3[] velocities = new Vector3[0], angularVelocities = new Vector3[0];

        private VehicleSpawner Spawner => modes.Spawner;

        public override void OnNetworkSpawn()
        {
            modes.DriveRequested = () => RequestMode(true);
            modes.BuildRequested = () => RequestMode(false);
            modes.SeatChangeRequested = RequestSeatChange;

            if (IsServer)
            {
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                guestOrder.Clear();
                foreach (ulong id in NetworkManager.ConnectedClientsIds)
                    if (id != NetworkManager.ServerClientId) guestOrder.Add(id);
                // Already driving alone when the game started: carry on, guests will join the drive.
                if (modes.Mode == GameMode.Drive) BeginHostDrive();
            }
            else if (modes.Mode == GameMode.Drive)
            {
                modes.StopDrive(); // joining someone's game: start in their world, not in our own drive
            }
        }

        public override void OnNetworkDespawn()
        {
            modes.DriveRequested = null;
            modes.BuildRequested = null;
            modes.SeatChangeRequested = null;

            if (IsServer)
            {
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                    NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
                }
                // Back to playing alone: nobody else drives our machines any more.
                foreach (Machine machine in Spawner.Machines)
                    if (machine.InputMode == Machine.InputSource.Remote) machine.InputMode = Machine.InputSource.None;
                driveBuild = null;
                seats.Clear();
                guestInputs.Clear();
            }
            else if (guestSpawnId >= 0)
            {
                // The game ended while driving: back to building our copy of the build.
                modes.StopDrive();
            }
            guestSpawnId = -1;
            interpolator.Clear();
        }

        // =====================================================================
        // Requests (from anyone) - the host decides
        // =====================================================================

        private void RequestMode(bool drive)
        {
            if (IsServer) HostSetMode(drive);
            else RequestModeRpc(drive);
        }

        private void RequestSeatChange()
        {
            if (IsServer) HostNextSeat(NetworkManager.ServerClientId);
            else RequestSeatRpc();
        }

        [Rpc(SendTo.Server)]
        private void RequestModeRpc(bool drive) => HostSetMode(drive);

        [Rpc(SendTo.Server)]
        private void RequestSeatRpc(RpcParams rpcParams = default) => HostNextSeat(rpcParams.Receive.SenderClientId);

        // =====================================================================
        // Host
        // =====================================================================

        private void HostSetMode(bool drive)
        {
            if (drive && modes.Mode == GameMode.Build && modes.Model.Count > 0)
            {
                modes.StartDrive(modes.Model, simulate: true);
                BeginHostDrive();
            }
            else if (!drive && modes.Mode == GameMode.Drive)
            {
                modes.StopDrive();
                driveBuild = null;
                seats.Clear();
                StopDriveRpc();
            }
        }

        private void BeginHostDrive()
        {
            spawnId++;
            List<PlacedPart> parts = modes.Model.Parts.OrderBy(p => p.Id).ToList();
            driveBuild = BuildWire.EncodeSnapshot(spawnId, SnapshotReason.Resync, parts);
            foreach (byte[] chunk in driveBuild) StartDriveRpc(chunk, RpcTarget.NotServer);

            // Seats in the order they were placed: the host first, then guests in the order they joined.
            var players = new List<ulong> { NetworkManager.ServerClientId };
            players.AddRange(guestOrder);
            seats.Reset(Spawner.SeatIds, players);
            ApplySeats();
        }

        private void HostNextSeat(ulong player)
        {
            if (modes.Mode != GameMode.Drive || driveBuild == null) return;
            seats.NextSeat(player);
            ApplySeats();
        }

        /// <summary>Who drives which machine on the host: our own keys, a guest's keys, or nobody.</summary>
        private void ApplySeats()
        {
            ulong me = NetworkManager.ServerClientId;
            int mySeat = seats.SeatOf(me);
            if (mySeat != modes.LocalSeatId) modes.TakeSeat(mySeat);
            foreach (Machine machine in Spawner.Machines)
            {
                if (!machine.CanBeDriven || machine == modes.Driven) continue;
                bool guestDrives = seats.TryGetOwner(machine.SeatIds[0], out ulong owner) && owner != me;
                machine.InputMode = guestDrives ? Machine.InputSource.Remote : Machine.InputSource.None;
                if (!guestDrives) machine.RemoteInput = default;
            }
        }

        private void OnClientConnected(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return;
            if (!guestOrder.Contains(clientId)) guestOrder.Add(clientId);
            if (modes.Mode != GameMode.Drive || driveBuild == null) return;
            // Joined in the middle of a drive: send them the vehicle, and a seat if one is free.
            var target = RpcTarget.Single(clientId, RpcTargetUse.Temp);
            foreach (byte[] chunk in driveBuild) StartDriveRpc(chunk, target);
            seats.AddPlayer(clientId);
            ApplySeats();
        }

        private void OnClientDisconnected(ulong clientId)
        {
            guestOrder.Remove(clientId);
            guestInputs.Remove(clientId);
            if (driveBuild == null) return;
            seats.RemovePlayer(clientId);
            ApplySeats();
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        private void InputRpc(byte[] data, RpcParams rpcParams = default)
        {
            if (!DriveWire.DecodeInput(data, out int forSpawn, out DriveInput input) || forSpawn != spawnId) return;
            guestInputs[rpcParams.Receive.SenderClientId] = input;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || modes.Mode != GameMode.Drive) return;
            if (++stepCounter % SendEvery != 0) return;
            if (IsServer) HostTick();
            else GuestSendInput();
        }

        private void HostTick()
        {
            if (driveBuild == null) return;

            // Guests' keys drive their machines.
            foreach (Machine machine in Spawner.Machines)
            {
                if (machine.InputMode != Machine.InputSource.Remote) continue;
                if (seats.TryGetOwner(machine.SeatIds[0], out ulong owner) && guestInputs.TryGetValue(owner, out DriveInput input))
                    machine.RemoteInput = input;
            }
            if (guestOrder.Count == 0) return; // nobody to tell

            var state = new DriveState { SpawnId = spawnId, Tick = ++tick, Time = Time.fixedTime, TotalBodies = Spawner.Bodies.Count };
            foreach (VehicleController body in Spawner.Bodies)
            {
                Rigidbody rb = body.Body;
                state.Poses.Add(new BodyPose(rb.position, rb.rotation));
            }
            foreach (Machine machine in Spawner.Machines) state.Inputs.Add(machine.CurrentInput);
            foreach (var pair in seats.Entries) state.Seats.Add((pair.Key, pair.Value));
            foreach (byte[] chunk in DriveWire.EncodeState(state)) StateRpc(chunk);
        }

        // =====================================================================
        // Guest
        // =====================================================================

        [Rpc(SendTo.SpecifiedInParams)]
        private void StartDriveRpc(byte[] chunk, RpcParams rpcParams = default)
        {
            WireMessage message = BuildWire.Decode(chunk);
            if (message == null || message.Type != WireType.Snapshot) return;
            if (message.ChunkIndex == 0) incomingBuild.Clear();
            incomingBuild.AddRange(message.Parts);
            if (message.ChunkIndex < message.ChunkCount - 1) return;

            // The exact parts the host spawned, in a throwaway model (our own copy of the build may still
            // be catching up with the last few changes).
            BuildRules rules = modes.Model.Rules;
            var model = new BuildModel(modes.Model.Catalog, new BuildRules(rules.Zone, Mathf.Max(rules.MaxParts, incomingBuild.Count)));
            foreach (PlacedPart part in incomingBuild) model.TryAdd(part);
            incomingBuild.Clear();

            if (modes.Mode == GameMode.Drive) modes.StopDrive();
            modes.StartDrive(model, simulate: false);
            modes.TakeSeat(0); // the host's next message says where we sit
            foreach (Machine machine in Spawner.Machines) machine.InputMode = Machine.InputSource.Remote;

            guestSpawnId = message.Number;
            lastStateTick = -1;
            interpolator.Clear();
            int count = Spawner.Bodies.Count;
            poses = new BodyPose[count];
            velocities = new Vector3[count];
            angularVelocities = new Vector3[count];
        }

        [Rpc(SendTo.NotServer)]
        private void StopDriveRpc()
        {
            guestSpawnId = -1;
            interpolator.Clear();
            modes.StopDrive();
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        private void StateRpc(byte[] data)
        {
            DriveState state = DriveWire.DecodeState(data);
            if (state == null || state.SpawnId != guestSpawnId || modes.Mode != GameMode.Drive) return;
            if (state.TotalBodies != Spawner.Bodies.Count) return; // shouldn't happen: same parts, same bodies

            interpolator.Add(state.Tick, state.Time, state.FirstBody, state.Poses, state.TotalBodies);
            if (state.FirstBody != 0 || state.Tick <= lastStateTick) return; // inputs and seats come with the first piece
            lastStateTick = state.Tick;

            // Where we sit.
            ulong me = NetworkManager.LocalClientId;
            int mySeat = 0;
            foreach (var (seatId, clientId) in state.Seats) if (clientId == me) mySeat = seatId;
            if (mySeat != modes.LocalSeatId) modes.TakeSeat(mySeat);

            // Everyone else's keys, so their flaps tilt and propellers spin on our screen too.
            IReadOnlyList<Machine> machines = Spawner.Machines;
            for (int i = 0; i < machines.Count && i < state.Inputs.Count; i++)
            {
                if (machines[i] == modes.Driven) continue; // ours: our own keys, straight away
                machines[i].InputMode = Machine.InputSource.Remote;
                machines[i].RemoteInput = state.Inputs[i];
            }
        }

        private void GuestSendInput()
        {
            Machine driven = modes.Driven;
            if (guestSpawnId < 0 || driven == null) return;
            InputRpc(DriveWire.EncodeInput(guestSpawnId, driven.CurrentInput));
        }

        private void Update()
        {
            if (!IsSpawned || IsServer || guestSpawnId < 0 || modes.Mode != GameMode.Drive) return;
            IReadOnlyList<VehicleController> bodies = Spawner.Bodies;
            if (bodies.Count != poses.Length || interpolator.BodyCount != bodies.Count) return;
            if (!interpolator.Sample(Time.deltaTime, poses, velocities, angularVelocities)) return;
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i] != null) bodies[i].SetRemotePose(poses[i].Position, poses[i].Rotation, velocities[i], angularVelocities[i]);
            }
        }
    }
}
