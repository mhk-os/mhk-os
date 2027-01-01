using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Sweeps the lanes ahead of a computer driver for walls and props.</summary>
    internal sealed class AIFeelers
    {
        const int LaneCount = 7;
        const float GroundClearance = 0.25f, KerbHeight = 0.15f;
        const float GroundSearch = 1.5f, VoidDepth = 4f;
        const float MaxLeg = 6f, MinLeg = 1.5f, LegSag = 0.15f;
        const int MinLegs = 3, MaxLegs = 64;
        const float GrazeAngle = 10f;
        const float KartProbeAbove = 1f, KartProbeDepth = 2f, MaxLift = 2f;
        const float LaneBlendRate = 1.5f, MinLegLength = 0.01f, SideRayShare = 0.8f;
        const float MinAheadScale = 0.3f, AheadScaleStep = 0.35f, MinChord = 3f, MinChordLength = 0.5f;
        const float ChordRadiusShare = 0.8f, ChordTolerance = 0.3f;
        const float SwerveCost = 0.5f, SwitchMargin = 0.5f, LoosePenaltyShare = 0.3f, LoosePenalty = 2f, FreeLaneBonus = 4f;
        static readonly float GrazeSin = Mathf.Sin(GrazeAngle * Mathf.Deg2Rad);

        [NoAutoStaticsCleanup] static readonly RaycastHit[] Hits = new RaycastHit[32];

        readonly AIRouteFollower line;
        readonly float[] clearance = new float[LaneCount];
        readonly float[] looseAhead = new float[LaneCount];
        readonly float[] wallDistance = new float[LaneCount];
        readonly float[] roadEdgeDistance = new float[LaneCount];
        readonly float[] legEnds = new float[MaxLegs];
        int legCount;
        bool valid;
        float laneShift;

        public AIFeelers(AIRouteFollower line) => this.line = line;

        /// <summary>Metres covered by the last scan. A lane with this much clearance is free.</summary>
        public float Range { get; private set; }

        /// <summary>
        /// Factor for the steering look-ahead. It is below 1 when the straight way to the steering target cuts through
        /// a wall.
        /// </summary>
        public float AheadScale { get; private set; } = 1f;

        /// <summary>Moving bodies up to <paramref name="looseMass"/> kg count as loose props.</summary>
        public void Scan(Transform kart, float range, float steerAhead, float laneU, float radius, int mask, float looseMass)
        {
            AIObstacleClassifier.Prepare(looseMass);
            if (!GroundProbe.Down(kart.position, KartProbeAbove, KartProbeDepth, mask, out var ground))
            {
                valid = false;
                AheadScale = 1f;
                return;
            }
            var height = radius + GroundClearance;
            var lift = Vector3.up * (Mathf.Clamp(ground.point.y - line.Point(0f, laneU).y, -MaxLift, MaxLift) + height);
            var origin = ground.point + Vector3.up * height;
            Range = range;
            laneShift = line.RoadShift(0f);
            PlanLegs(range);
            var scan = new ScanContext(origin, lift, height, radius, mask, range, laneU, line.GapWithin(range + MaxLeg));
            for (var i = 0; i < LaneCount; i++) ScanLane(i, scan);
            AheadScale = ChordScale(scan, steerAhead);
            valid = true;
        }

        /// <summary>
        /// The free lane closest to <paramref name="desired"/>, or the one with the most room when none is free.
        /// <paramref name="clear"/> is the free distance in it in metres.
        /// </summary>
        public float ChooseLane(float desired, float width, out float clear, out bool obstructed)
        {
            clear = Range;
            obstructed = false;
            if (!valid) return desired;
            var own = Mathf.Min(ClearanceAt(wallDistance, desired), roadEdgeDistance[NearestLane(desired)]);
            var ownLoose = Mathf.Min(ClearanceAt(looseAhead, desired), own);
            clear = own;
            obstructed = ownLoose < Range - 0.01f;
            if (!obstructed) return desired;
            var best = desired;
            var bestScore = Score(own, ownLoose, 0f);
            for (var i = 0; i < LaneCount; i++)
            {
                var u = LaneU(i);
                var score = Score(clearance[i], Mathf.Min(looseAhead[i], clearance[i]), Mathf.Abs(u - desired) * width);
                if (score <= bestScore + SwitchMargin) continue;
                best = u;
                bestScore = score;
                clear = clearance[i];
            }
            return best;
        }

        /// <summary>Metres the lane is free, or <see cref="Range"/> when nothing is known to be in the way.</summary>
        public float FreeAhead(float u) => valid ? Mathf.Min(ClearanceAt(wallDistance, u), roadEdgeDistance[NearestLane(u)]) : Range;

        void ScanLane(int i, in ScanContext s)
        {
            var u = LaneU(i);
            var from = s.Origin;
            var travelled = 0f;
            float free = s.Range, looseFree = s.Range, onRoad = s.Range;
            for (var k = 0; k < legCount; k++)
            {
                var f = legEnds[k] / s.Range;
                var to = FollowGround(line.Point(legEnds[k], Mathf.Lerp(s.LaneU, u, Mathf.Min(1f, f * LaneBlendRate))) + s.Lift, s.Height, s.Mask,
                    out var solid);
                var leg = to - from;
                var length = leg.magnitude;
                if (length < MinLegLength) continue;
                var dir = leg / length;
                var hit = Mathf.Min(Sweep(from, dir, length, s.Radius, s.Mask, out var looseHit, true),
                    LowWall(from, dir, length, s.Height, s.Radius, s.Mask));
                if (looseHit < length) looseFree = Mathf.Min(looseFree, travelled + looseHit);
                if (hit < length)
                {
                    free = Mathf.Min(s.Range, travelled + hit);
                    break;
                }
                if (!solid && !s.GapNear)
                {
                    onRoad = Mathf.Min(s.Range, travelled + length);
                    break;
                }
                travelled += length;
                from = to;
            }
            wallDistance[i] = free;
            roadEdgeDistance[i] = onRoad;
            clearance[i] = Mathf.Min(free, onRoad);
            looseAhead[i] = Mathf.Min(looseFree, free);
        }

        void PlanLegs(float range)
        {
            legCount = 0;
            var longest = Mathf.Max(MinLeg, Mathf.Min(MaxLeg, range / MinLegs));
            var ahead = 0f;
            while (ahead < range - MinLegLength && legCount < MaxLegs)
            {
                var radius = line.Radius(ahead + 0.5f * MinLeg, out _, out _);
                ahead = Mathf.Min(range, ahead + Mathf.Clamp(Mathf.Sqrt(8f * radius * LegSag), MinLeg, longest));
                legEnds[legCount++] = ahead;
            }
        }

        float ChordScale(in ScanContext s, float steerAhead)
        {
            for (var scale = 1f; scale >= MinAheadScale; scale -= AheadScaleStep)
            {
                var target = FollowGround(line.Point(Mathf.Max(MinChord, steerAhead * scale), s.LaneU) + s.Lift, s.Height, s.Mask, out _);
                var chord = target - s.Origin;
                var length = chord.magnitude;
                if (length < MinChordLength || Sweep(s.Origin, chord / length, length, s.Radius * ChordRadiusShare, s.Mask, out _) >= length - ChordTolerance)
                    return scale;
            }
            return MinAheadScale;
        }

        internal static float LowWall(Vector3 from, Vector3 direction, float length, float height, float radius, int mask)
        {
            var best = length;
            var across = Vector3.Cross(Vector3.up, direction).normalized * (SideRayShare * radius);
            var low = from + Vector3.up * (KerbHeight - height);
            for (var s = -1; s <= 1; s += 2)
            {
                if (!Physics.Raycast(low + across * s, direction, out var hit, best, mask, QueryTriggerInteraction.Ignore)) continue;
                if (Mathf.Abs(hit.normal.y) >= AIObstacleClassifier.SteepNormalY || Vector3.Dot(direction, hit.normal) >= -GrazeSin) continue;
                if (AIObstacleClassifier.IsWall(hit.collider)) best = hit.distance;
            }
            return best;
        }

        static Vector3 FollowGround(Vector3 p, float height, int mask, out bool solid)
        {
            solid = false;
            if (!GroundProbe.Down(p + Vector3.up * (GroundSearch - height), GroundSearch + VoidDepth, mask, out var floor)) return p;
            var surface = TrackSurface.Of(floor.collider);
            solid = surface == null || !surface.kind.IsFall();
            if (floor.distance <= 2f * GroundSearch && floor.normal.y >= AIObstacleClassifier.SteepNormalY) p.y = floor.point.y + height;
            return p;
        }

        float Score(float solidFree, float looseFree, float swerve)
        {
            var free = Range - 0.01f;
            return solidFree - swerve * SwerveCost - (looseFree < free ? Range * LoosePenaltyShare + LoosePenalty : 0f) + (looseFree >= free ? FreeLaneBonus : 0f);
        }

        float LaneU(int i) => Mathf.Lerp(AILanes.DriveMin, AILanes.DriveMax, i / (float)(LaneCount - 1)) - laneShift;

        int NearestLane(float u) =>
            Mathf.Clamp(Mathf.RoundToInt((u + laneShift - AILanes.DriveMin) / (AILanes.DriveMax - AILanes.DriveMin) * (LaneCount - 1)), 0, LaneCount - 1);

        float ClearanceAt(float[] lanes, float u)
        {
            var x = (u + laneShift - AILanes.DriveMin) / (AILanes.DriveMax - AILanes.DriveMin) * (LaneCount - 1);
            if (x <= 0f) return lanes[0];
            if (x >= LaneCount - 1) return lanes[LaneCount - 1];
            var i = (int)x;
            return Mathf.Min(lanes[i], lanes[i + 1]);
        }

        static float Sweep(Vector3 from, Vector3 direction, float length, float radius, int mask, out float loose, bool ignoreGrazing = false)
        {
            var n = Physics.SphereCastNonAlloc(from, radius, direction, Hits, length, mask, QueryTriggerInteraction.Ignore);
            var best = length;
            loose = length;
            for (var i = 0; i < n; i++)
            {
                ref readonly var hit = ref Hits[i];
                if (hit.distance <= 0f) continue;
                var kind = AIObstacleClassifier.Classify(hit);
                if (kind == ObstacleKind.Plain) continue;
                if (kind == ObstacleKind.Loose) loose = Mathf.Min(loose, hit.distance);
                else if (!ignoreGrazing || Vector3.Dot(direction, hit.normal) < -GrazeSin) best = Mathf.Min(best, hit.distance);
            }
            loose = Mathf.Min(loose, best);
            return best;
        }

        readonly struct ScanContext
        {
            public readonly Vector3 Origin, Lift;
            public readonly float Height, Radius, Range, LaneU;
            public readonly int Mask;
            public readonly bool GapNear;

            public ScanContext(Vector3 origin, Vector3 lift, float height, float radius, int mask, float range, float laneU, bool gapNear)
            {
                Origin = origin;
                Lift = lift;
                Height = height;
                Radius = radius;
                Mask = mask;
                Range = range;
                LaneU = laneU;
                GapNear = gapNear;
            }
        }
    }
}
