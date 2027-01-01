using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Where a world point lies on the followed line.</summary>
    internal readonly struct LanePosition
    {
        /// <summary>Metres ahead of the kart.</summary>
        public readonly float Ahead;
        /// <summary>Relative to the racing line, where 0.5 is on it.</summary>
        public readonly float Lane;
        /// <summary>0 at the left road edge and 1 at the right. Values beyond that are outside the road.</summary>
        public readonly float RoadLane;
        /// <summary>Road width in metres.</summary>
        public readonly float Width;

        public LanePosition(float ahead, float lane, float roadLane, float width)
        {
            Ahead = ahead;
            Lane = lane;
            RoadLane = roadLane;
            Width = width;
        }
    }

    /// <summary>
    /// Tracks a kart along its racing line and the alternative routes it takes. Lanes run from left to right as seen
    /// from the kart, also against the track's direction.
    /// </summary>
    internal sealed class AIRouteFollower
    {
        const float AdoptDistance = 8f;
        const float LostBeforeFork = 60f, ForkDecisionMargin = 5f, MinForkAhead = 0.5f;
        const float RouteEndMargin = 1f, MaxRouteLateral = 6f;
        const int LapKeyStride = 64, ReverseKeyOffset = LapKeyStride / 2;
        const float SmoothSampleSpacing = 0.5f, MinSmoothAhead = 0.5f, MinSmoothWindow = 0.01f;
        const float GapSampleStep = 2f;
        const float DropShare = 0.7f;
        const float MinLocateAhead = 1f, LocateLevelHeight = 4f;

        readonly int rollSeed;
        readonly int racingLine;
        TrackRuntime track;
        TrackPath main;
        float mainD;
        int mainSegment;
        TrackPath route;
        int routeIndex = -1;
        float routeD;
        int routeHint = -1;
        bool[] routeOneWay;
        float lineMargin;
        int direction = 1;

        public AIRouteFollower(int rollSeed, int racingLine)
        {
            this.rollSeed = rollSeed;
            this.racingLine = racingLine;
        }

        /// <summary>Null on the main line.</summary>
        public TrackPath Route => route;

        /// <summary>1 along the track's direction, -1 against it. Only battles use -1.</summary>
        public int Direction
        {
            get => direction;
            set
            {
                var d = value < 0 ? -1 : 1;
                if (d == direction) return;
                direction = d;
                Drop();
            }
        }

        /// <summary>Mirrors a road lane of the main line when the kart drives against the track's direction.</summary>
        public float FollowedRoadLane(float roadLane) => Mirror(roadLane);

        /// <summary>Rolls for each route once per lap, when its fork comes within <paramref name="reach"/> metres.</summary>
        public void Tick(Kart kart, TrackRuntime t, float reach, bool allowRoutes, GameConfig cfg)
        {
            lineMargin = cfg.aiRacingLineMargin;
            if (t != track) ResetForTrack(t);
            main = t.MainPath;
            var prog = kart.Progress;
            mainD = prog.PathDistance;
            mainSegment = prog.PathSegment;
            if (!allowRoutes)
            {
                Drop();
                return;
            }
            if (route != null)
            {
                Follow(kart, prog);
                return;
            }
            if (TryAdoptBranch(prog)) return;
            TryTakeFork(prog, reach, cfg.aiRouteChance);
        }

        /// <summary>Builds the racing lines now, so that the first step of the race doesn't have to.</summary>
        public void Prepare(TrackRuntime t, GameConfig cfg)
        {
            AIRacingLine.Of(t, t.MainPath, cfg.aiRacingLineMargin).Prepare(racingLine);
            foreach (var route in t.Routes)
                if (route != null && route.Count >= 2) AIRacingLine.Of(t, route, cfg.aiRacingLineMargin).Prepare(racingLine);
        }

        /// <summary>Add it to a lane to get the road lane.</summary>
        public float RoadShift(float ahead)
        {
            ResolveLine(ahead, out var rl, out var d);
            return Shift(rl, d);
        }

        /// <summary>
        /// Bend radius in metres. <paramref name="side"/> is 1 towards higher lanes and -1 towards lower ones, 0 on
        /// straights.
        /// </summary>
        public float Radius(float ahead, out float friction, out int side)
        {
            ResolveLine(ahead, out var rl, out var d);
            friction = rl.Friction(d);
            side = rl.BendSide(d, racingLine) * direction;
            return rl.Radius(d, racingLine);
        }

        /// <summary>The point is kept on the road.</summary>
        public Vector3 Point(float ahead, float u)
        {
            ResolveLine(ahead, out var rl, out var d);
            var road = Mathf.Clamp01(u + Shift(rl, d));
            return rl.PointAt(d, Mirror(road));
        }

        /// <summary>Averages points within <paramref name="window"/> metres, so that a steering target moves steadily.</summary>
        public Vector3 SmoothPoint(float ahead, float u, float window)
        {
            if (window <= MinSmoothWindow) return Point(ahead, u);
            var sum = Vector3.zero;
            for (var i = -2; i <= 2; i++) sum += Point(Mathf.Max(MinSmoothAhead, ahead + i * SmoothSampleSpacing * window), u);
            return sum / 5f;
        }

        /// <summary>Points in the driving direction.</summary>
        public Vector3 Tangent(float ahead, float smoothing)
        {
            Resolve(ahead, out var p, out var d);
            return p.GetTangent(d, smoothing) * direction;
        }

        /// <summary>Width of the drivable road in metres.</summary>
        public float Width(float ahead)
        {
            ResolveLine(ahead, out var rl, out var d);
            return rl.Width(d);
        }

        /// <summary>Whether a jump lies within <paramref name="range"/> metres ahead.</summary>
        public bool GapWithin(float range)
        {
            if (track == null) return false;
            for (var ahead = GapSampleStep; ahead <= range; ahead += GapSampleStep)
            {
                Resolve(ahead, out var path, out var distance);
                if (TrackGaps.IsGap(track, path, distance)) return true;
            }
            return false;
        }

        public bool GapAt(float ahead)
        {
            if (track == null) return false;
            Resolve(ahead, out var path, out var distance);
            return TrackGaps.IsGap(track, path, distance);
        }

        /// <summary>True when the line ends ahead or has a gap that can only be jumped the other way.</summary>
        public bool DeadEndWithin(float range)
        {
            if (track == null) return false;
            if (route == null && !main.closed && (mainD + direction * range < 0f || mainD + direction * range > main.Length)) return true;
            return direction < 0 && GapWithin(range);
        }

        /// <summary>
        /// False when the position isn't ahead of the kart within <paramref name="maxAhead"/> metres, or lies on
        /// another level.
        /// </summary>
        public bool TryLocate(Vector3 position, float maxAhead, out LanePosition at) =>
            TryLocate(position, MinLocateAhead, maxAhead, out at);

        /// <inheritdoc cref="TryLocate(Vector3, float, out LanePosition)"/>
        public bool TryLocate(Vector3 position, float minAhead, float maxAhead, out LanePosition at)
        {
            var onRoute = route != null && routeD >= 0f && routeD <= route.Length;
            var line = onRoute ? route : main;
            var from = onRoute ? routeD : mainD;
            var hint = onRoute ? route.SegmentAt(routeD) : mainSegment;
            var d = line.Project(position, ref hint, out _);
            var ahead = direction * line.Delta(from, d);
            at = default;
            if (ahead < minAhead || ahead > maxAhead) return false;
            if (Mathf.Abs(position.y - line.GetPoint(d).y) > LocateLevelHeight) return false;
            ResolveLine(ahead, out var rl, out var rd);
            var roadLane = Mirror(rl.RoadLaneOf(position, rd));
            at = new LanePosition(ahead, roadLane - Shift(rl, rd), roadLane, rl.Width(rd));
            return true;
        }

        /// <summary>Lane of a position beside the kart.</summary>
        public float LaneHere(Vector3 position)
        {
            ResolveLine(0f, out var rl, out var d);
            return Mirror(rl.RoadLaneOf(position, d)) - Shift(rl, d);
        }

        /// <summary>The edges are lanes relative to the racing line.</summary>
        public void RoadEdges(float ahead, out float left, out float right)
        {
            ResolveLine(ahead, out var rl, out var d);
            rl.RoadEdges(d, out left, out right);
            if (direction < 0) (left, right) = (1f - right, 1f - left);
            var shift = Shift(rl, d);
            left -= shift;
            right -= shift;
        }

        /// <summary>False while either kart is on an alternative route.</summary>
        public bool TryLaneOf(Kart other, out float lane, out float ahead)
        {
            lane = ahead = 0f;
            var prog = other.Progress;
            if (route != null || prog.CurrentBranch != null || main == null) return false;
            var d = prog.PathDistance;
            var road = Road(main);
            lane = Mirror(road.RoadLaneOf(other.transform.position, d)) - Shift(road, d);
            ahead = direction * main.Delta(mainD, d);
            return true;
        }

        void ResetForTrack(TrackRuntime t)
        {
            track = t;
            Drop();
            routeOneWay = null;
        }

        bool TryAdoptBranch(RacerProgress prog)
        {
            var onRoute = prog.CurrentBranch;
            if (!(onRoute != null && prog.BranchDistance > AdoptDistance && prog.BranchDistance < onRoute.Length - AdoptDistance)) return false;
            Take(track.RouteIndex(onRoute));
            routeD = prog.BranchDistance;
            return true;
        }

        void TryTakeFork(RacerProgress prog, float reach, float chance)
        {
            if (chance <= 0f) return;
            reach = Mathf.Clamp(reach, AIRacingLine.RouteRunOn + ForkDecisionMargin, LostBeforeFork - ForkDecisionMargin);
            var alts = track.Routes;
            for (var i = 0; i < alts.Count; i++)
            {
                var toFork = direction * main.Delta(mainD, ForkOf(i));
                if (toFork <= MinForkAhead || toFork > reach) continue;
                if (track.IsRouteCut(i)) continue;
                if (AIRolls.Roll01(rollSeed, prog.Lap * LapKeyStride + i + 1 + (direction < 0 ? ReverseKeyOffset : 0)) >= chance) continue;
                if (direction < 0 && OneWay(i)) continue;
                Take(i);
                routeD = direction > 0 ? -toFork : alts[i].Length + toFork;
                return;
            }
        }

        float ForkOf(int index) => direction > 0 ? track.BranchJoinStart(index) : track.BranchJoinEnd(index);

        void Follow(Kart kart, RacerProgress prog)
        {
            var toFork = direction * main.Delta(mainD, ForkOf(routeIndex));
            if (toFork > 0f && track.IsRouteCut(routeIndex))
            {
                Drop();
                return;
            }
            var joined = direction > 0 ? routeD >= route.Length - RouteEndMargin : routeD <= RouteEndMargin;
            if (prog.CurrentBranch == route)
                routeD = prog.BranchDistance;
            else if (joined)
                routeD = direction > 0
                    ? route.Length + main.Delta(track.BranchJoinEnd(routeIndex), mainD)
                    : main.Delta(track.BranchJoinStart(routeIndex), mainD);
            else if (toFork > 0f)
            {
                routeD = direction > 0 ? -toFork : route.Length + toFork;
                if (toFork > LostBeforeFork) Drop();
                return;
            }
            else
            {
                routeD = route.Project(kart.transform.position, ref routeHint, out var lateral);
                if (lateral > Mathf.Max(MaxRouteLateral, route.GetWidth(routeD)))
                {
                    Drop();
                    return;
                }
            }
            var rl = Road(route);
            if (direction > 0 ? routeD >= rl.End - RouteEndMargin : routeD <= rl.Start + RouteEndMargin) Drop();
        }

        void Take(int index)
        {
            if (index < 0) return;
            route = track.Routes[index];
            routeIndex = index;
            routeHint = -1;
        }

        void Drop()
        {
            route = null;
            routeIndex = -1;
            routeHint = -1;
        }

        bool OneWay(int index)
        {
            var alts = track.Routes;
            if (routeOneWay == null || routeOneWay.Length != alts.Count)
            {
                routeOneWay = new bool[alts.Count];
                for (var i = 0; i < alts.Count; i++)
                {
                    var p = alts[i];
                    if (p == null) continue;
                    for (var x = 0f; x <= p.Length && !routeOneWay[i]; x += GapSampleStep)
                        routeOneWay[i] = TrackGaps.IsGap(track, p, x) || p.GetPoint(x).y - p.GetPoint(x + GapSampleStep).y > DropShare * GapSampleStep;
                }
            }
            return routeOneWay[index];
        }

        void Resolve(float ahead, out TrackPath path, out float distance)
        {
            if (route != null)
            {
                var x = routeD + direction * ahead;
                var length = route.Length;
                if (x >= 0f && x <= length)
                {
                    path = route;
                    distance = x;
                    return;
                }
                path = main;
                distance = x < 0f ? track.BranchJoinStart(routeIndex) + x : track.BranchJoinEnd(routeIndex) + (x - length);
                return;
            }
            path = main;
            distance = mainD + direction * ahead;
        }

        void ResolveLine(float ahead, out AIRacingLine line, out float distance)
        {
            if (route != null)
            {
                var rl = Road(route);
                var x = routeD + direction * ahead;
                if (x >= rl.Start && x <= rl.End)
                {
                    line = rl;
                    distance = x;
                    return;
                }
            }
            Resolve(ahead, out var path, out distance);
            line = Road(path);
        }

        float Shift(AIRacingLine line, float distance) => Mirror(line.Lane(distance, racingLine)) - AILanes.Centre;

        AIRacingLine Road(TrackPath path) => AIRacingLine.Of(track, path, lineMargin);

        float Mirror(float roadLane) => direction > 0 ? roadLane : 1f - roadLane;
    }
}
