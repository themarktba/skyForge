using NUnit.Framework;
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
