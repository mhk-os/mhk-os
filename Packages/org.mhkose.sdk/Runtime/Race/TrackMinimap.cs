using System.Collections.Generic;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Main-line minimap split into driven segments by reciprocal portal pairs. Construct once after applying the
    /// track variant, with <see cref="TrackRuntime.MainPath"/> and <see cref="TrackRuntime.Portals"/>. The racing
    /// line must cross both trigger planes, with the finish outside the skipped strips. Exit frames sit at the
    /// opposite triggers. A one-way portal or a pair away from the main line does not cut the map.
    /// </summary>
    public sealed class TrackMinimap
    {
        // Cumulative distances round differently when projected back onto the cut.
        const float PlaneTolerance = 0.001f;

        // Fractional node indices let a cut fall between two nodes, even on the closing edge of the lap.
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

        /// <summary>Number of map pages in lap order. Page zero includes the grid on both sides of the finish.</summary>
        public int SegmentCount => transfers?.Count ?? 1;

        /// <summary>Only the uncut main line joins its last point back to its first.</summary>
        public bool Closed => transfers == null;

        /// <summary>Builds the map of a closed main line. Rebuild if its nodes or portal placements change.</summary>
        public TrackMinimap(TrackPath main, IReadOnlyList<TrackZone> portals)
        {
            path = main;
            for (var i = 0; i < portals.Count; i++)
            {
                var gate = portals[i];
                // Only the inbound member crosses in lap order. Reversing the path swaps the two roles.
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

        // Unroll the final stretch before node zero, so a grid crossing isn't a page change.
        float Start(int segment) => segment == 0 ? transfers[^1].exit.node - path.Count : transfers[segment - 1].exit.node;

        /// <summary>Number of points to draw, including both gate intersections on an open segment.</summary>
        public int PointCount(int segment) => Closed ? path.Count :
            Mathf.CeilToInt(transfers[segment].entry.node) - Mathf.FloorToInt(Start(segment)) + 1;

        /// <summary>World-space point in driving order. Draw consecutive points, never join separate segments.</summary>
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

        /// <summary>
        /// Map page for a kart or marker's world position, or -1 between the planes of a skipped transfer.
        /// Use the kart's physical position, not the camera or the lap counter. Does not allocate.
        /// </summary>
        public int SegmentAt(Vector3 position)
        {
            if (Closed) return 0;
            // Separated landscapes usually have just one candidate. At gates, overlapping roads and off-road
            // positions, resolve against the height-aware racing line instead of guessing from the boxes.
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
