using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>Role of a racing-line node.</summary>
    [Flags]
    public enum TrackNodeFlags
    {
        None = 0,
        /// <summary>The start and finish line, which is always the first node of the main line.</summary>
        Finish = 1 << 0,
        /// <summary>Karts must pass all checkpoints in order for a lap to count.</summary>
        Checkpoint = 1 << 1,
    }

    /// <summary>Racing line of a track. Put it below the Track Runtime object, with the first node of the main line on the finish line.</summary>
    [AddComponentMenu("MHK/Track/Track Path")]
    public class TrackPath : MonoBehaviour
    {
        /// <summary>One point of the line.</summary>
        [Serializable]
        public struct Node
        {
            [Tooltip("Position of the node relative to this object.")]
            public Vector3 position;
            [Tooltip("Width of the road at this node in metres.")]
            public float width;
            [Tooltip("Marks the finish line or a checkpoint. The finish is always the first node of the main line.")]
            public TrackNodeFlags flags;
        }

        [Tooltip("On for the main racing line, which is a loop. Off for an alternative route, which starts and ends on the main line.")]
        public bool closed = true;
        [Tooltip("Points of the line in driving direction.")]
        [SerializeField] List<Node> nodes = new();

        /// <summary>Road width in metres of a path without nodes.</summary>
        public const float DefaultWidth = 8f;
        /// <summary>How much more height differences count than horizontal ones, so roads above each other stay apart.</summary>
        public const float HeightWeight = 2.5f;
        const int SearchRadius = 12;
        const float MinLength = 0.001f;

        Vector3[] worldPos;
        float[] cumulative;
        float[] checkpointDistances;
        float length;
        Bounds worldBounds;
        Vector3 finishNormal;
        bool baked;

        public int Count => nodes.Count;
        public float Length { get { Bake(); return length; } }
        public IReadOnlyList<Node> Nodes => nodes;
        /// <summary>World bounds of the nodes, without the road width.</summary>
        public Bounds WorldBounds { get { Bake(); return worldBounds; } }
        int SegmentCount => closed ? nodes.Count : Mathf.Max(0, nodes.Count - 1);

        public int CheckpointCount { get { Bake(); return checkpointDistances.Length; } }

        /// <summary>Horizontal driving direction at the finish line.</summary>
        public Vector3 FinishNormal { get { Bake(); return finishNormal; } }

        /// <summary>Distance in metres from the finish line.</summary>
        public float GetCheckpointDistance(int index)
        {
            Bake();
            return checkpointDistances[index];
        }

        public void SetNodes(IEnumerable<Node> newNodes)
        {
            nodes = new List<Node>(newNodes);
            baked = false;
        }

        public void SetNode(int index, Node node)
        {
            nodes[index] = node;
            baked = false;
        }

        public void InsertNode(int index, Node node)
        {
            nodes.Insert(index, node);
            baked = false;
        }

        public void RemoveNode(int index)
        {
            nodes.RemoveAt(index);
            baked = false;
        }

        /// <summary>Call this after nodes were edited through serialization or undo.</summary>
        public void Invalidate() => baked = false;

        void OnValidate()
        {
            baked = false;
#if UNITY_EDITOR
            TrackRuntime.MarkLinesEdited();
#endif
        }

#if UNITY_EDITOR
        void Reset()
        {
            var runtime = GetComponentInParent<TrackRuntime>(true);
            var main = runtime != null ? runtime.MainPath : null;
            closed = main == null || main == this;
        }
#endif

        void Bake()
        {
            if (baked && worldPos != null && worldPos.Length == nodes.Count) return;
            var n = nodes.Count;
            worldPos = new Vector3[n];
            cumulative = new float[n + 1];
            for (var i = 0; i < n; i++) worldPos[i] = transform.TransformPoint(nodes[i].position);
            BakeDistances(n);
            worldBounds = new Bounds(n > 0 ? worldPos[0] : transform.position, Vector3.zero);
            for (var i = 1; i < n; i++) worldBounds.Encapsulate(worldPos[i]);
            finishNormal = n >= 2 ? worldPos[1] - worldPos[closed && n >= 3 ? n - 1 : 0] : transform.forward;
            finishNormal.y = 0f;
            finishNormal = finishNormal.sqrMagnitude > 1e-8f ? finishNormal.normalized : Vector3.forward;
            baked = true;
        }

        void BakeDistances(int n)
        {
            var acc = 0f;
            var checkpoints = 0;
            for (var i = 0; i < n; i++)
            {
                cumulative[i] = acc;
                if (closed || i < n - 1) acc += Vector3.Distance(worldPos[i], worldPos[(i + 1) % n]);
                if ((nodes[i].flags & TrackNodeFlags.Checkpoint) != 0) checkpoints++;
            }
            cumulative[n] = acc;
            length = Mathf.Max(acc, MinLength);
            checkpointDistances = new float[checkpoints];
            for (int i = 0, k = 0; i < n; i++)
                if ((nodes[i].flags & TrackNodeFlags.Checkpoint) != 0) checkpointDistances[k++] = cumulative[i];
        }

        public Vector3 GetNodePosition(int i)
        {
            Bake();
            return worldPos[Wrap(i)];
        }

        public float GetNodeWidth(int i) => nodes.Count == 0 ? DefaultWidth : Mathf.Max(1f, nodes[Wrap(i)].width);

        public TrackNodeFlags GetNodeFlags(int i) => nodes.Count == 0 ? TrackNodeFlags.None : nodes[Wrap(i)].flags;

        public float GetNodeDistance(int i)
        {
            Bake();
            return cumulative[Wrap(i)];
        }

        /// <summary>Wraps a node index around a closed path and clamps it to the ends of an open one.</summary>
        public int Wrap(int i)
        {
            var n = nodes.Count;
            if (n == 0) return 0;
            return closed ? ((i % n) + n) % n : Mathf.Clamp(i, 0, n - 1);
        }

        /// <summary>Wraps a distance around a closed path and clamps it to the ends of an open one.</summary>
        public float WrapDistance(float d)
        {
            var l = Length;
            if (!closed) return Mathf.Clamp(d, 0f, l);
            d %= l;
            return d < 0 ? d + l : d;
        }

        /// <summary>World position at a distance in metres from the first node.</summary>
        public Vector3 GetPoint(float d)
        {
            Bake();
            if (nodes.Count == 0) return transform.position;
            if (nodes.Count == 1) return worldPos[0];
            SegmentParameter(d, out var i, out var t);
            return Vector3.Lerp(worldPos[i], worldPos[(i + 1) % nodes.Count], t);
        }

        public float GetWidth(float d)
        {
            Bake();
            if (nodes.Count == 0) return DefaultWidth;
            if (nodes.Count == 1) return GetNodeWidth(0);
            SegmentParameter(d, out var i, out var t);
            return Mathf.Lerp(GetNodeWidth(i), GetNodeWidth(i + 1), t);
        }

        void SegmentParameter(float d, out int segment, out float t)
        {
            d = WrapDistance(d);
            segment = FindSegment(d);
            var segLen = cumulative[segment + 1] - cumulative[segment];
            t = segLen > 1e-5f ? Mathf.Clamp01((d - cumulative[segment]) / segLen) : 0f;
        }

        /// <summary>Driving direction, measured between points <paramref name="smoothing"/> metres to either side.</summary>
        public Vector3 GetTangent(float d, float smoothing = 2f)
        {
            if (!closed) d = Mathf.Clamp(d, smoothing, Mathf.Max(smoothing, Length - smoothing));
            var a = GetPoint(d - smoothing);
            var b = GetPoint(d + smoothing);
            var t = b - a;
            return t.sqrMagnitude > 1e-6f ? t.normalized : transform.forward;
        }

        /// <summary>Horizontal driving direction, or world forward where the line is vertical.</summary>
        public Vector3 GetFlatTangent(float d, float smoothing = 2f)
        {
            var t = GetTangent(d, smoothing);
            var flat = new Vector3(t.x, 0f, t.z).normalized;
            return flat.sqrMagnitude < 0.01f ? Vector3.forward : flat;
        }

        /// <summary>Horizontal direction to the right of a tangent, or world right when the tangent is nearly vertical.</summary>
        public static Vector3 RightOf(Vector3 tangent, float minSqrMagnitude = 1e-8f)
        {
            var side = new Vector3(tangent.z, 0f, -tangent.x);
            return side.sqrMagnitude > minSqrMagnitude ? side.normalized : Vector3.right;
        }

        public Vector3 GetRight(float d, float smoothing = 2f) => RightOf(GetTangent(d, smoothing));

        /// <summary>Position across the road, from 0 at the left edge to 1 at the right. It goes past both beside the road.</summary>
        public float GetRoadLane(Vector3 worldPosition, float d, float width) =>
            0.5f + Vector3.Dot(worldPosition - GetPoint(d), GetRight(d)) / width;

        /// <summary>Horizontal distance in metres from the finish line. It is positive past the line.</summary>
        public float SignedDistanceToFinish(Vector3 worldPosition)
        {
            Bake();
            if (nodes.Count == 0) return 0f;
            var d = worldPosition - worldPos[0];
            return d.x * finishNormal.x + d.z * finishNormal.z;
        }

        /// <summary>Segment at a distance, for use as the hint of <see cref="Project(Vector3, ref int, out float)"/>. It is -1 without segments.</summary>
        public int SegmentAt(float d)
        {
            Bake();
            return nodes.Count < 2 ? -1 : FindSegment(WrapDistance(d));
        }

        int FindSegment(float d)
        {
            int lo = 0, hi = SegmentCount - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) >> 1;
                if (cumulative[mid] <= d) lo = mid; else hi = mid - 1;
            }
            return Mathf.Max(0, lo);
        }

        /// <summary>
        /// Distance along the line of the point nearest to a position. With a valid hint only the segments around it are
        /// searched, which keeps the result off parallel roads. Pass -1 to search the whole line.
        /// </summary>
        public float Project(Vector3 worldPosition, ref int hintSegment, out float lateralDistance)
            => Project(worldPosition, ref hintSegment, out lateralDistance, out _);

        /// <summary>Also returns a score to compare paths with. It is the distance to the line weighted by <see cref="HeightWeight"/>.</summary>
        public float Project(Vector3 worldPosition, ref int hintSegment, out float lateralDistance, out float score)
            => Track(worldPosition, ref hintSegment, float.NaN, 0f, out lateralDistance, out score);

        public float Project(Vector3 worldPosition)
        {
            var hint = -1;
            return Project(worldPosition, ref hint, out _);
        }

        /// <summary>
        /// Projection for a moving object. Points more than <paramref name="allowance"/> metres from the previous distance
        /// count as worse, so the result does not jump to the other side of a hairpin. Pass NaN to ignore the previous distance.
        /// </summary>
        public float Track(Vector3 worldPosition, ref int hintSegment, float previousDistance, float allowance,
            out float lateralDistance, out float score)
        {
            Bake();
            var segs = SegmentCount;
            lateralDistance = 0f;
            score = float.MaxValue;
            if (nodes.Count < 2 || segs < 1) return 0f;
            var follow = !float.IsNaN(previousDistance);
            var best = float.MaxValue;
            var bestD = 0f;
            var bestSeg = 0;
            SearchWindow(hintSegment, segs, out var from, out var to);
            for (var k = from; k <= to; k++)
            {
                var i = closed ? Wrap(k) : k;
                var p = ClosestOnSegment(i, worldPosition, out var t, out var lenSq);
                var diff = worldPosition - p;
                diff.y *= HeightWeight;
                var dist = diff.sqrMagnitude;
                var d = cumulative[i] + Mathf.Sqrt(lenSq) * t;
                var cost = follow ? dist + FollowPenalty(previousDistance, d, allowance) : dist;
                if (!(cost < best)) continue;
                best = cost;
                bestSeg = i;
                bestD = d;
                score = Mathf.Sqrt(dist);
                lateralDistance = Vector3.Distance(new Vector3(worldPosition.x, 0, worldPosition.z), new Vector3(p.x, 0, p.z));
            }
            hintSegment = bestSeg;
            return bestD;
        }

        void SearchWindow(int hint, int segs, out int from, out int to)
        {
            var full = hint < 0 || hint >= segs || SearchRadius * 2 + 1 >= segs;
            from = full ? 0 : hint - SearchRadius;
            to = full ? segs - 1 : hint + SearchRadius;
            if (closed) return;
            from = Mathf.Max(0, from);
            to = Mathf.Min(segs - 1, to);
        }

        Vector3 ClosestOnSegment(int i, Vector3 worldPosition, out float t, out float lenSq)
        {
            var a = worldPos[i];
            var ab = worldPos[(i + 1) % nodes.Count] - a;
            lenSq = ab.sqrMagnitude;
            t = lenSq > 1e-6f ? Mathf.Clamp01(Vector3.Dot(worldPosition - a, ab) / lenSq) : 0f;
            return a + ab * t;
        }

        float FollowPenalty(float previousDistance, float d, float allowance)
        {
            var excess = Mathf.Abs(Delta(previousDistance, d)) - allowance;
            return excess > 0f ? excess * excess : 0f;
        }

        /// <summary>Signed distance between two points on the line, the shorter way round on a closed path.</summary>
        public float Delta(float from, float to)
        {
            var d = to - from;
            if (!closed) return d;
            var l = Length;
            if (d > l * 0.5f) d -= l;
            else if (d < -l * 0.5f) d += l;
            return d;
        }

#if UNITY_EDITOR
        public void DrawGizmoLines()
        {
            baked = false;
            Bake();
            var n = nodes.Count;
            for (var i = 0; i < n; i++)
            {
                var a = worldPos[i];
                if (closed || i < n - 1)
                {
                    Gizmos.color = closed ? Color.yellow : Color.cyan;
                    Gizmos.DrawLine(a, worldPos[(i + 1) % n]);
                }
                var flags = nodes[i].flags;
                if (flags == TrackNodeFlags.None) continue;
                var dir = closed && i == 0 ? finishNormal : GetTangent(cumulative[i], 3f);
                var side = RightOf(dir) * (GetNodeWidth(i) * 0.6f);
                Gizmos.color = (flags & TrackNodeFlags.Finish) != 0 ? Color.white : Color.magenta;
                Gizmos.DrawLine(a - side + Vector3.up * 0.5f, a + side + Vector3.up * 0.5f);
            }
        }
#endif
    }
}
