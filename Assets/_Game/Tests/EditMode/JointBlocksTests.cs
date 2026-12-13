using NUnit.Framework;
using SkyForge.Vehicles;
using SkyForge.VehiclePhysics;
using UnityEngine;

namespace SkyForge.Tests
{
    /// <summary>Disconnector, piston and spring: the welding rules and the maths behind them.</summary>
    public class JointBlocksTests
    {
        [TestCase(TestParts.Disconnector)]
        [TestCase(TestParts.Piston)]
        [TestCase(TestParts.Spring)]
        public void JointBlock_SplitsAtItsTopFace(string jointPart)
        {
            var model = TestParts.CreateModel();
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 0, 0)));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 1, 0), jointPart));
            model.TryAdd(TestParts.NewPart(model, new Vector3Int(0, 2, 0)));

            WeldResult weld = PartConnectivity.Weld(model);
            Assert.AreEqual(2, weld.Groups.Count, "the block on top is its own body");
            Assert.AreEqual(1, weld.Joints.Count, "joined to the rest by the joint part");
            Assert.AreEqual(2, weld.Groups[weld.Joints[0].BaseGroup].Count, "the joint part stays with the block below it");
        }

        [Test]
        public void Piston_TargetMovesAtItsSpeed_AndStopsAtTheEnds()
        {
            float target = 0f;
            target = Piston.StepTarget(target, true, 2f, 1f, 0.5f);
            Assert.AreEqual(0.5f, target, 0.0001f, "1 m/s for half a second");
            for (int i = 0; i < 10; i++) target = Piston.StepTarget(target, true, 2f, 1f, 0.5f);
            Assert.AreEqual(2f, target, 0.0001f, "never further than its length");
            for (int i = 0; i < 10; i++) target = Piston.StepTarget(target, false, 2f, 1f, 0.5f);
            Assert.AreEqual(0f, target, 0.0001f, "back in");
        }

        [Test]
        public void Piston_EachPress_SwitchesOutAndIn()
        {
            var go = new GameObject("piston");
            try
            {
                var piston = go.AddComponent<Piston>(); // "hold" is off until Init says otherwise
                piston.SetKey(true);
                Assert.IsTrue(piston.Extending, "first press: out");
                piston.SetKey(true);
                Assert.IsTrue(piston.Extending, "holding the key doesn't switch again");
                piston.SetKey(false);
                piston.SetKey(true);
                Assert.IsFalse(piston.Extending, "second press: in");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Disconnector_LetsGoOnPress()
        {
            var go = new GameObject("disconnector");
            try
            {
                var disconnector = go.AddComponent<Disconnector>();
                disconnector.SetKey(false);
                Assert.IsFalse(disconnector.Released);
                disconnector.SetKey(true);
                Assert.IsTrue(disconnector.Released);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Spring_HoldingItsShare_SquashesPartOfItsTravel()
        {
            // 100 kg on a spring with 0.25 m of travel, at 1x: it sits 40% (0.1 m) squashed.
            float k = SuspensionSpring.StiffnessFor(100f, 0.25f, 1f);
            Assert.AreEqual(SuspensionSpring.RestSquash * 0.25f, 100f * -Physics.gravity.y / k, 0.0001f);
            Assert.AreEqual(2f * k, SuspensionSpring.StiffnessFor(100f, 0.25f, 2f), 0.01f, "2x is twice as stiff");

            Assert.AreEqual(0f, SuspensionSpring.DampingFor(k, 100f, 0f), "0x: no damping");
            Assert.Greater(SuspensionSpring.DampingFor(k, 100f, 2f), SuspensionSpring.DampingFor(k, 100f, 1f));
        }

        [Test]
        public void SlideJoint_TargetIsMeasuredFromTheMiddle()
        {
            // A 2 m piston: the joint's zero is at 1 m out, and its target points the other way.
            Assert.AreEqual(0f, SlideJoint.Target(1f, 0f, 2f).x, 0.0001f);
            Assert.AreEqual(-1f, SlideJoint.Target(2f, 0f, 2f).x, 0.0001f);
            Assert.AreEqual(1f, SlideJoint.Target(0f, 0f, 2f).x, 0.0001f);
        }
    }
}
