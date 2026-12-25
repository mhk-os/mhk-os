using MHK.Core;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Tells where computer drivers can safely leave the road in a battle.</summary>
    internal static partial class AIBattleArea
    {
        const float KillHeightMargin = 3f, LineFloorMargin = 1f, RouteBoundsMargin = 60f;
        const float MaxDrop = 2.5f;
        const float MinLineWidth = 2f;

        [AutoStaticsCleanup] static TrackRuntime floorTrack;
        [AutoStaticsCleanup] static float floor;

        /// <summary>
        /// Whether the ground under a point is safe to drive onto. <paramref name="fromY"/> is the previous ground
        /// height.
        /// </summary>
        public static bool Safe(TrackRuntime track, Vector3 p, float fromY, float leash, float minNormalY, Hints hints, out float groundY) =>
            Safe(track, p, fromY, leash, leash, minNormalY, hints, out groundY, out _);

        /// <summary>
        /// The ground may lie up to <paramref name="leash"/> metres beyond the road edges, or
        /// <paramref name="pavedLeash"/> metres where it is paved.
        /// </summary>
        public static bool Safe(TrackRuntime track, Vector3 p, float fromY, float leash, float pavedLeash, float minNormalY, Hints hints,
            out float groundY, out float beyond)
        {
            groundY = fromY;
            beyond = float.PositiveInfinity;
            if (!AIRoadProbe.Ground(p, fromY, track.ObstacleMask, out var hit)) return false;
            groundY = hit.point.y;
            if (hit.normal.y < AIObstacleClassifier.SteepNormalY) return false;
            if (groundY < fromY - MaxDrop || groundY < Floor(track)) return false;
            if (track.fallDepth > 0f && groundY < fromY - track.fallDepth) return false;
            var surface = TrackSurface.Of(hit.collider);
            if (surface != null && (surface.kind.IsUnsafeGround() || surface.kind == SurfaceKind.Water)) return false;
            if (InKillZone(hit.point)) return false;
            beyond = BeyondRoad(track, hit.point, hints);
            var reach = surface != null && !surface.offroad ? Mathf.Max(leash, pavedLeash) : leash;
            return beyond <= reach && (beyond <= 0f || hit.normal.y >= minNormalY);
        }

        /// <summary>Lowest ground normal y allowed offroad.</summary>
        public static float MinNormalY(Core.GameConfig cfg) => Mathf.Cos(cfg.aiBattleMaxSlope * Mathf.Deg2Rad);

        /// <summary>Metres beyond the road edges of the nearest line, negative on a road.</summary>
        public static float BeyondRoad(TrackRuntime track, Vector3 p, Hints hints)
        {
            var beyond = BeyondLine(track, track.MainPath, p, ref hints.main, out _);
            var routes = track.Routes;
            if (beyond <= 0f || routes.Count == 0) return beyond;
            hints.Fit(routes.Count);
            for (var i = 0; i < routes.Count; i++) beyond = Mathf.Min(beyond, BeyondRoute(track, routes[i], p, ref hints.routes[i], out _));
            return beyond;
        }

        /// <summary>Alternative route whose road the point is on. It is -1 on the main road or when there is none.</summary>
        public static int RouteAt(TrackRuntime track, Vector3 p, Hints hints, out float distance)
        {
            distance = 0f;
            var routes = track.Routes;
            if (routes.Count == 0 || BeyondLine(track, track.MainPath, p, ref hints.main, out _) <= 0f) return -1;
            hints.Fit(routes.Count);
            var best = -1;
            var bestBeyond = 0f;
            for (var i = 0; i < routes.Count; i++)
            {
                var beyond = BeyondRoute(track, routes[i], p, ref hints.routes[i], out var d);
                if (beyond > bestBeyond) continue;
                best = i;
                bestBeyond = beyond;
                distance = d;
            }
            return best;
        }

        public static float BeyondRoute(TrackRuntime track, int route, Vector3 p, Hints hints, out float distance)
        {
            hints.Fit(track.Routes.Count);
            return BeyondRoute(track, track.Routes[route], p, ref hints.routes[route], out distance);
        }

        static float BeyondLine(TrackRuntime track, TrackPath path, Vector3 p, ref int hint, out float distance)
        {
            distance = path.Project(p, ref hint, out _);
            var road = AIRacingLine.Of(track, path, GameRoot.Instance.Config.aiRacingLineMargin);
            road.RoadEdges(distance, out var left, out var right);
            var lane = road.RoadLaneOf(p, distance);
            var mid = 0.5f * (left + right);
            var half = Mathf.Max(0.5f * (right - left), MinLineWidth * 0.5f / road.Width(distance));
            return (Mathf.Abs(lane - mid) - half) * road.Width(distance);
        }

        static float BeyondRoute(TrackRuntime track, TrackPath route, Vector3 p, ref int hint, out float distance)
        {
            distance = 0f;
            if (route == null || route.Count < 2) return float.PositiveInfinity;
            var b = route.WorldBounds;
            if (p.x < b.min.x - RouteBoundsMargin || p.x > b.max.x + RouteBoundsMargin || p.z < b.min.z - RouteBoundsMargin || p.z > b.max.z + RouteBoundsMargin)
            {
                hint = -1;
                return float.PositiveInfinity;
            }
            return BeyondLine(track, route, p, ref hint, out distance);
        }

        static float Floor(TrackRuntime track)
        {
            if (floorTrack == track) return floor;
            floorTrack = track;
            var lowest = float.PositiveInfinity;
            var path = track.MainPath;
            for (var i = 0; i < path.Count; i++) lowest = Mathf.Min(lowest, path.GetNodePosition(i).y);
            floor = Mathf.Min(track.killHeight + KillHeightMargin, lowest - LineFloorMargin);
            return floor;
        }

        static bool InKillZone(Vector3 p)
        {
            var zones = TrackZone.KillZones;
            for (var i = 0; i < zones.Count; i++)
                if (zones[i].Contains(p))
                    return true;
            return false;
        }

        /// <summary>Remembers where a caller's last projections onto the lines landed, which speeds up the next ones.</summary>
        public sealed class Hints
        {
            public int main = -1;
            public int[] routes = System.Array.Empty<int>();

            /// <summary>The next projections search the whole lines.</summary>
            public void Reset()
            {
                main = -1;
                for (var i = 0; i < routes.Length; i++) routes[i] = -1;
            }

            public void Fit(int count)
            {
                if (routes.Length == count) return;
                routes = new int[count];
                for (var i = 0; i < count; i++) routes[i] = -1;
            }
        }
    }
}
