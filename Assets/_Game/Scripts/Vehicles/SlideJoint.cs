using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Shared set-up for the piston and the spring: a <see cref="ConfigurableJoint"/> that lets the body on a
    /// part's top face slide only straight along the part's up axis (no turning, no sideways), plus the
    /// "stretchy" look between the part and its moving plate.
    /// </summary>
    public static class SlideJoint
    {
        /// <summary>
        /// Joins <paramref name="attached"/> to <paramref name="baseBody"/> so it slides along
        /// <paramref name="part"/>'s up axis, between <paramref name="min"/> and <paramref name="max"/> metres
        /// from where it was built (e.g. 0..2 for a 2 m piston, -0.3..0.3 for a spring).
        /// Use <see cref="Offset"/> to turn a slide position into the joint's own numbers.
        /// </summary>
        public static ConfigurableJoint Create(Transform part, Rigidbody attached, Rigidbody baseBody, float min, float max)
        {
            Vector3 pivot = part.position + part.up * 0.5f; // the middle of the top face
            float middle = (min + max) * 0.5f;

            var joint = attached.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = baseBody;
            joint.autoConfigureConnectedAnchor = false;
            // The joint's own X axis = the slide direction.
            joint.axis = attached.transform.InverseTransformDirection(part.up);
            joint.secondaryAxis = attached.transform.InverseTransformDirection(part.forward);
            joint.anchor = attached.transform.InverseTransformPoint(pivot);
            // The joint measures from the middle of the range, so the limit can be "± half the range".
            joint.connectedAnchor = baseBody.transform.InverseTransformPoint(pivot + part.up * middle);

            joint.xMotion = ConfigurableJointMotion.Limited;
            joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Locked;
            float half = (max - min) * 0.5f;
            joint.linearLimit = new SoftJointLimit { limit = half, contactDistance = Mathf.Min(0.05f, half * 0.5f) };
            joint.enableCollision = false; // the two sides touch; they mustn't push each other apart
            return joint;
        }

        /// <summary>
        /// The joint drive's target for slide position <paramref name="position"/> (metres from where it was built).
        /// Unity's drive target points the opposite way to the joint axis, hence the minus.
        /// </summary>
        public static Vector3 Target(float position, float min, float max)
        {
            return new Vector3(-(position - (min + max) * 0.5f), 0f, 0f);
        }

        /// <summary>
        /// How far the moving plate is from where it was built, along the part's up axis (metres).
        /// </summary>
        public static float Offset(Transform part, Transform plate, float builtHeight)
        {
            return part.InverseTransformPoint(plate.position).y - builtHeight;
        }

        /// <summary>
        /// Stretches <paramref name="stretch"/> (a container whose bottom is at its own origin) so its top
        /// reaches the moving plate. <paramref name="builtLength"/> is its length as built.
        /// </summary>
        public static void StretchTo(Transform stretch, Transform part, Transform plate, float builtLength)
        {
            if (stretch == null || plate == null) return;
            float top = part.InverseTransformPoint(plate.position).y;
            float length = Mathf.Max(0.01f, top - stretch.localPosition.y);
            Vector3 scale = stretch.localScale;
            scale.y = length / builtLength;
            stretch.localScale = scale;
        }
    }
}
