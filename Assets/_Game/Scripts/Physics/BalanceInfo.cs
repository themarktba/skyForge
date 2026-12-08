using System.Collections.Generic;
using SkyForge.Building;
using SkyForge.Parts;
using UnityEngine;

namespace SkyForge.VehiclePhysics
{
    /// <summary>How a plane's lift sits compared to its weight. See <see cref="BalanceInfo.Rating"/>.</summary>
    public enum LiftBalance
    {
        NoLift,      // no wings or flaps (facing forward, flat side up)
        Ahead,       // lift in front of the balance point: the nose pitches up by itself and the plane flips
        Good,        // lift a little behind: stable, and the tail flaps can still lift the nose
        FarBehind,   // lift far behind: very stable, but hard to lift the nose for take-off
        // Balloons only (no wings): where they pull compared to the weight.
        BalloonsAbove,  // above the balance point: hangs upright, like a hot-air balloon basket
        BalloonsBeside, // off to one side: the build tips over towards the other side
        BalloonsBelow,  // below the balance point: it turns upside down to get the balloons on top
    }

    /// <summary>
    /// The two points that decide whether a plane flies straight:
    ///   - the centre of mass (the balance point): where gravity pulls,
    ///   - the centre of lift: the average spot where the wings and flaps push up.
    /// Like a seesaw: if the lift pushes up in front of the balance point, the nose tips up;
    /// a little behind it, the plane stays level and steady.
    /// Balloons (Helium blocks) count too: they pull up whatever the speed.
    /// </summary>
    public readonly struct BalanceInfo
    {
        /// <summary>Lift this far (metres) or more behind the balance point counts as "far behind".</summary>
        public const float FarBehindDistance = 1f;
        /// <summary>Lift must be at least this far behind to count as good (just level is still twitchy).</summary>
        public const float MinBehindDistance = 0.1f;
        /// <summary>
        /// About how many kg one wing (at Lift 1x) holds up at take-off speed (~70 km/h), so wings and
        /// balloons can be weighed against each other.
        /// </summary>
        public const float WingKgAtFlyingSpeed = 10f;
        /// <summary>Balloons pulling further than this (metres) to the side of the balance point tip the build.</summary>
        public const float BalloonSideLimit = 0.5f;

        public readonly float Mass;
        public readonly Vector3 CentreOfMass;
        public readonly bool HasLift;
        /// <summary>True if there are wings or flaps (then the rating is about flying).</summary>
        public readonly bool HasWings;
        /// <summary>How many kg the balloons hold up (at any speed, below their float height).</summary>
        public readonly float BalloonLiftKg;
        /// <summary>About how many kg the wings and flaps hold up at take-off speed (~70 km/h).</summary>
        public readonly float WingLiftKg;
        /// <summary>Everything together, in kg.</summary>
        public float TotalLiftKg => BalloonLiftKg + WingLiftKg;
        public readonly Vector3 CentreOfLift;
        /// <summary>The build's forward (the driver's seat facing, or +Z without a seat).</summary>
        public readonly Vector3 Forward;
        /// <summary>How far (metres) the lift is behind the balance point. Negative = in front of it.</summary>
        public readonly float LiftBehind;
        public readonly LiftBalance Rating;

        public bool HasParts => Mass > 0f;

        private BalanceInfo(float mass, Vector3 centreOfMass, bool hasLift, bool hasWings, Vector3 centreOfLift, Vector3 forward,
            float balloonLiftKg, float wingLiftKg)
        {
            Mass = mass;
            BalloonLiftKg = balloonLiftKg;
            WingLiftKg = wingLiftKg;
            CentreOfMass = centreOfMass;
            HasLift = hasLift;
            HasWings = hasWings;
            CentreOfLift = centreOfLift;
            Forward = forward;
            LiftBehind = hasLift ? Vector3.Dot(centreOfMass - centreOfLift, forward) : 0f;
            if (!hasLift) Rating = LiftBalance.NoLift;
            else if (hasWings)
            {
                Rating = LiftBehind < MinBehindDistance ? LiftBalance.Ahead
                    : LiftBehind > FarBehindDistance ? LiftBalance.FarBehind
                    : LiftBalance.Good;
            }
            else
            {
                Vector3 offset = centreOfLift - centreOfMass;
                float sideways = new Vector2(offset.x, offset.z).magnitude;
                Rating = sideways > BalloonSideLimit ? LiftBalance.BalloonsBeside
                    : offset.y > 0.05f ? LiftBalance.BalloonsAbove
                    : LiftBalance.BalloonsBelow;
            }
        }

        public static BalanceInfo Compute(IEnumerable<PlacedPart> parts, PartCatalog catalog)
        {
            MassProperties mass = MassProperties.Compute(parts, catalog);
            Vector3 forward = FindForward(parts, catalog);

            // Centre of lift: the average position of everything that pulls up, each weighted by how many kg
            // it holds up. Balloons: their Lift setting. Wings and flaps: their Lift setting at flying speed.
            // Flaps count too: they lift as soon as the plane tips nose-up, and that is what keeps it steady
            // (a tail far back pulls this point back). Only surfaces lying flat side up and facing forward
            // count (upside-down or backwards wings push down; standing ones push sideways).
            float totalLift = 0f, balloonLift = 0f;
            bool hasWings = false;
            Vector3 weighted = Vector3.zero;
            var cells = new List<Vector3Int>();
            foreach (PlacedPart part in parts)
            {
                if (!catalog.TryGet(part.PartId, out PartDefinition definition)) continue;
                if (definition.Function == PartFunction.Helium)
                {
                    float pull = part.Config.GetFloat(definition, "lift");
                    totalLift += pull;
                    balloonLift += pull;
                    weighted += MassProperties.PartCenter(definition, part, cells) * pull;
                    continue;
                }
                if (definition.Function != PartFunction.Wing && definition.Function != PartFunction.Flap) continue;
                Quaternion rotation = PartRotations.ToQuaternion(part.Rotation);
                bool flatSideUp = Vector3.Dot(rotation * Vector3.up, Vector3.up) > 0.7f;
                bool facingForward = Vector3.Dot(rotation * Vector3.forward, forward) > 0.5f;
                if (!flatSideUp || !facingForward) continue;

                float lift = part.Config.GetFloat(definition, "lift") * WingKgAtFlyingSpeed;
                hasWings = true;
                totalLift += lift;
                weighted += MassProperties.PartCenter(definition, part, cells) * lift;
            }

            bool hasLift = totalLift > 0f;
            return new BalanceInfo(mass.Mass, mass.CenterOfMass, hasLift, hasWings, hasLift ? weighted / totalLift : Vector3.zero, forward,
                balloonLift, totalLift - balloonLift);
        }

        /// <summary>The driver's seat (lowest id, like in Drive mode) decides which way is forward.</summary>
        private static Vector3 FindForward(IEnumerable<PlacedPart> parts, PartCatalog catalog)
        {
            int seatId = 0;
            Vector3 forward = Vector3.forward;
            foreach (PlacedPart part in parts)
            {
                if (!catalog.TryGet(part.PartId, out PartDefinition definition) || definition.Function != PartFunction.Seat) continue;
                if (seatId != 0 && part.Id > seatId) continue;
                seatId = part.Id;
                forward = PartRotations.ToQuaternion(part.Rotation) * Vector3.forward;
            }
            forward.y = 0f;
            return forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized;
        }
    }
}
