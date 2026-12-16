using NUnit.Framework;
using SkyForge.Vehicles;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    public class AirWaterTests
    {
        [TestCase(5f, 0f, 0f)]     // well above the water
        [TestCase(0.5f, 0f, 0f)]   // bottom just touching the surface
        [TestCase(0f, 0f, 0.5f)]   // half under
        [TestCase(-0.5f, 0f, 1f)]  // top just at the surface
        [TestCase(-3f, 0f, 1f)]    // deep
        public void SubmergedFraction(float centreY, float surface, float expected)
        {
            Assert.AreEqual(expected, WaterVolume.SubmergedFraction(centreY, surface), 1e-4f);
        }

        [Test]
        public void FlatWing_MovingForward_GetsNoForce()
        {
            Vector3 force = Aero.WingForce(new Vector3(0f, 0f, 20f), Vector3.up, 3f);
            Assert.Less(force.magnitude, 1e-4f);
        }

        [Test]
        public void NoseUpWing_MovingForward_IsPushedUpAndBack()
        {
            Vector3 normal = Quaternion.Euler(-8f, 0f, 0f) * Vector3.up; // tilted nose-up (leading edge at +Z)
            Vector3 force = Aero.WingForce(new Vector3(0f, 0f, 30f), normal, 3f);
            Assert.Greater(force.y, 0f, "lift");
            Assert.Less(force.z, 0f, "drag");
            Assert.Greater(force.y, -force.z * 5f, "much more lift than drag at a small angle");
        }

        [Test]
        public void WingFalling_IsSlowedDown()
        {
            Vector3 force = Aero.WingForce(new Vector3(0f, -10f, 0f), Vector3.up, 3f);
            Assert.AreEqual(300f, force.y, 1e-3f); // 10 m/s through the plate x 10 m/s x 3
        }

        [Test]
        public void TurnArms_DownforceOnTail_LiftsTheNose()
        {
            Aero.TurnArms(new Vector3(0f, 0f, -3f), Vector3.down, Vector3.forward, Vector3.up, out float pitch, out float roll, out float yaw);
            Assert.AreEqual(3f, pitch, 1e-4f);
            Assert.AreEqual(0f, roll, 1e-4f);
            Assert.AreEqual(0f, yaw, 1e-4f);
        }

        [Test]
        public void TurnArms_LiftOnRightWing_RollsLeft()
        {
            Aero.TurnArms(new Vector3(4f, 0f, 0f), Vector3.up, Vector3.forward, Vector3.up, out float pitch, out float roll, out _);
            Assert.AreEqual(4f, roll, 1e-4f);
            Assert.AreEqual(0f, pitch, 1e-4f);
        }

        [Test]
        public void TurnArms_TailPushedRight_SwingsNoseLeft()
        {
            Aero.TurnArms(new Vector3(0f, 0f, -2f), Vector3.right, Vector3.forward, Vector3.up, out _, out _, out float yaw);
            Assert.AreEqual(2f, yaw, 1e-4f);
        }

        // ---- Flaps work out their own job from where they sit ----

        private static Flap MakeFlap(Vector3 position, Quaternion rotation)
        {
            var go = new GameObject("Flap");
            go.transform.SetPositionAndRotation(position, rotation);
            return go.AddComponent<Flap>();
        }

        [Test]
        public void Flap_OnTail_IsAnElevator()
        {
            Flap flap = MakeFlap(new Vector3(0f, 0f, -4f), Quaternion.identity);
            flap.SetupControl(Vector3.zero, Vector3.forward, useKeys: true, useTurn: true, invert: false);
            Assert.AreEqual(Flap.KeyJob.NoseUpDown, flap.KeysDo);
            Assert.AreEqual(-1f, flap.KeySign, "nose up = back edge up = push the tail down");
            Assert.AreEqual(0f, flap.TurnSign, "in the middle: no roll");
            Object.DestroyImmediate(flap.gameObject);
        }

        [Test]
        public void Flaps_OnLeftAndRightWing_RollOppositeWays()
        {
            Flap left = MakeFlap(new Vector3(-4f, 0f, 0f), Quaternion.identity);
            Flap right = MakeFlap(new Vector3(4f, 0f, 0f), Quaternion.identity);
            left.SetupControl(Vector3.zero, Vector3.forward, true, true, false);
            right.SetupControl(Vector3.zero, Vector3.forward, true, true, false);
            Assert.AreEqual(1f, right.TurnSign, "turn left = right flap down = right wing up");
            Assert.AreEqual(-1f, left.TurnSign);
            Assert.AreEqual(Flap.KeyJob.Tilt, left.KeysDo, "level with the balance point: the keys just tilt it");
            Assert.AreEqual(-1f, left.KeySign, "first key lifts the back edge");
            Object.DestroyImmediate(left.gameObject);
            Object.DestroyImmediate(right.gameObject);
        }

        [Test]
        public void Flap_StandingUpOnTail_IsARudder_AndReverseFlipsIt()
        {
            Quaternion upright = Quaternion.Euler(0f, 0f, 90f); // flat side facing sideways
            Flap fin = MakeFlap(new Vector3(0f, 0f, -4f), upright);
            fin.SetupControl(Vector3.zero, Vector3.forward, true, true, false);
            Assert.AreEqual(Flap.KeyJob.NoseRightLeft, fin.KeysDo);
            Assert.AreNotEqual(0f, fin.TurnSign);
            Assert.AreEqual(-fin.TurnSign, fin.KeySign, "first key (nose right) tilts it the opposite way to A (turn left)");
            float normal = fin.TurnSign;
            fin.SetupControl(Vector3.zero, Vector3.forward, true, true, invert: true);
            Assert.AreEqual(-normal, fin.TurnSign);
            Object.DestroyImmediate(fin.gameObject);
        }

        [Test]
        public void Flap_FacingSideways_DoesNothing()
        {
            Flap flap = MakeFlap(new Vector3(0f, 0f, -4f), Quaternion.Euler(0f, 90f, 0f));
            flap.SetupControl(Vector3.zero, Vector3.forward, true, true, false);
            Assert.AreEqual(Flap.KeyJob.Tilt, flap.KeysDo, "no air over it, but the keys still move it");
            Assert.AreEqual(0f, flap.TurnSign);
            Object.DestroyImmediate(flap.gameObject);
        }

        [Test]
        public void Flap_WithKeysOff_IgnoresThem()
        {
            Flap flap = MakeFlap(new Vector3(0f, 0f, -4f), Quaternion.identity);
            flap.SetupControl(Vector3.zero, Vector3.forward, useKeys: false, useTurn: true, invert: false);
            Assert.AreEqual(Flap.KeyJob.None, flap.KeysDo);
            Assert.AreEqual(0f, flap.KeySign);
            Object.DestroyImmediate(flap.gameObject);
        }

        [Test]
        public void PropellerThrust_FadesWithSpeed_AndReverseIsWeaker()
        {
            Assert.AreEqual(1000f, Aero.PropellerThrust(1000f, 1f, 0f, 40f), 1e-3f);
            Assert.AreEqual(500f, Aero.PropellerThrust(1000f, 1f, 20f, 40f), 1e-3f);
            Assert.AreEqual(0f, Aero.PropellerThrust(1000f, 1f, 50f, 40f), 1e-3f);
            Assert.AreEqual(-500f, Aero.PropellerThrust(1000f, -1f, 0f, 40f), 1e-3f);
            Assert.AreEqual(0f, Aero.PropellerThrust(1000f, 0f, 10f, 40f));
        }
    }
}
