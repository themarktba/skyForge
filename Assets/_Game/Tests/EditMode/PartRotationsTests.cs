using NUnit.Framework;
using SkyForge.Building;
using UnityEngine;

namespace SkyForge.Tests
{
    public class PartRotationsTests
    {
        [Test]
        public void IndexZero_IsIdentity()
        {
            Assert.AreEqual(1f, Mathf.Abs(Quaternion.Dot(Quaternion.identity, PartRotations.ToQuaternion(0))), 1e-4f);
        }

        [Test]
        public void Table_Has24DistinctRotations()
        {
            for (byte i = 0; i < PartRotations.Count; i++)
            for (byte j = (byte)(i + 1); j < PartRotations.Count; j++)
            {
                float dot = Mathf.Abs(Quaternion.Dot(PartRotations.ToQuaternion(i), PartRotations.ToQuaternion(j)));
                Assert.Less(dot, 0.999f, $"rotations {i} and {j} are the same");
            }
        }

        [Test]
        public void FromQuaternion_RoundTrips()
        {
            for (byte i = 0; i < PartRotations.Count; i++)
            {
                Assert.AreEqual(i, PartRotations.FromQuaternion(PartRotations.ToQuaternion(i)));
            }
        }

        [TestCase(0f, 1f, 0f)]
        [TestCase(1f, 0f, 0f)]
        [TestCase(0f, 0f, -1f)]
        public void FourQuarterTurns_ReturnToStart(float x, float y, float z)
        {
            var axis = new Vector3(x, y, z);
            for (byte start = 0; start < PartRotations.Count; start++)
            {
                byte r = start;
                for (int i = 0; i < 4; i++) r = PartRotations.Rotate(r, axis);
                Assert.AreEqual(start, r);
                Assert.AreEqual(start, PartRotations.Rotate(PartRotations.Rotate(start, axis), axis, -1));
            }
        }

        [Test]
        public void SnapToAxis_PrefersUpOnSlopes()
        {
            Assert.AreEqual(Vector3Int.up, BuildGrid.SnapToAxis(new Vector3(0f, 0.7071f, -0.7071f)));
            Assert.AreEqual(Vector3Int.right, BuildGrid.SnapToAxis(new Vector3(0.9f, 0.1f, 0.2f)));
            Assert.AreEqual(new Vector3Int(0, 0, -1), BuildGrid.SnapToAxis(new Vector3(0.1f, -0.2f, -0.9f)));
        }
    }
}
