using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Where a world point lies on the followed line (see <see cref="AIRouteFollower.TryLocate"/>).</summary>
    internal readonly struct LanePosition
    {
        /// <summary>Metres ahead of the kart along the followed line.</summary>
        public readonly float Ahead;
        /// <summary>Lane relative to the racing line, as the driving's lanes.</summary>
        public readonly float Lane;
        /// <summary>Road lane (0 = left road edge, 1 = right edge, outside the road beyond).</summary>
        public readonly float RoadLane;
        /// <summary>Road width there (m).</summary>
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
    /// The line a computer driver follows: its own racing line (<see cref="AIRacingLine.LineFor"/>) of the main line or of
    /// an alternative route it rolled for, the route's from where it leaves the main line's before the fork until it is
    /// back on it after the join (<see cref="AIRacingLine.RouteRunOn"/>), with lanes relative to that racing line
    /// (<see cref="RoadShift"/> converts them to road lanes). In a battle it may be followed
    /// against the track's direction (<see cref="Direction"/>): distances ahead then run backwards along the lines and
    /// lanes are mirrored, so they stay left to right as seen from the kart.
    /// </summary>
    internal sealed class AIRouteFollower
    {
        const float AdoptDistance = 8f;
        const float LostBeforeFork = 60f, ForkDecisionMargin = 5f, MinForkAhead = 0.5f;
        const float RouteEndMargin = 1f, MaxRouteLateral = 6f;
        // Fork rolls against the track's direction use other keys than the ones along it.
        const int LapKeyStride = 64, ReverseKeyOffset = LapKeyStride / 2;
        const float SmoothSampleSpacing = 0.5f, MinSmoothAhead = 0.5f, MinSmoothWindow = 0.01f;
        const float GapSampleStep = 2f;
        // The line falling more than this share of a sample step is a drop (steeper than about 45°): no climbing it.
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

        /// <param name="racingLine">Which of the <see cref="AIRacingLine.LineCount"/> racing lines the driver keeps to.</param>
        public AIRouteFollower(int rollSeed, int racingLine)
        {
            this.rollSeed = rollSeed;
            this.racingLine = racingLine;
        }

        /// <summary>Alternative route being followed, null on the main line.</summary>
        public TrackPath Route => route;

        /// <summary>1 along the track's direction, -1 against it (battles only).</summary>
        public int Direction
        {
            get => direction;
            set
            {
                var d = value < 0 ? -1 : 1;
                if (d == direction) return;
                direction = d;
                // A route taken (or about to be) in the old direction does not fit: the next tick adopts the one the kart is on.
                Drop();
            }
        }

        /// <summary>Road lane of the main line's frame (0 = left edge along the track's direction) in this follower's frame.</summary>
        public float FollowedRoadLane(float roadLane) => Mirror(roadLane);

        /// <summary>
        /// Per step: tracks the kart on the followed line and, on the main line, rolls for each route whose fork is less
        /// than <paramref name="reach"/> metres ahead (at least <see cref="AIRacingLine.RouteRunOn"/> plus a margin, before
        /// the route's racing line leaves the main line's), once per lap and route (<see cref="GameConfig.aiRouteChance"/>).
        /// </summary>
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

        /// <summary>Builds this driver's racing line of the main line and of every alternative route of <paramref name="t"/> now.</summary>
        public void Prepare(TrackRuntime t, GameConfig cfg)
        {
            AIRacingLine.Of(t, t.MainPath, cfg.aiRacingLineMargin).Prepare(racingLine);
            foreach (var route in t.Routes)
                if (route != null && route.Count >= 2) AIRacingLine.Of(t, route, cfg.aiRacingLineMargin).Prepare(racingLine);
        }

        /// <summary>Lane plus this is the road lane (0 = left road edge, 1 = right edge) <paramref name="ahead"/> metres along the followed line.</summary>
        public float RoadShift(float ahead)
        {
            ResolveLine(ahead, out var rl, out var d);
            return Shift(rl, d);
        }

        /// <summary>
        /// Bend radius (m) of the racing line <paramref name="ahead"/> metres along, the lateral friction of the ground
        /// there and the side the bend turns to in this follower's lanes (1 = towards higher lanes, -1 = lower, 0 = straight).
        /// </summary>
        public float Radius(float ahead, out float friction, out int side)
        {
            ResolveLine(ahead, out var rl, out var d);
            friction = rl.Friction(d);
            side = rl.BendSide(d, racingLine) * direction;
            return rl.Radius(d, racingLine);
        }

        /// <summary>World point at lane <paramref name="u"/> <paramref name="ahead"/> metres along, kept on the road.</summary>
        public Vector3 Point(float ahead, float u)
        {
            ResolveLine(ahead, out var rl, out var d);
            var road = Mathf.Clamp01(u + Shift(rl, d));
            return rl.PointAt(d, Mirror(road));
        }

        /// <summary><see cref="Point"/> averaged over five samples within ±<paramref name="window"/> metres, so a steering target moves steadily.</summary>
        public Vector3 SmoothPoint(float ahead, float u, float window)
        {
            if (window <= MinSmoothWindow) return Point(ahead, u);
            var sum = Vector3.zero;
            for (var i = -2; i <= 2; i++) sum += Point(Mathf.Max(MinSmoothAhead, ahead + i * SmoothSampleSpacing * window), u);
            return sum / 5f;
        }

        /// <summary>Tangent (driving direction) of the followed line <paramref name="ahead"/> metres along.</summary>
        public Vector3 Tangent(float ahead, float smoothing)
        {
            Resolve(ahead, out var p, out var d);
            return p.GetTangent(d, smoothing) * direction;
        }

        /// <summary>Width (m) of the drivable road the lanes span <paramref name="ahead"/> metres along the followed line.</summary>
        public float Width(float ahead)
        {
            ResolveLine(ahead, out var rl, out var d);
            return rl.Width(d);
        }

        /// <summary>A gap (<see cref="TrackGaps"/>, a jump over a fall zone) lies on the followed line within <paramref name="range"/> metres.</summary>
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

        /// <summary>The followed line is a gap (<see cref="TrackGaps"/>) <paramref name="ahead"/> metres on.</summary>
        public bool GapAt(float ahead)
        {
            if (track == null) return false;
            Resolve(ahead, out var path, out var distance);
            return TrackGaps.IsGap(track, path, distance);
        }

        /// <summary>
        /// Driving on would end within <paramref name="range"/> metres: a gap that is jumped the other way (driven
        /// against the track's direction it is a drop) or the end of an open main line.
        /// </summary>
        public bool DeadEndWithin(float range)
        {
            if (track == null) return false;
            if (route == null && !main.closed && (mainD + direction * range < 0f || mainD + direction * range > main.Length)) return true;
            return direction < 0 && GapWithin(range);
        }

        /// <summary>
        /// Where <paramref name="position"/> lies on the followed line. False when it is less than
        /// <paramref name="minAhead"/> ahead (by default behind or beside the kart), further than
        /// <paramref name="maxAhead"/> or on another level.
        /// </summary>
        public bool TryLocate(Vector3 position, float maxAhead, out LanePosition at) =>
            TryLocate(position, MinLocateAhead, maxAhead, out at);

        /// <inheritdoc cref="TryLocate(Vector3, float, out LanePosition)"/>
        public bool TryLocate(Vector3 position, float minAhead, float maxAhead, out LanePosition at)
        {
            // Located on the route while the kart is on it, else on the main line (a route's run-on lies along it).
            var onRoute = route != null && routeD >= 0f && routeD <= route.Length;
            var line = onRoute ? route : main;
            var from = onRoute ? routeD : mainD;
            // The projection hint follows routeD (routeHint stops updating once the progress is on the route).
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

        /// <summary>Lane (as the driving's lanes) of <paramref name="position"/> beside the kart's own spot on the followed line.</summary>
        public float LaneHere(Vector3 position)
        {
            ResolveLine(0f, out var rl, out var d);
            return Mirror(rl.RoadLaneOf(position, d)) - Shift(rl, d);
        }

        /// <summary>Left and right edge of the drivable road (as the driving's lanes) <paramref name="ahead"/> metres along the followed line.</summary>
        public void RoadEdges(float ahead, out float left, out float right)
        {
            ResolveLine(ahead, out var rl, out var d);
            rl.RoadEdges(d, out left, out right);
            if (direction < 0) (left, right) = (1f - right, 1f - left);
            var shift = Shift(rl, d);
            left -= shift;
            right -= shift;
        }

        /// <summary>
        /// Lane of kart <paramref name="other"/> and how far (m) it is ahead along the main line, from its own track
        /// progress, so karts in a bend keep their real lanes. False while either kart is on an alternative route.
        /// </summary>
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

        // Respawned or pushed onto a route: follow it instead of fighting back to the main line.
        bool TryAdoptBranch(RacerProgress prog)
        {
            var onRoute = prog.CurrentBranch;
            if (!(onRoute != null && prog.BranchDistance > AdoptDistance && prog.BranchDistance < onRoute.Length - AdoptDistance)) return false;
            Take(track.RouteIndex(onRoute));
            routeD = prog.BranchDistance;
            return true;
        }

        // Against the track's direction a route starts at its join end and is driven from its end to its start; one-way
        // routes (a gap jumped or a drop driven down the other way) are never taken then. The roll comes before the route's
        // racing line leaves the main line's, so the kart is on it from where it swings out for the turn.
        void TryTakeFork(RacerProgress prog, float reach, float chance)
        {
            if (chance <= 0f) return;
            reach = Mathf.Clamp(reach, AIRacingLine.RouteRunOn + ForkDecisionMargin, LostBeforeFork - ForkDecisionMargin);
            var alts = track.Routes;
            for (var i = 0; i < alts.Count; i++)
            {
                var toFork = direction * main.Delta(mainD, ForkOf(i));
                if (toFork <= MinForkAhead || toFork > reach) continue;
                if (track.IsRouteCut(i)) continue; // collapsed bridge on it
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
                // Back on the main line past the join: the route's racing line runs on along it.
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
                // Past the fork, before the progress switches over (both lines still close together).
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

        // A gap or a drop on the route: it can only be driven along the track's direction.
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

        // Track line and distance on it ahead metres further along the followed line (in the follower's direction).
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

        // Racing line and distance on it ahead metres further along the followed line: a route's own, run-on included
        // (AIRacingLine.RouteRunOn), else the main line's.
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

        // Racing line and drivable road of a line: lanes are measured across that road, not the track line's width.
        AIRacingLine Road(TrackPath path) => AIRacingLine.Of(track, path, lineMargin);

        // Road lanes of the track's frame in the follower's frame and back (the same mapping both ways).
        float Mirror(float roadLane) => direction > 0 ? roadLane : 1f - roadLane;
    }
}
