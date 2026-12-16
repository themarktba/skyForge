using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Parts;
using SkyForge.VehiclePhysics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Turns the build into physical machines for Drive mode, and removes them again afterwards.
    ///
    ///  1. Weld: every group of parts that touch face to face becomes one GameObject with one Rigidbody.
    ///     Each part keeps its own collider as a child; Unity combines them into one "compound" collider.
    ///  2. Join: each hinge / motor gets a HingeJoint between its own body and the body on its top face.
    ///  3. Group: bodies joined together form one <see cref="Machine"/>, which reads the controls.
    ///  4. Ropes: each rope becomes a joint that lets its two ends come closer but never further apart
    ///     than the rope's length (towing, hanging cargo), drawn as a sagging line.
    ///
    /// Every player in a co-op game spawns the same build the same way, so body number N and
    /// key slot N mean the same thing on every computer. The build itself (the BuildModel) is never changed.
    /// </summary>
    public class VehicleSpawner : MonoBehaviour
    {
        [SerializeField] private InputActionAsset controls;
        [Tooltip("Lift the vehicles this far when they appear, so nothing starts stuck in the ground.")]
        [SerializeField] private float spawnLift = 0.05f;
        [Tooltip("Hinge spring stiffness per kg of the part that swings. Higher = stiffer, snappier hinges.")]
        [SerializeField] private float hingeStiffnessPerKg = 400f;

        /// <summary>One welded group while it is being built.</summary>
        private sealed class Body
        {
            public GameObject Root;
            public Rigidbody Rigidbody;
            public VehicleController Controller;
        }

        private readonly List<Machine> machines = new List<Machine>();
        private readonly List<VehicleController> allBodies = new List<VehicleController>();
        private readonly List<GameObject> ropeObjects = new List<GameObject>();
        private readonly List<int> seatIds = new List<int>();
        private readonly Dictionary<int, (Machine machine, Transform seat)> seats = new Dictionary<int, (Machine, Transform)>();

        public IReadOnlyList<Machine> Machines => machines;
        /// <summary>All bodies, in the same order on every computer (co-op sends their positions by number).</summary>
        public IReadOnlyList<VehicleController> Bodies => allBodies;
        /// <summary>Every seat (part ids), lowest first: the first player sits in the first one.</summary>
        public IReadOnlyList<int> SeatIds => seatIds;

        /// <summary>The machine a seat is on, and the seat object.</summary>
        public bool TryGetSeat(int seatId, out Machine machine, out Transform seat)
        {
            bool found = seats.TryGetValue(seatId, out var entry);
            machine = entry.machine;
            seat = entry.seat;
            return found;
        }

        /// <param name="simulate">False on a co-op guest: the host runs the physics and sends where the bodies are.</param>
        public void Spawn(BuildModel model, bool simulate = true)
        {
            Despawn();
            PartCatalog catalog = model.Catalog;

            WeldResult weld = PartConnectivity.Weld(model);
            var partObjects = new Dictionary<int, GameObject>();
            var bodies = new List<Body>();
            for (int i = 0; i < weld.Groups.Count; i++)
            {
                bodies.Add(SpawnBody(weld.Groups[i], catalog, $"Body {i + 1}", partObjects));
            }

            // Joints between bodies.
            var actuatorParts = new List<(JointActuator actuator, PlacedPart part, PartDefinition definition)>();
            var disconnectors = new List<(Disconnector disconnector, PlacedPart part, PartDefinition definition)>();
            var pistons = new List<(Piston piston, PlacedPart part, PartDefinition definition)>();
            var springs = new List<(ConfigurableJoint joint, Transform plate, PlacedPart part, PartDefinition definition)>();
            foreach (JointLink link in weld.Joints)
            {
                catalog.TryGet(link.Joint.PartId, out PartDefinition definition);
                GameObject jointObject = partObjects[link.Joint.Id];
                Body baseBody = bodies[link.BaseGroup], attachedBody = bodies[link.AttachedGroup];
                switch (definition.Function)
                {
                    case PartFunction.Disconnector:
                        disconnectors.Add((CreateDisconnector(jointObject, baseBody, attachedBody), link.Joint, definition));
                        break;
                    case PartFunction.Piston:
                        pistons.Add((CreatePiston(link.Joint, definition, jointObject, baseBody, attachedBody), link.Joint, definition));
                        break;
                    case PartFunction.Spring:
                        // Its stiffness depends on the machine's weight, so it is finished below, per machine.
                        Transform plate = jointObject.transform.Find("Moving");
                        float travel = SpringTravel(link.Joint, definition);
                        springs.Add((CreateSlide(jointObject, baseBody, attachedBody, -travel, travel), plate, link.Joint, definition));
                        break;
                    default:
                        JointActuator actuator = CreateJoint(link, definition, jointObject, baseBody, attachedBody);
                        actuatorParts.Add((actuator, link.Joint, definition));
                        break;
                }
            }

            // Bodies connected through joints belong to the same machine (union-find on group indices).
            int[] parent = new int[bodies.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int i) => parent[i] == i ? i : parent[i] = Find(parent[i]);
            foreach (JointLink link in weld.Joints) parent[Find(link.AttachedGroup)] = Find(link.BaseGroup);

            var machineGroups = new Dictionary<int, List<int>>();
            for (int i = 0; i < bodies.Count; i++)
            {
                int root = Find(i);
                if (!machineGroups.TryGetValue(root, out List<int> members)) machineGroups[root] = members = new List<int>();
                members.Add(i);
            }

            int machineNumber = 1;
            foreach (List<int> members in machineGroups.Values)
            {
                Machine machine = CreateMachine(members, bodies, weld, partObjects, model, $"Machine {machineNumber++}");
                machine.Simulate = simulate;
                machines.Add(machine);

                // Hand each thruster / propeller / wing / flap / hinge / motor in this machine to it, with its key bindings.
                foreach (int group in members)
                {
                    foreach (PlacedPart part in weld.Groups[group])
                    {
                        if (!catalog.TryGet(part.PartId, out PartDefinition definition)) continue;
                        Rigidbody rb = bodies[group].Rigidbody;
                        GameObject go = partObjects[part.Id];
                        switch (definition.Function)
                        {
                            case PartFunction.Thruster:
                                var thruster = go.GetComponent<Thruster>();
                                thruster.Init(rb, part.Config.GetFloat(definition, "power"));
                                machine.AddThruster(thruster, part.Config.GetBinding(definition, "thrust"), definition.DisplayName);
                                break;
                            case PartFunction.Propeller:
                            case PartFunction.WaterPropeller:
                                var propeller = go.GetComponent<Propeller>();
                                if (definition.Function == PartFunction.WaterPropeller)
                                    propeller.InitWater(rb, part.Config.GetFloat(definition, "power"), part.Config.GetFloat(definition, "steer"));
                                else
                                    propeller.Init(rb, part.Config.GetFloat(definition, "power"));
                                machine.AddPropeller(propeller, part.Config.GetBinding(definition, "forward"),
                                    part.Config.GetBinding(definition, "reverse"), definition.DisplayName);
                                break;
                            case PartFunction.Wing:
                                go.GetComponent<Wing>().Init(rb, part.Config.GetFloat(definition, "lift"));
                                break;
                            case PartFunction.Helium:
                                go.GetComponent<Balloon>().Init(rb, part.Config.GetFloat(definition, "lift"),
                                    part.Config.GetFloat(definition, "height"));
                                break;
                            case PartFunction.Gyro:
                                var gyro = go.GetComponent<GyroStabilizer>();
                                gyro.Init(rb, part.Config.GetFloat(definition, "pitch"), part.Config.GetFloat(definition, "roll"),
                                    part.Config.GetFloat(definition, "strength"), part.Config.GetBool(definition, "on"));
                                machine.AddGyro(gyro, part.Config.GetBinding(definition, "toggle"), definition.DisplayName);
                                break;
                            case PartFunction.Flap:
                                var flap = go.GetComponent<Flap>();
                                flap.Init(rb, part.Config.GetFloat(definition, "lift"), part.Config.GetFloat(definition, "angle"));
                                flap.SetupControl(MachineCentre(members, bodies), machine.Forward,
                                    part.Config.GetBool(definition, "pitch"), part.Config.GetBool(definition, "turn"),
                                    part.Config.GetBool(definition, "invert"));
                                machine.AddFlap(flap, part.Config.GetBinding(definition, "up"), part.Config.GetBinding(definition, "down"),
                                    definition.DisplayName);
                                break;
                        }
                    }
                }
                foreach (var (actuator, part, definition) in actuatorParts)
                {
                    if (!members.Contains(weld.GroupOf[part.Id])) continue;
                    string plus = definition.Function == PartFunction.Motor ? "forward" : "plus";
                    string minus = definition.Function == PartFunction.Motor ? "reverse" : "minus";
                    machine.AddActuator(actuator, part.Config.GetBinding(definition, plus), part.Config.GetBinding(definition, minus),
                        definition.DisplayName);
                }
                foreach (var (disconnector, part, definition) in disconnectors)
                {
                    if (!members.Contains(weld.GroupOf[part.Id])) continue;
                    machine.AddDisconnector(disconnector, part.Config.GetBinding(definition, "release"), definition.DisplayName);
                }
                foreach (var (piston, part, definition) in pistons)
                {
                    if (!members.Contains(weld.GroupOf[part.Id])) continue;
                    machine.AddPiston(piston, part.Config.GetBinding(definition, "extend"), definition.DisplayName);
                }

                // Springs share the machine's weight between them (see SuspensionSpring).
                float machineMass = 0f;
                foreach (int group in members) machineMass += bodies[group].Rigidbody.mass;
                int springCount = springs.FindAll(s => members.Contains(weld.GroupOf[s.part.Id])).Count;
                foreach (var (joint, plate, part, definition) in springs)
                {
                    if (!members.Contains(weld.GroupOf[part.Id])) continue;
                    partObjects[part.Id].AddComponent<SuspensionSpring>().Init(joint, machineMass / springCount,
                        SpringTravel(part, definition), part.Config.GetFloat(definition, "stiffness"),
                        part.Config.GetFloat(definition, "damping"), plate);
                }
            }

            CreateRopes(model, weld, bodies);

            seatIds.Sort();
            if (!simulate)
            {
                foreach (VehicleController body in allBodies) body.MakeRemote();
            }
        }

        public void Despawn()
        {
            foreach (Machine machine in machines)
            {
                if (machine != null) Destroy(machine.gameObject);
            }
            foreach (VehicleController body in allBodies)
            {
                if (body == null) continue;
                body.gameObject.SetActive(false); // gone from physics right away; Destroy happens at frame end
                Destroy(body.gameObject);
            }
            foreach (GameObject rope in ropeObjects)
            {
                if (rope != null) Destroy(rope);
            }
            ropeObjects.Clear();
            machines.Clear();
            allBodies.Clear();
            seatIds.Clear();
            seats.Clear();
        }

        private Body SpawnBody(List<PlacedPart> parts, PartCatalog catalog, string name, Dictionary<int, GameObject> partObjects)
        {
            // The root sits at the build origin (moved along with this spawner, e.g. to a mission's start),
            // so every part keeps the exact position it was built at.
            var root = new GameObject(name);
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.up * spawnLift;

            foreach (PlacedPart part in parts)
            {
                if (!catalog.TryGet(part.PartId, out PartDefinition definition) || definition.Prefab == null) continue;

                GameObject go = Instantiate(definition.Prefab, root.transform);
                go.transform.SetLocalPositionAndRotation(BuildView.PartWorldPosition(part), BuildView.PartWorldRotation(part));
                go.name = $"{definition.DisplayName} #{part.Id}";
                go.AddComponent<PartInstance>().Init(part.Id, part.PartId);
                PartColorizer.Apply(go, part.Color);
                partObjects[part.Id] = go;

                switch (definition.Function)
                {
                    case PartFunction.Wheel:
                        // A driving wheel touches the ground with its raycast, not with a collider.
                        // (Immediate, so the Rigidbody we add below never sees it.)
                        foreach (Collider c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
                        var wheel = go.AddComponent<RaycastWheel>();
                        wheel.SteeringEnabled = part.Config.GetBool(definition, "steer");
                        wheel.ReverseSteering = part.Config.GetBool(definition, "invert");
                        wheel.MotorEnabled = part.Config.GetBool(definition, "drive");
                        break;
                    case PartFunction.Thruster:
                        go.AddComponent<Thruster>();
                        break;
                    case PartFunction.Propeller:
                    case PartFunction.WaterPropeller:
                        go.AddComponent<Propeller>();
                        break;
                    case PartFunction.Wing:
                        go.AddComponent<Wing>();
                        break;
                    case PartFunction.Flap:
                        go.AddComponent<Flap>();
                        break;
                    case PartFunction.Helium:
                        go.AddComponent<Balloon>();
                        break;
                    case PartFunction.Gyro:
                        go.AddComponent<GyroStabilizer>();
                        break;
                }
            }

            // Mass and balance point come from the part definitions (Unity would assume equal density).
            MassProperties mass = MassProperties.Compute(parts, catalog);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(1f, mass.Mass);
            rb.centerOfMass = mass.CenterOfMass; // root is unrotated at the origin, so build space = local space
            rb.interpolation = RigidbodyInterpolation.Interpolate; // smooth movement between physics steps
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.3f;
            rb.maxAngularVelocity = 50f; // Unity's default (7 rad/s) would cap fast motors
            rb.solverIterations = 12;    // joints between bodies stay tighter with more solver passes

            // Floating: one sample per cell of every part, sharing the part's buoyancy.
            var buoyancy = root.AddComponent<Buoyancy>();
            var cells = new List<Vector3Int>();
            foreach (PlacedPart part in parts)
            {
                if (!catalog.TryGet(part.PartId, out PartDefinition definition) || definition.Buoyancy <= 0f) continue;
                BuildModel.GetCells(definition, part.Cell, part.Rotation, cells);
                foreach (Vector3Int cell in cells) buoyancy.AddSample(BuildGrid.CellToWorld(cell), definition.Buoyancy / cells.Count);
            }

            var controller = root.AddComponent<VehicleController>();
            allBodies.Add(controller);
            return new Body { Root = root, Rigidbody = rb, Controller = controller };
        }

        /// <summary>
        /// Joins the body on a hinge/motor's top face to the hinge's own body.
        /// Hinge: swings around its local X axis.  Motor: spins around its local Y (up) axis.
        /// Both turn around the centre of the top face.
        /// </summary>
        private JointActuator CreateJoint(JointLink link, PartDefinition definition, GameObject jointObject, Body baseBody, Body attachedBody)
        {
            Transform part = jointObject.transform;
            Vector3 pivot = part.position + part.up * 0.5f;
            bool isMotor = definition.Function == PartFunction.Motor;
            Vector3 axis = isMotor ? part.up : part.right;

            // The moving plate / disc belongs to the attached side, so it turns with it.
            Transform moving = part.Find("Moving");
            if (moving != null) moving.SetParent(attachedBody.Root.transform, true);

            Transform attached = attachedBody.Root.transform;
            var joint = attachedBody.Root.AddComponent<HingeJoint>();
            joint.connectedBody = baseBody.Rigidbody;
            joint.anchor = attached.InverseTransformPoint(pivot);
            joint.axis = attached.InverseTransformDirection(axis);
            joint.autoConfigureConnectedAnchor = true;
            joint.enableCollision = false; // the two sides touch; they mustn't push each other apart

            var actuator = jointObject.AddComponent<JointActuator>();
            PartConfig config = link.Joint.Config;
            if (isMotor)
            {
                actuator.InitMotor(joint, config.GetFloat(definition, "speed"), config.GetFloat(definition, "strength"),
                    config.GetBool(definition, "zero"), config.GetFloat(definition, "maxangle"));
            }
            else
            {
                float stiffness = hingeStiffnessPerKg * attachedBody.Rigidbody.mass * config.GetFloat(definition, "strength");
                actuator.InitHinge(joint, config.GetFloat(definition, "speed"), config.GetFloat(definition, "limit"),
                    config.GetBool(definition, "centre"), stiffness);
                actuator.FollowSteering = config.GetBool(definition, "steer");
            }
            return actuator;
        }

        private static float SpringTravel(PlacedPart part, PartDefinition definition) => part.Config.GetFloat(definition, "travel");

        /// <summary>
        /// The joint part's "Moving" child (its top plate) belongs to the attached side, so it moves with it.
        /// Returns it (or null).
        /// </summary>
        private static Transform MovePlate(GameObject jointObject, Body attachedBody)
        {
            Transform moving = jointObject.transform.Find("Moving");
            if (moving != null) moving.SetParent(attachedBody.Root.transform, true);
            return moving;
        }

        /// <summary>A slide joint for a piston / spring (see SlideJoint). Its plate goes to the attached side.</summary>
        private static ConfigurableJoint CreateSlide(GameObject jointObject, Body baseBody, Body attachedBody, float min, float max)
        {
            MovePlate(jointObject, attachedBody);
            return SlideJoint.Create(jointObject.transform, attachedBody.Rigidbody, baseBody.Rigidbody, min, max);
        }

        /// <summary>Disconnector: a fixed joint holds the top part on until its key is pressed.</summary>
        private static Disconnector CreateDisconnector(GameObject jointObject, Body baseBody, Body attachedBody)
        {
            MovePlate(jointObject, attachedBody);
            var joint = attachedBody.Root.AddComponent<FixedJoint>();
            joint.connectedBody = baseBody.Rigidbody;
            joint.enableCollision = false; // the two sides touch; they mustn't push each other apart while held
            var disconnector = jointObject.AddComponent<Disconnector>();
            disconnector.Init(joint);
            return disconnector;
        }

        /// <summary>Piston: slides its top part out up to its length, at its speed.</summary>
        private static Piston CreatePiston(PlacedPart part, PartDefinition definition, GameObject jointObject, Body baseBody, Body attachedBody)
        {
            PartConfig config = part.Config;
            float length = config.GetFloat(definition, "length");
            Transform plate = jointObject.transform.Find("Moving");
            ConfigurableJoint joint = CreateSlide(jointObject, baseBody, attachedBody, 0f, length);
            float a = attachedBody.Rigidbody.mass, b = baseBody.Rigidbody.mass;
            var piston = jointObject.AddComponent<Piston>();
            piston.Init(joint, length, config.GetFloat(definition, "speed"), config.GetFloat(definition, "strength"),
                config.GetBool(definition, "hold"), Mathf.Max(a, b), a * b / (a + b), plate);
            return piston;
        }

        /// <summary>
        /// Ties bodies together with the build's ropes. A rope whose end has no part any more is skipped.
        /// Both ends on the same body: nothing to pull, so it is only drawn.
        /// </summary>
        private void CreateRopes(BuildModel model, WeldResult weld, List<Body> bodies)
        {
            PartCatalog catalog = model.Catalog;
            var ropes = new List<PlacedPart>();
            foreach (PlacedPart part in model.Parts)
            {
                if (catalog.TryGet(part.PartId, out PartDefinition d) && RopeData.IsRope(d)) ropes.Add(part);
            }
            ropes.Sort((a, b) => a.Id.CompareTo(b.Id)); // same order on every computer

            // Which bodies hang together by rope: tiedTo[i] = the first body of body i's roped group.
            var tiedTo = new int[bodies.Count];
            for (int i = 0; i < tiedTo.Length; i++) tiedTo[i] = i;
            int GroupRoot(int i) { while (tiedTo[i] != i) i = tiedTo[i]; return i; }

            foreach (PlacedPart rope in ropes)
            {
                catalog.TryGet(rope.PartId, out PartDefinition definition);
                if (!RopeData.TryGetEnds(rope, out RopeEnd endA, out RopeEnd endB)) continue;
                if (!model.TryGetPartAt(endA.Cell, out PlacedPart partA) || !model.TryGetPartAt(endB.Cell, out PlacedPart partB)) continue;
                if (!weld.GroupOf.TryGetValue(partA.Id, out int groupA) || !weld.GroupOf.TryGetValue(partB.Id, out int groupB)) continue;

                Body bodyA = bodies[groupA], bodyB = bodies[groupB];
                float length = RopeData.GetLength(rope, definition);
                if (groupA != groupB)
                {
                    // Each body's root sits unrotated at the build origin, so build space = its local space.
                    var joint = bodyA.Root.AddComponent<ConfigurableJoint>();
                    joint.connectedBody = bodyB.Rigidbody;
                    joint.autoConfigureConnectedAnchor = false;
                    joint.anchor = endA.Anchor;
                    joint.connectedAnchor = endB.Anchor;
                    // "Limited" on all three axes = the ends stay within a sphere of the rope's length.
                    joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
                    joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Free;
                    // Contact distance: the limit starts working a little before the rope is fully tight.
                    // Without it a taut rope snaps on and off every physics step and the load shakes.
                    joint.linearLimit = new SoftJointLimit { limit = length, contactDistance = Mathf.Min(0.2f, length * 0.25f) };
                    joint.enableCollision = true; // roped things still bump into each other
                    tiedTo[GroupRoot(groupB)] = GroupRoot(groupA);
                }

                // The line: drawn between two points that move with the bodies.
                GameObject line = Instantiate(definition.Prefab, transform);
                line.name = $"Rope #{rope.Id}";
                Transform straight = line.transform.Find("Straight");
                if (straight != null) DestroyImmediate(straight.gameObject); // the Build mode look (and its collider)
                PartColorizer.Apply(line, rope.Color);
                line.AddComponent<RopeLine>().Init(AddRopeEnd(bodyA, endA.Anchor), AddRopeEnd(bodyB, endB.Anchor), length, RopeVisual.Thickness);
                ropeObjects.Add(line);
            }

            // Balloons steady everything they are roped to (see Balloon.SetTiedBodies).
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < bodies.Count; i++)
            {
                int root = GroupRoot(i);
                if (!groups.TryGetValue(root, out List<int> members)) groups[root] = members = new List<int>();
                members.Add(i);
            }
            foreach (List<int> members in groups.Values)
            {
                if (members.Count < 2) continue;
                var tied = new Rigidbody[members.Count];
                var balloons = new List<Balloon>();
                for (int k = 0; k < members.Count; k++)
                {
                    tied[k] = bodies[members[k]].Rigidbody;
                    balloons.AddRange(tied[k].GetComponentsInChildren<Balloon>());
                }
                foreach (Balloon balloon in balloons) balloon.SetTiedBodies(tied, balloons.Count);
            }
        }

        private static Transform AddRopeEnd(Body body, Vector3 buildPoint)
        {
            var end = new GameObject("Rope end").transform;
            end.SetParent(body.Root.transform, false);
            end.localPosition = buildPoint;
            return end;
        }

        /// <summary>The balance point (centre of mass) of all the bodies of one machine, in world space.</summary>
        private static Vector3 MachineCentre(List<int> members, List<Body> bodies)
        {
            float totalMass = 0f;
            Vector3 weighted = Vector3.zero;
            foreach (int group in members)
            {
                Rigidbody rb = bodies[group].Rigidbody;
                totalMass += rb.mass;
                weighted += rb.worldCenterOfMass * rb.mass;
            }
            return weighted / totalMass;
        }

        private Machine CreateMachine(List<int> members, List<Body> bodies, WeldResult weld,
            Dictionary<int, GameObject> partObjects, BuildModel model, string name)
        {
            // The seats on this machine. The first one (lowest id) drives it.
            var machineSeats = new List<(int id, Transform seat)>();
            Transform seat = null;
            Body seatBody = bodies[members[0]];
            foreach (int group in members)
            {
                foreach (PlacedPart part in weld.Groups[group])
                {
                    if (!model.Catalog.TryGet(part.PartId, out PartDefinition definition) || definition.Function != PartFunction.Seat) continue;
                    if (!partObjects.TryGetValue(part.Id, out GameObject seatObject)) continue;
                    machineSeats.Add((part.Id, seatObject.transform));
                }
            }
            machineSeats.Sort((a, b) => a.id.CompareTo(b.id));
            if (machineSeats.Count > 0)
            {
                seat = machineSeats[0].seat;
                seatBody = bodies[weld.GroupOf[machineSeats[0].id]];
            }

            // Whole-machine numbers: total mass, balance point, number of wheels.
            float totalMass = 0f;
            int wheelCount = 0;
            foreach (int group in members)
            {
                totalMass += bodies[group].Rigidbody.mass;
                wheelCount += bodies[group].Root.GetComponentsInChildren<RaycastWheel>().Length;
            }
            Vector3 centre = MachineCentre(members, bodies);
            float wheelMassShare = wheelCount > 0 ? totalMass / wheelCount : totalMass;
            Vector3 forward = seat != null ? seat.forward : Vector3.forward;

            var machineBodies = new List<VehicleController>();
            foreach (int group in members)
            {
                bodies[group].Controller.Init(forward, centre, wheelMassShare);
                machineBodies.Add(bodies[group].Controller);
            }

            var machineObject = new GameObject(name);
            machineObject.transform.SetParent(transform, false);
            var machine = machineObject.AddComponent<Machine>();
            machine.Init(machineBodies, machineSeats, seatBody.Controller, controls);
            foreach (var (id, seatTransform) in machineSeats)
            {
                seats[id] = (machine, seatTransform);
                seatIds.Add(id);
            }
            return machine;
        }
    }
}
