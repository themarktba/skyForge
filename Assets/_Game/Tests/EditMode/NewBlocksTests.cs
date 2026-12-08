using NUnit.Framework;
using SkyForge.Building;
using SkyForge.Parts;
using SkyForge.Vehicles;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>The Heavy block, the Helium balloon and the Gyroscope.</summary>
    public class NewBlocksTests
    {
        // ---------- Heavy ----------

        [Test]
        public void Heavy_WeightSetting_IsItsMass_AndMovesTheBalancePoint()
        {
            var heavy = ScriptableObject.CreateInstance<PartDefinition>();
            heavy.Configure("heavy", "Heavy", PartCategory.Structure, null, 50f, Vector3Int.one, false, PartFunction.Heavy);
            heavy.SetControls(new[] { new PartSettingDefinition("weight", "Weight", 50f, 10f, 500f, 10f) }, new PartKeyDefinition[0]);
            var block = ScriptableObject.CreateInstance<PartDefinition>();
            block.Configure("block", "Block", PartCategory.Structure, null, 10f, Vector3Int.one);
            var catalog = ScriptableObject.CreateInstance<PartCatalog>();
            catalog.SetParts(new[] { block, heavy });
            try
            {
                var white = new Color32(255, 255, 255, 255);
                var plain = new PlacedPart(1, "block", new Vector3Int(0, 0, 0), 0, white);
                var ballast = new PlacedPart(2, "heavy", new Vector3Int(4, 0, 0), 0, white);
                Assert.AreEqual(50f, MassProperties.PartMass(heavy, ballast), "default weight");

                ballast = ballast.WithConfig(ballast.Config.WithSetting("weight", 190f));
                Assert.AreEqual(190f, MassProperties.PartMass(heavy, ballast));
                Assert.AreEqual(10f, MassProperties.PartMass(block, plain), "other parts keep their own mass");

                MassProperties mass = MassProperties.Compute(new[] { plain, ballast }, catalog);
                Assert.AreEqual(200f, mass.Mass, 0.001f);
                // 10 kg at x = 0.5 and 190 kg at x = 4.5: the balance point is close to the heavy block.
                Assert.AreEqual((10f * 0.5f + 190f * 4.5f) / 200f, mass.CenterOfMass.x, 0.001f);

                ballast = ballast.WithConfig(ballast.Config.WithSetting("weight", 9999f));
                Assert.AreEqual(500f, MassProperties.PartMass(heavy, ballast), "kept within the setting's range");
            }
            finally
            {
                Object.DestroyImmediate(catalog);
                Object.DestroyImmediate(block);
                Object.DestroyImmediate(heavy);
            }
        }

        // ---------- Helium ----------

        [Test]
        public void Helium_FullLiftLow_HalfAtFloatHeight_NoneHighUp()
        {
            Assert.AreEqual(1f, Balloon.LiftFraction(0f, 30f));
            Assert.AreEqual(0.5f, Balloon.LiftFraction(30f, 30f), 0.001f);
            Assert.AreEqual(0f, Balloon.LiftFraction(40f, 30f));
            Assert.Less(Balloon.LiftFraction(31f, 30f), Balloon.LiftFraction(29f, 30f), "fades smoothly");

            // 20 kg of lift holds up 20 kg: the same force as gravity on it.
            Assert.AreEqual(20f * -Physics.gravity.y, Balloon.LiftForce(20f, 0f, 30f), 0.01f);
        }

        [Test]
        public void Helium_Drag_IsCappedForLightBodies()
        {
            // A heavy body gets the full drag it asks for.
            Assert.AreEqual(120f, Balloon.SafeDrag(120f, 100f, 0.02f), 0.001f);
            // A 1 kg balloon on a rope: never more than half of what would stop it in one 0.02 s step (25).
            Assert.AreEqual(25f, Balloon.SafeDrag(120f, 1f, 0.02f), 0.001f);
            // Up / down drag is stronger than sideways, so builds settle but can still be pushed along.
            Assert.Greater(Balloon.UpDownDragPerKg, Balloon.SideDragPerKg);
        }

        // ---------- Gyroscope ----------

        [Test]
        public void Gyro_TargetUp_LevelOrTilted()
        {
            Vector3 level = GyroStabilizer.TargetUp(Vector3.forward, 0f, 0f);
            Assert.Less(Vector3.Angle(level, Vector3.up), 0.01f);

            // Nose up 30°: "up" leans back, away from the nose.
            Vector3 noseUp = GyroStabilizer.TargetUp(Vector3.forward, 30f, 0f);
            Assert.AreEqual(30f, Vector3.Angle(noseUp, Vector3.up), 0.01f);
            Assert.Less(noseUp.z, 0f);

            // Roll right 20°: "up" leans to the right.
            Vector3 rollRight = GyroStabilizer.TargetUp(Vector3.forward, 0f, 20f);
            Assert.AreEqual(20f, Vector3.Angle(rollRight, Vector3.up), 0.01f);
            Assert.Greater(rollRight.x, 0f);

            // The heading the part points at doesn't change the tilt, only its direction.
            Vector3 facingRight = GyroStabilizer.TargetUp(Vector3.right, 30f, 0f);
            Assert.Less(facingRight.x, 0f, "nose up while facing +X leans up back towards -X");
        }

        [Test]
        public void Gyro_PushesBackTowardsTheTarget()
        {
            // Tipped 20° to the right (up leans to +X): it must turn back, i.e. around +Z.
            Vector3 tipped = Quaternion.Euler(0f, 0f, -20f) * Vector3.up;
            Vector3 push = GyroStabilizer.Correction(tipped, Vector3.up, Vector3.zero, 1f, 50f, 10f);
            Assert.Greater(push.z, 0f);
            Assert.AreEqual(0f, push.y, 0.001f);
            // Twice the mass, twice the push.
            Assert.AreEqual(push.z * 2f, GyroStabilizer.Correction(tipped, Vector3.up, Vector3.zero, 1f, 100f, 10f).z, 0.01f);

            // Already level and still: nothing to do.
            Assert.AreEqual(Vector3.zero, GyroStabilizer.Correction(Vector3.up, Vector3.up, Vector3.zero, 1f, 50f, 10f));
            // Strength 0 does nothing.
            Assert.AreEqual(Vector3.zero, GyroStabilizer.Correction(tipped, Vector3.up, Vector3.zero, 0f, 50f, 10f));
        }

        [Test]
        public void Gyro_BrakesTipping_ButNotSteering()
        {
            // Level, but tipping over around X, and turning around Y (steering).
            Vector3 push = GyroStabilizer.Correction(Vector3.up, Vector3.up, new Vector3(2f, 3f, 0f), 1f, 50f, 10f);
            Assert.Less(push.x, 0f, "slows the tipping");
            Assert.AreEqual(0f, push.y, 0.001f, "leaves the steering alone");
        }

        [Test]
        public void Gyro_IsCapped_SoCrashesStillKnockThingsOver()
        {
            Vector3 upsideDownish = Quaternion.Euler(0f, 0f, 170f) * Vector3.up;
            Vector3 strong = GyroStabilizer.Correction(upsideDownish, Vector3.up, new Vector3(0f, 0f, -20f), 1f, 50f, 10f);
            Vector3 stronger = GyroStabilizer.Correction(upsideDownish, Vector3.up, new Vector3(0f, 0f, -20f), 2f, 50f, 10f);
            Assert.LessOrEqual(strong.magnitude, GyroStabilizer.MaxTorquePerKg * 50f + 0.01f);
            Assert.Greater(stronger.magnitude, strong.magnitude, "strength raises the cap");
        }
    }
}
