using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// How a rope looks in Drive mode: a line between its two tied ends that sags when it is slack
    /// and goes straight when it is pulled tight. (The pulling itself is a joint; see VehicleSpawner.)
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class RopeLine : MonoBehaviour
    {
        private const int Points = 16;

        private LineRenderer line;
        private Transform endA, endB;
        private float length;
        private readonly Vector3[] positions = new Vector3[Points];

        public void Init(Transform a, Transform b, float ropeLength, float thickness)
        {
            endA = a;
            endB = b;
            length = ropeLength;
            line = GetComponent<LineRenderer>();
            line.enabled = true;
            line.useWorldSpace = true;
            line.positionCount = Points;
            line.startWidth = line.endWidth = thickness;
            LateUpdate();
        }

        /// <summary>
        /// How far the middle of a hanging rope drops below the straight line: a slack rope of
        /// <paramref name="ropeLength"/> between two points <paramref name="gap"/> apart.
        /// (A parabola's length is about gap + 8·sag² / (3·gap); solved for the sag.)
        /// </summary>
        public static float Sag(float ropeLength, float gap)
        {
            if (gap >= ropeLength) return 0f;
            if (gap < 0.01f) return ropeLength * 0.5f; // both ends together: it just hangs down
            return Mathf.Sqrt(3f * gap * (ropeLength - gap) / 8f);
        }

        // After the camera and physics have moved everything this frame.
        private void LateUpdate()
        {
            if (line == null) return;
            if (endA == null || endB == null)
            {
                line.enabled = false; // one end's body is gone
                return;
            }
            Vector3 a = endA.position, b = endB.position;
            float sag = Sag(length, Vector3.Distance(a, b));
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                // 4·t·(1-t) is 0 at both ends and 1 in the middle: a simple hanging curve.
                positions[i] = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));
            }
            line.SetPositions(positions);
        }
    }
}
