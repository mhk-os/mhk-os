using System.Collections.Generic;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Splits the main line into separate minimap pages at portals that lead both ways. Create it after the track variant
    /// was applied.
    /// </summary>
    public sealed class TrackMinimap
    {
        const float PlaneTolerance = 0.001f;

        readonly struct Cut
        {
            public readonly float node, distance;

            public Cut(TrackPath path, int edge, float fraction)
            {
                node = edge + fraction;
                var next = edge + 1 == path.Count ? path.Length : path.GetNodeDistance(edge + 1);
                distance = Mathf.Lerp(path.GetNodeDistance(edge), next, fraction);
            }
        }

        readonly TrackPath path;
        readonly List<(Cut entry, Cut exit)> transfers;
        readonly Bounds[] bounds;

        /// <summary>Number of pages, in lap order. The first one contains the finish line and the grid.</summary>
        public int SegmentCount => transfers?.Count ?? 1;

        /// <summary>True when there is a single page whose last point joins its first.</summary>
        public bool Closed => transfers == null;

        /// <summary>Create a new map when the nodes or portals change.</summary>
        public TrackMinimap(TrackPath main, IReadOnlyList<TrackZone> portals)
        {
            path = main;
            for (var i = 0; i < portals.Count; i++)
            {
                var gate = portals[i];
                if (!FindCut(gate, false, out var entry)) continue;
                for (var j = 0; j < portals.Count; j++)
                {
                    var other = portals[j];
                    if (i == j || !LinksTo(gate, other) || !LinksTo(other, gate)) continue;
                    if (!FindCut(other, true, out var exit) || exit.node <= entry.node) continue;
                    transfers ??= new();
                    transfers.Add((entry, exit));
                    break;
                }
            }
            if (Closed) return;
            transfers.Sort((a, b) => a.entry.node.CompareTo(b.entry.node));
            bounds = new Bounds[2 * SegmentCount];
            for (var i = 0; i < SegmentCount; i++)
            {
                var transfer = transfers[i];
                bounds[2 * i] = LineBounds(Start(i), transfer.entry.node);
                bounds[2 * i + 1] = LineBounds(transfer.entry.node, transfer.exit.node);
            }
        }

        static bool LinksTo(TrackZone gate, TrackZone other) =>
            (gate.respawnPoint.position - other.transform.position).sqrMagnitude <= 0.01f;

        bool FindCut(TrackZone gate, bool backwards, out Cut cut)
        {
            for (var i = 0; i < path.Count; i++)
            {
                var a = path.GetNodePosition(i);
                var b = path.GetNodePosition(i + 1);
                if (!gate.TryCrossing(backwards ? b : a, backwards ? a : b, out var fraction)) continue;
                cut = new Cut(path, i, backwards ? 1f - fraction : fraction);
                return true;
            }
            cut = default;
            return false;
        }

        float Start(int segment) => segment == 0 ? transfers[^1].exit.node - path.Count : transfers[segment - 1].exit.node;

        /// <summary>Number of points to draw for a page.</summary>
        public int PointCount(int segment) => Closed ? path.Count :
            Mathf.CeilToInt(transfers[segment].entry.node) - Mathf.FloorToInt(Start(segment)) + 1;

        /// <summary>World position of a point on a page, in driving order.</summary>
        public Vector3 GetPoint(int segment, int index)
        {
            if (Closed) return path.GetNodePosition(index);
            var start = Start(segment);
            if (index == 0) return PointAt(start);
            var node = Mathf.FloorToInt(start) + index;
            var end = transfers[segment].entry.node;
            return node < end ? path.GetNodePosition(node) : PointAt(end);
        }

        Vector3 PointAt(float node)
        {
            var i = Mathf.FloorToInt(node);
            return Vector3.Lerp(path.GetNodePosition(i), path.GetNodePosition(i + 1), node - i);
        }

        Bounds LineBounds(float start, float end)
        {
            var box = new Bounds(PointAt(start), Vector3.zero);
            var first = Mathf.FloorToInt(start);
            for (var i = first + 1; i < end; i++) box.Encapsulate(path.GetNodePosition(i));
            box.Encapsulate(PointAt(end));
            box.Expand(path.GetNodeWidth(first));
            return box;
        }

        /// <summary>Page for a world position, or -1 between the two ends of a portal.</summary>
        public int SegmentAt(Vector3 position)
        {
            if (Closed) return 0;
            var candidate = -1;
            for (var i = 0; i < bounds.Length; i++)
            {
                if (!bounds[i].Contains(position)) continue;
                if (candidate >= 0 || (i & 1) != 0) return Project(position);
                candidate = i / 2;
            }
            return candidate >= 0 ? candidate : Project(position);
        }

        int Project(Vector3 position)
        {
            var distance = path.Project(position);
            for (var i = 0; i < transfers.Count; i++)
            {
                var transfer = transfers[i];
                if (distance <= transfer.entry.distance + PlaneTolerance) return i;
                if (distance < transfer.exit.distance - PlaneTolerance) return -1;
            }
            return 0;
        }
    }
}
