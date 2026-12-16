using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// How a rope looks in Build mode: a thin straight cord (the "Straight" child, a cylinder) stretched
    /// between its two ends. Its collider lets the Delete / Paint / Configure tools pick the rope.
    /// The ghost preview uses the same object while you pick the second end.
    /// </summary>
    public class RopeVisual : MonoBehaviour
    {
        public const float Thickness = 0.12f;

        /// <summary>Stretches the cord from <paramref name="a"/> to <paramref name="b"/> (world positions).</summary>
        /// <param name="thicknessScale">1 = normal; the highlight draws it a bit thicker.</param>
        public void SetEnds(Vector3 a, Vector3 b, float thicknessScale = 1f)
        {
            Transform straight = transform.Find("Straight");
            if (straight == null) return;
            Vector3 along = b - a;
            float length = Mathf.Max(0.01f, along.magnitude);
            // A Unity cylinder is 2 units tall along its Y axis: scale Y to half the length.
            straight.SetPositionAndRotation((a + b) * 0.5f,
                along.sqrMagnitude > 1e-6f ? Quaternion.FromToRotation(Vector3.up, along) : Quaternion.identity);
            float thickness = Thickness * thicknessScale;
            straight.localScale = new Vector3(thickness, length * 0.5f, thickness);
        }
    }
}
