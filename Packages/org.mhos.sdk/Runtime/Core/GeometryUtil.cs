using UnityEngine;

namespace MHK.Core
{
    /// <summary>Vector helpers. The epsilons are parameters so that every caller keeps its exact results.</summary>
    public static class GeometryUtil
    {
        /// <summary>
        /// Position of the closest point on a segment from 0 to 1, or <paramref name="degenerate"/> when the segment
        /// has no length.
        /// </summary>
        public static float SegmentT(Vector3 p, Vector3 a, Vector3 ab, float lengthSq, float epsilon, float degenerate = 0f) =>
            lengthSq > epsilon ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / lengthSq) : degenerate;

        public static float SegmentT(Vector3 p, Vector3 a, Vector3 ab, float epsilon, float degenerate = 0f) =>
            SegmentT(p, a, ab, ab.sqrMagnitude, epsilon, degenerate);

        public static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b, float epsilon, float degenerate = 0f)
        {
            var ab = b - a;
            return a + ab * SegmentT(p, a, ab, epsilon, degenerate);
        }

        public static float DistanceSqToSegment(Vector3 p, Vector3 a, Vector3 b, float epsilon, float degenerate = 0f) =>
            (p - ClosestOnSegment(p, a, b, epsilon, degenerate)).sqrMagnitude;

        /// <summary>Horizontal direction of a vector, or <paramref name="fallback"/> when it has none.</summary>
        public static Vector3 FlatNormalized(Vector3 v, Vector3 fallback, float minSqr = 1e-6f)
        {
            v.y = 0f;
            return v.sqrMagnitude > minSqr ? v.normalized : fallback;
        }
    }
}
