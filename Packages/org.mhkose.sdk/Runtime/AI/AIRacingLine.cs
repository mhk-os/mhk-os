using System.Collections.Generic;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>
    /// Racing lines computer drivers follow along one track line. Each is solved within the drivable road on first use
    /// and then shared.
    /// </summary>
    internal sealed partial class AIRacingLine
    {
        const float Step = 2f;
        const float GapRunIn = 20f, GapRunOut = 15f;
        const float StraightRadius = 1e4f;
        const int CurvatureSpan = 2;
        const int ObstacleRounds = 3;
        const float BandShare = 0.55f, BandWavelength = 320f, MinBandRoad = 2.5f, TightBendRadius = 20f, BandSlope = 0.12f;
        const int RunOnPins = 3;

        /// <summary>Racing lines per track line, shared out over the drivers.</summary>
        public const int LineCount = 8;

        /// <summary>
        /// Metres a route's racing lines run on along the main line at both ends, so that drivers can swing out for the
        /// turns.
        /// </summary>
        public const float RouteRunOn = 30f;

        [AutoStaticsCleanup] static readonly Dictionary<TrackPath, AIRacingLine> Cache = new();
        [AutoStaticsCleanup] static TrackRuntime cacheTrack;
        [AutoStaticsCleanup] static float cacheMargin;

        readonly TrackPath path;
        readonly bool closed;
        readonly float length;
        readonly float sampleSpacing;
        readonly int routeIndex;
        readonly Road road;
        readonly TrackRuntime track;
        readonly float margin;
        readonly float bandPhase, bandPerMetre;
        readonly float[][] lineOffset = new float[LineCount][];
        readonly float[][] curvature = new float[LineCount][];
        float[] bandSqueeze;
        readonly float[] friction;
        readonly float[] edgeLeft, edgeRight;
        readonly float[] frameShift, frameWidth;
        readonly Vector2[] frameCentre, frameSide;

        /// <summary>Builds the line on first use.</summary>
        public static AIRacingLine Of(TrackRuntime track, TrackPath line, float margin)
        {
            if (cacheTrack != track || cacheMargin != margin)
            {
                Cache.Clear();
                cacheTrack = track;
                cacheMargin = margin;
            }
            if (Cache.TryGetValue(line, out var result)) return result;
            result = new AIRacingLine(track, line, margin);
            Cache[line] = result;
            return result;
        }

        /// <summary>Solves a racing line ahead of its first use, for example while the track loads.</summary>
        public void Prepare(int line) => Offsets(line);

        /// <summary>Negative on an alternative route, where the lines start before the fork.</summary>
        public float Start { get; }

        /// <summary>Beyond the route's length on an alternative route, where the lines end after the join.</summary>
        public float End { get; }

        /// <summary>Gives neighbours on the grid different lines.</summary>
        public static int LineFor(int racer) => (racer % LineCount + LineCount) % LineCount;

        /// <summary>Road lane of a racing line, from 0 at the left edge of the drivable road to 1 at the right.</summary>
        public float Lane(float distance, int line) => LaneOf(Sample(Offsets(line), distance), distance);

        /// <summary>Width of the drivable road in metres. It can be narrower than the track line's own width.</summary>
        public float Width(float distance) => Sample(frameWidth, distance);

        public Vector3 PointAt(float distance, float roadLane)
        {
            Frame(distance, out var centre, out var side);
            var p = centre + side * (Sample(frameShift, distance) + (roadLane - AILanes.Centre) * Width(distance));
            var height = SourceOf(closed ? distance : Mathf.Clamp(distance, Start, End), out var at).GetPoint(at).y;
            return new Vector3(p.x, height, p.y);
        }

        /// <summary>
        /// Distance along the line that lies <paramref name="ahead"/> metres further on in world space. Track distances
        /// bunch up in tight corners, so adding metres to them directly would make the kart circle.
        /// </summary>
        public float LookAheadDistance(Vector3 position, float near, float ahead, int line)
        {
            var offsets = Offsets(line);
            var reach = Mathf.Max(sampleSpacing, Width(near));
            var first = Mathf.FloorToInt((near - reach - Start) / sampleSpacing);
            var last = Mathf.CeilToInt((near + reach - Start) / sampleSpacing);
            if (!closed)
            {
                first = Mathf.Clamp(first, 0, road.n - 2);
                last = Mathf.Clamp(last, 0, road.n - 2);
            }
            var point = new Vector2(position.x, position.z);
            var index = closed ? (first % road.n + road.n) % road.n : first;
            var a = frameCentre[index] + frameSide[index] * offsets[index];
            var best = float.PositiveInfinity;
            var segmentIndex = first;
            var fraction = 0f;
            var closest = a;
            for (var i = first; i <= last; i++)
            {
                var next = closed ? (index + 1) % road.n : index + 1;
                var b = frameCentre[next] + frameSide[next] * offsets[next];
                var segment = b - a;
                var t = Mathf.Clamp01(Vector2.Dot(point - a, segment) / Mathf.Max(1e-8f, segment.sqrMagnitude));
                var projected = a + segment * t;
                var score = (point - projected).sqrMagnitude;
                if (score < best)
                {
                    best = score;
                    segmentIndex = i;
                    fraction = t;
                    closest = projected;
                }
                a = b;
                index = next;
            }
            index = closed ? (segmentIndex % road.n + road.n) % road.n : segmentIndex;
            a = closest;
            for (var step = 0; step < road.n; step++)
            {
                var next = closed ? (index + 1) % road.n : index + 1;
                var b = frameCentre[next] + frameSide[next] * offsets[next];
                var span = Vector2.Distance(a, b);
                if (ahead <= span)
                {
                    var t = Mathf.Lerp(fraction, 1f, ahead / Mathf.Max(1e-8f, span));
                    var distance = Start + (segmentIndex + t) * sampleSpacing;
                    return closed ? path.WrapDistance(distance) : distance;
                }
                ahead -= span;
                if (!closed && next == road.n - 1) return End;
                a = b;
                index = next;
                segmentIndex++;
                fraction = 0f;
            }
            return closed ? path.WrapDistance(Start + segmentIndex * sampleSpacing) : End;
        }

        /// <summary>Can lie outside 0 to 1 beside the road.</summary>
        public float RoadLaneOf(Vector3 position, float distance)
        {
            Frame(distance, out var centre, out var side);
            return AILanes.Centre + (Vector2.Dot(new Vector2(position.x, position.z) - centre, side) - Sample(frameShift, distance)) / Width(distance);
        }

        /// <summary>Radius in metres, very large on straights.</summary>
        public float Radius(float distance, int line) => 1f / Mathf.Max(1f / StraightRadius, Mathf.Abs(Sample(Curvatures(line), distance)));

        /// <summary>1 for right, -1 for left, 0 on straights.</summary>
        public int BendSide(float distance, int line)
        {
            var k = Sample(Curvatures(line), distance);
            return k > 1f / StraightRadius ? 1 : k < -1f / StraightRadius ? -1 : 0;
        }

        /// <summary>Grip of the ground under line 0 with the weather included. 1 is dry road.</summary>
        public float Friction(float distance) => Sample(friction, distance);

        /// <summary>Lanes of the road's edges. Near gaps only the middle of the road counts.</summary>
        public void RoadEdges(float distance, out float left, out float right)
        {
            left = LaneOf(Sample(edgeLeft, distance), distance);
            right = LaneOf(Sample(edgeRight, distance), distance);
        }

        float LaneOf(float offset, float distance) => AILanes.Centre + (offset - Sample(frameShift, distance)) / Width(distance);

        AIRacingLine(TrackRuntime track, TrackPath line, float margin)
        {
            this.track = track;
            this.margin = margin;
            path = line;
            closed = line.closed;
            length = line.Length;
            routeIndex = !closed && track.MainPath != null && track.MainPath != line ? track.RouteIndex(line) : -1;
            var runOn = routeIndex >= 0 ? RouteRunOn : 0f;
            Start = -runOn;
            End = length + runOn;
            var n = closed ? Mathf.Max(3, Mathf.RoundToInt(length / Step)) : Mathf.Max(2, Mathf.CeilToInt((End - Start) / Step) + 1);
            sampleSpacing = closed ? length / n : (End - Start) / (n - 1);
            var mask = track.ObstacleMask;
            road = new Road(n, closed);
            road.Measure(this, margin, mask);
            road.KeepCentreAroundGaps(Mathf.CeilToInt(GapRunIn / sampleSpacing), Mathf.CeilToInt(GapRunOut / sampleSpacing));
            if (routeIndex >= 0)
                for (var k = 0; k < RunOnPins; k++)
                    road.pinned[k] = road.pinned[n - 1 - k] = true;
            BandOf(track, line, routeIndex, Start, out bandPhase, out bandPerMetre);
            road.Edges(margin, out edgeLeft, out edgeRight);
            frameCentre = road.refCentre;
            frameSide = road.refSide;
            frameShift = road.middle;
            frameWidth = road.roadWidth;
            friction = Frictions(road.Points(Offsets(0)), road.height, mask);
        }

        static void BandOf(TrackRuntime track, TrackPath line, int routeIndex, float start, out float phase, out float perMetre)
        {
            var main = track.MainPath != null ? track.MainPath : line;
            var waves = main.closed ? Mathf.Max(1f, Mathf.Round(main.Length / BandWavelength)) : main.Length / BandWavelength;
            perMetre = 2f * Mathf.PI * waves / Mathf.Max(1f, main.Length);
            phase = routeIndex >= 0 ? (track.BranchJoinStart(routeIndex) + start) * perMetre : 0f;
        }

        float SampleDistance(int i) => Start + i * sampleSpacing;

        TrackPath SourceOf(float distance, out float at)
        {
            at = distance;
            if (routeIndex < 0 || (distance >= 0f && distance <= length)) return path;
            at = distance < 0f ? track.BranchJoinStart(routeIndex) + distance : track.BranchJoinEnd(routeIndex) + (distance - length);
            return track.MainPath;
        }

        float[] Offsets(int line)
        {
            line = LineFor(line);
            if (lineOffset[line] == null) SolveLine(line);
            return lineOffset[line];
        }

        float[] Curvatures(int line)
        {
            line = LineFor(line);
            if (curvature[line] == null) SolveLine(line);
            return curvature[line];
        }

        void SolveLine(int line)
        {
            var low = road.Low;
            var high = road.High;
            var start = road.Start;
            if (line > 0)
            {
                bandSqueeze ??= BandSqueeze(Curvatures(0));
                road.Band(bandPhase + 2f * Mathf.PI * (line - 1) / (LineCount - 1), bandPerMetre * sampleSpacing, bandSqueeze, BandSlope * sampleSpacing,
                    out low, out high);
                start = Offsets(0);
            }
            var offset = new float[road.n];
            for (var i = 0; i < road.n; i++) offset[i] = Mathf.Clamp(start[i], low[i], high[i]);
            if (routeIndex >= 0) PinRunOn(offset, low, high, line);
            road.Solve(offset, low, high, Road.CoarsestStride);
            for (var round = 0; round < ObstacleRounds && road.AvoidObstacles(offset, low, high, margin, track.ObstacleMask); round++)
                road.Solve(offset, low, high, Road.RefineStride);
            lineOffset[line] = offset;
            curvature[line] = road.Curvatures(offset, CurvatureSpan);
        }

        static float[] BandSqueeze(float[] bend)
        {
            var result = new float[bend.Length];
            for (var i = 0; i < bend.Length; i++) result[i] = 1f - Mathf.Clamp01(TightBendRadius * Mathf.Abs(bend[i]));
            return result;
        }

        float Sample(float[] values, float distance)
        {
            Locate(distance, out var i, out var j, out var t);
            return Mathf.Lerp(values[i], values[j], t);
        }

        void Frame(float distance, out Vector2 centre, out Vector2 side)
        {
            Locate(distance, out var i, out var j, out var t);
            centre = Vector2.Lerp(frameCentre[i], frameCentre[j], t);
            side = Vector2.Lerp(frameSide[i], frameSide[j], t).normalized;
        }

        void Locate(float distance, out int i, out int j, out float t)
        {
            var n = road.n;
            var d = closed ? path.WrapDistance(distance) : Mathf.Clamp(distance, Start, End);
            var x = (d - Start) / sampleSpacing;
            i = Mathf.Clamp((int)x, 0, n - 1);
            j = closed ? (i + 1) % n : Mathf.Min(i + 1, n - 1);
            t = x - (int)x;
        }

        Vector3 WorldPoint(float distance, int line) => PointAt(distance, Lane(distance, line));

        void PinRunOn(float[] offset, float[] low, float[] high, int line)
        {
            var main = Of(track, track.MainPath, margin);
            for (var k = 0; k < RunOnPins; k++)
            {
                PinToMain(main, k, offset, low, high, line);
                PinToMain(main, road.n - 1 - k, offset, low, high, line);
            }
        }

        void PinToMain(AIRacingLine main, int i, float[] offset, float[] low, float[] high, int line)
        {
            SourceOf(SampleDistance(i), out var at);
            road.Pin(main.WorldPoint(at, line), i, offset, low, high);
        }

        static float[] Frictions(Vector2[] points, float[] height, int mask)
        {
            var result = new float[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                var p = new Vector3(points[i].x, height[i], points[i].y);
                var ground = AIRoadProbe.Ground(p, height[i], mask, out var hit);
                var surface = ground ? TrackSurface.Of(hit.collider) : null;
                result[i] = (surface != null ? surface.lateralFriction : 1f) * TrackWeather.OutdoorGrip(ground ? hit.point : p);
            }
            return result;
        }

        /// <summary>Measured road of a line, with the bounds its racing lines are solved in.</summary>
        sealed class Road
        {
            /// <summary>Sample steps the solver starts with on a new line and on one it refines.</summary>
            public const int CoarsestStride = 32, RefineStride = 4;
            const int MinLevelSamples = 5;
            const float SweepsPerStride = 100f;
            const float Converged = 1e-4f;
            const int SmoothSamples = 6;
            const float SmoothSigma = 2f;
            const float FoldMargin = 1f;
            const float SecurityScale = 800f;
            const float NewtonStep = 1e-3f;
            const float MinMeasuredWidth = 1f, MinRoadWidth = 2f;
            const float ObstacleRadius = 0.4f, ObstacleHeight = 0.7f;

            public readonly int n;
            public readonly bool[] pinned;
            public readonly float[] height;
            /// <summary>Smoothed centre points and right directions.</summary>
            public readonly Vector2[] refCentre, refSide;
            /// <summary>Middle of the road in metres right of the centre, and its width.</summary>
            public readonly float[] middle, roadWidth;
            readonly bool closed;
            readonly Vector2[] centre, side;
            readonly float[] trackLine, width, lo, hi, start;
            readonly bool[] gap;

            public float[] Low => lo;
            public float[] High => hi;
            public float[] Start => start;

            public Road(int n, bool closed)
            {
                this.n = n;
                this.closed = closed;
                centre = new Vector2[n];
                side = new Vector2[n];
                refCentre = new Vector2[n];
                refSide = new Vector2[n];
                trackLine = new float[n];
                width = new float[n];
                middle = new float[n];
                roadWidth = new float[n];
                height = new float[n];
                lo = new float[n];
                hi = new float[n];
                gap = new bool[n];
                start = new float[n];
                pinned = new bool[n];
            }

            /// <summary>
            /// Samples the line and probes the road beside it. The bounds keep <paramref name="margin"/> metres from
            /// the edges.
            /// </summary>
            public void Measure(AIRacingLine owner, float margin, int mask)
            {
                for (var i = 0; i < n; i++)
                {
                    var line = owner.SourceOf(owner.SampleDistance(i), out var d);
                    var c = line.GetPoint(d);
                    var right = TrackPath.RightOf(line.GetTangent(d));
                    side[i] = new Vector2(right.x, right.z);
                    centre[i] = new Vector2(c.x, c.z);
                    height[i] = c.y;
                    width[i] = Mathf.Max(1f, line.GetWidth(d));
                    gap[i] = TrackGaps.IsGap(owner.track, line, d);
                }
                SmoothCentre(owner);
                for (var i = 0; i < n; i++)
                {
                    var tangent = refCentre[Index(i + 1)] - refCentre[Index(i - 1)];
                    var right = tangent.sqrMagnitude > 1e-8f ? new Vector2(tangent.y, -tangent.x).normalized : side[i];
                    refSide[i] = Vector2.Dot(right, side[i]) < 0f ? -right : right;
                    var s = trackLine[i] = Vector2.Dot(centre[i] - refCentre[i], refSide[i]);
                    middle[i] = lo[i] = hi[i] = s;
                    roadWidth[i] = width[i];
                    if (width[i] * 0.5f - margin <= 0f || gap[i]) continue;
                    var c = new Vector3(centre[i].x, height[i], centre[i].y);
                    var across = new Vector3(refSide[i].x, 0f, refSide[i].y);
                    var reachLeft = AIRoadProbe.Reach(c, -across, width[i] * 0.5f, mask);
                    var reachRight = AIRoadProbe.Reach(c, across, width[i] * 0.5f, mask);
                    lo[i] = s - reachLeft + margin;
                    hi[i] = s + reachRight - margin;
                    if (lo[i] > hi[i]) lo[i] = hi[i] = s + 0.5f * (reachRight - reachLeft);
                    if (reachLeft + reachRight < MinMeasuredWidth) continue;
                    middle[i] = s + 0.5f * (reachRight - reachLeft);
                    roadWidth[i] = Mathf.Max(MinRoadWidth, reachLeft + reachRight);
                }
                LimitFolds();
                for (var i = 0; i < n; i++) start[i] = Mathf.Clamp(0f, lo[i], hi[i]);
            }

            public void KeepCentreAroundGaps(int before, int after)
            {
                for (var i = 0; i < n; i++)
                {
                    if (!gap[i]) continue;
                    for (var k = -before; k <= after; k++)
                    {
                        var j = i + k;
                        if (closed) j = (j % n + n) % n;
                        else if (j < 0 || j >= n) continue;
                        lo[j] = hi[j] = start[j] = trackLine[j];
                    }
                }
            }

            public void Pin(Vector3 world, int i, float[] offset, float[] low, float[] high) =>
                offset[i] = Mathf.Clamp(Vector2.Dot(new Vector2(world.x, world.z) - refCentre[i], refSide[i]), low[i], high[i]);

            /// <summary>Bounds of a line that sweeps from side to side within line 0's bounds.</summary>
            public void Band(float phase, float perSample, float[] squeeze, float slope, out float[] low, out float[] high)
            {
                var cut = new float[n];
                for (var i = 0; i < n; i++)
                {
                    var room = hi[i] - lo[i];
                    cut[i] = room < MinBandRoad ? 0f : (1f - BandShare) * room * squeeze[i];
                }
                for (var pass = 0; pass < (closed ? 2 : 1); pass++)
                {
                    for (var i = 1; i < n + (closed ? 1 : 0); i++) cut[i % n] = Mathf.Min(cut[i % n], cut[i - 1] + slope);
                    for (var i = n - 2; i >= (closed ? -1 : 0); i--) cut[Index(i)] = Mathf.Min(cut[Index(i)], cut[Index(i + 1)] + slope);
                }
                low = new float[n];
                high = new float[n];
                for (var i = 0; i < n; i++)
                {
                    var shift = cut[i] * 0.5f * (1f + Mathf.Sin(phase + i * perSample));
                    low[i] = lo[i] + shift;
                    high[i] = hi[i] - (cut[i] - shift);
                }
            }

            /// <summary>Moves the bounds away from walls the line would cut through. Returns true when a bound moved.</summary>
            public bool AvoidObstacles(float[] offset, float[] low, float[] high, float margin, int mask)
            {
                var moved = false;
                var last = closed ? n : n - 1;
                for (var i = 0; i < last; i++)
                {
                    var j = Index(i + 1);
                    if (gap[i] || gap[j]) continue;
                    var a = Point(i, offset);
                    var b = Point(j, offset);
                    var from = new Vector3(a.x, height[i] + ObstacleHeight, a.y);
                    var chord = new Vector3(b.x, height[j] + ObstacleHeight, b.y) - from;
                    var length = chord.magnitude;
                    if (length < 1e-3f || !Physics.SphereCast(from, ObstacleRadius, chord / length, out var hit, length, mask, QueryTriggerInteraction.Ignore))
                        continue;
                    if (hit.collider.attachedRigidbody != null || (!AIObstacleClassifier.IsWall(hit.collider) && Mathf.Abs(hit.normal.y) >= AIObstacleClassifier.SteepNormalY))
                        continue;
                    var at = new Vector2(hit.point.x, hit.point.z);
                    moved |= Keep(i, at, offset, low, high, margin) | Keep(j, at, offset, low, high, margin);
                }
                return moved;
            }

            bool Keep(int i, Vector2 at, float[] offset, float[] low, float[] high, float margin)
            {
                if (pinned[i]) return false;
                var across = Vector2.Dot(at - refCentre[i], refSide[i]);
                if (across >= offset[i])
                {
                    var bound = Mathf.Max(low[i], across - margin);
                    if (bound >= high[i]) return false;
                    high[i] = bound;
                }
                else
                {
                    var bound = Mathf.Min(high[i], across + margin);
                    if (bound <= low[i]) return false;
                    low[i] = bound;
                }
                offset[i] = Mathf.Clamp(offset[i], low[i], high[i]);
                return true;
            }

            public void Solve(float[] offset, float[] low, float[] high, int coarsest)
            {
                var levels = new List<int>(n);
                for (var stride = coarsest; stride >= 1; stride >>= 1)
                {
                    LevelIndices(stride, levels);
                    if (levels.Count < MinLevelSamples) continue;
                    var sweeps = Mathf.CeilToInt(SweepsPerStride * Mathf.Sqrt(stride));
                    for (var sweep = 0; sweep < sweeps; sweep++)
                    {
                        var change = 0f;
                        for (var k = 0; k < levels.Count; k++) Adjust(levels, k, offset, low, high, ref change);
                        if (change < Converged) break;
                    }
                    if (stride > 1) FillBetween(levels, offset, low, high);
                }
            }

            public Vector2[] Points(float[] offset)
            {
                var p = new Vector2[n];
                for (var i = 0; i < n; i++) p[i] = Point(i, offset);
                return p;
            }

            /// <summary>Road edges in metres right of the centre.</summary>
            public void Edges(float margin, out float[] left, out float[] right)
            {
                left = new float[n];
                right = new float[n];
                for (var i = 0; i < n; i++)
                {
                    left[i] = lo[i] - margin;
                    right[i] = hi[i] + margin;
                }
            }

            /// <summary>Curvature in 1/m, positive for bends to the right. <paramref name="span"/> is in samples.</summary>
            public float[] Curvatures(float[] offset, int span)
            {
                var result = new float[n];
                for (var i = 0; i < n; i++)
                {
                    int a = i - span, b = i + span;
                    if (!closed && (a < 0 || b >= n)) continue;
                    result[i] = SignedCurvature(Point(Index(a), offset), Point(i, offset), Point(Index(b), offset), refSide[i]);
                }
                if (closed || n <= 2 * span) return result;
                for (var i = 0; i < span; i++)
                {
                    result[i] = result[span];
                    result[n - 1 - i] = result[n - 1 - span];
                }
                return result;
            }

            Vector2 Point(int i, float[] offset) => refCentre[i] + refSide[i] * offset[i];

            int Index(int i) => closed ? (i % n + n) % n : Mathf.Clamp(i, 0, n - 1);

            void LimitFolds()
            {
                for (var i = 0; i < n; i++)
                {
                    for (var step = -1; step <= 1; step += 2)
                    {
                        var j = i + step;
                        if (closed) j = (j % n + n) % n;
                        else if (j < 0 || j >= n) continue;
                        var turn = Cross(refSide[i], refSide[j]);
                        if (Mathf.Abs(turn) < 1e-6f) continue;
                        var at = Cross(refCentre[j] - refCentre[i], refSide[j]) / turn;
                        if (at > 0f) hi[i] = Mathf.Min(hi[i], at - FoldMargin);
                        else lo[i] = Mathf.Max(lo[i], at + FoldMargin);
                    }
                    if (lo[i] > hi[i]) lo[i] = hi[i] = 0.5f * (lo[i] + hi[i]);
                }
            }

            void SmoothCentre(AIRacingLine owner)
            {
                var weights = 0f;
                for (var k = -SmoothSamples; k <= SmoothSamples; k++) weights += Weight(k);
                for (var i = 0; i < n; i++)
                {
                    var sum = Vector2.zero;
                    for (var k = -SmoothSamples; k <= SmoothSamples; k++) sum += Centre(owner, i + k) * Weight(k);
                    refCentre[i] = sum / weights;
                }
            }

            Vector2 Centre(AIRacingLine owner, int i)
            {
                if (closed || (i >= 0 && i < n)) return centre[Index(i)];
                var c = owner.SourceOf(owner.SampleDistance(i), out var d).GetPoint(d);
                return new Vector2(c.x, c.z);
            }

            static float Weight(int k) => Mathf.Exp(-0.5f * (k / SmoothSigma) * (k / SmoothSigma));

            void Adjust(List<int> idx, int k, float[] offset, float[] low, float[] high, ref float change)
            {
                var m = idx.Count;
                var i = idx[k];
                if (pinned[i] || (!closed && (k == 0 || k == m - 1))) return;
                var before = Point(idx[Wrap(k - 1, m)], offset);
                var at = Point(i, offset);
                var after = Point(idx[Wrap(k + 1, m)], offset);
                var bendBefore = !closed && k < 2 ? 0f : Bend(Point(idx[Wrap(k - 2, m)], offset), before, at);
                var bendAfter = !closed && k > m - 3 ? 0f : Bend(at, after, Point(idx[Wrap(k + 2, m)], offset));
                var lengthBefore = (at - before).magnitude;
                var lengthAfter = (after - at).magnitude;
                var target = (lengthAfter * bendBefore + lengthBefore * bendAfter) / Mathf.Max(1e-6f, lengthBefore + lengthAfter);
                var chord = after - before;
                var across = Cross(chord, refSide[i]);
                if (Mathf.Abs(across) < 1e-6f) return;
                var o = -Cross(chord, refCentre[i] - before) / across;
                var slope = Bend(before, refCentre[i] + refSide[i] * (o + NewtonStep), after);
                if (Mathf.Abs(slope) > 1e-9f) o += NewtonStep / slope * target;
                var security = lengthBefore * lengthAfter / SecurityScale;
                float from = low[i] + security, to = high[i] - security;
                if (from > to) from = to = 0.5f * (low[i] + high[i]);
                o = Mathf.Clamp(o, from, to);
                change = Mathf.Max(change, Mathf.Abs(o - offset[i]));
                offset[i] = o;
            }

            void LevelIndices(int stride, List<int> into)
            {
                into.Clear();
                for (var i = 0; i < n; i += stride) into.Add(i);
                if (!closed && into[into.Count - 1] != n - 1) into.Add(n - 1);
            }

            void FillBetween(List<int> idx, float[] offset, float[] low, float[] high)
            {
                var m = idx.Count;
                for (var k = 0; k < m; k++)
                {
                    var i = idx[k];
                    var j = k + 1 < m ? idx[k + 1] : closed ? idx[0] + n : -1;
                    if (j < 0) continue;
                    for (var x = i + 1; x < j; x++)
                    {
                        var at = x % n;
                        if (pinned[at]) continue;
                        offset[at] = Mathf.Clamp(Mathf.Lerp(offset[i], offset[j % n], (x - i) / (float)(j - i)), low[at], high[at]);
                    }
                }
            }

            int Wrap(int k, int m) => closed ? (k % m + m) % m : Mathf.Clamp(k, 0, m - 1);

            static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

            static float Bend(Vector2 prev, Vector2 at, Vector2 next)
            {
                var toNext = next - at;
                var toPrev = prev - at;
                var chord = next - prev;
                var product = Mathf.Sqrt(toNext.sqrMagnitude * toPrev.sqrMagnitude * chord.sqrMagnitude);
                return product > 1e-12f ? 2f * Cross(toNext, toPrev) / product : 0f;
            }

            static float SignedCurvature(Vector2 a, Vector2 b, Vector2 c, Vector2 right)
            {
                var k = Mathf.Abs(Bend(a, b, c));
                return Vector2.Dot(0.5f * (a + c) - b, right) >= 0f ? k : -k;
            }
        }
    }
}
