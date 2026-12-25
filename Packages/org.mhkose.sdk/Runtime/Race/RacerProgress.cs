using System.Collections.Generic;
using MHK.Karts;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Tracks a kart's laps, distance and last safe respawn point. <see cref="Validation.LapReplay"/> repeats this logic for
    /// ghosts, so change both together.
    /// </summary>
    [RequireComponent(typeof(Kart))]
    public class RacerProgress : MonoBehaviour
    {
        /// <summary>Metres driven since the first crossing of the line. It is negative on the grid behind the line.</summary>
        public float RaceDistance { get; private set; }
        /// <summary>Current lap, starting at 1. It is 0 before the first crossing of the line.</summary>
        public int Lap { get; private set; }
        public bool Finished { get; private set; }
        public float FinishTime { get; private set; }
        /// <summary>Laps completed at the finish. It can be fewer than the race has when an online race ends early.</summary>
        public int FinishedLaps { get; private set; }
        /// <summary>The racer finishes with its next completed lap.</summary>
        public bool FinishesAtLine { get; private set; }
        /// <summary>Race position, where 1 is the leader.</summary>
        public int Position { get; internal set; } = 1;
        public bool WrongWay { get; private set; }
        /// <summary>Main-line distance in metres where the kart was last safely on the track.</summary>
        public float LastSafeDistance { get; private set; }
        /// <summary>Distance in metres along the main line. On an alternative route it is the matching main-line distance.</summary>
        public float PathDistance { get; private set; }
        /// <summary>Horizontal distance in metres from the line or route the kart follows.</summary>
        public float LateralOffset { get; private set; }
        /// <summary>How many metres the kart is off the road. It is 0 on the road, and height differences count extra.</summary>
        public float OffRouteDistance { get; private set; }
        /// <summary>Segment of the main line that the kart is on.</summary>
        public int PathSegment => segment;
        /// <summary>Null on the main line.</summary>
        public TrackPath CurrentBranch => branch >= 0 && track != null ? track.Routes[branch] : null;
        /// <summary>Distance in metres along <see cref="CurrentBranch"/>.</summary>
        public float BranchDistance => branchDistance;
        /// <summary>Driving direction of the line or route the kart follows. Zero without a main line.</summary>
        public Vector3 LineTangent(float smoothing = 2f)
        {
            var route = CurrentBranch;
            if (route != null) return route.GetTangent(branchDistance, smoothing);
            return track != null && track.HasMainPath ? track.MainPath.GetTangent(PathDistance, smoothing) : Vector3.zero;
        }
        public List<float> LapTimes { get; } = new();
        public float BestLap { get; private set; } = -1f;
        /// <summary>Respawn pose set by a track zone. It is cleared once the kart is back on the racing line.</summary>
        public Pose? RespawnOverride { get; private set; }
        /// <summary>Seconds since GO, counted in whole physics steps so that it does not drift.</summary>
        public float RaceClock => raceClock;
        /// <summary>Race time in seconds at which the current lap started.</summary>
        public float LapStartTime => lapStartTime;

        public void SetRespawnOverride(Pose pose) => RespawnOverride = pose;

        /// <summary>True for another online player, whose laps come from their own game and whose finish comes from the server.</summary>
        public bool Remote { get; private set; }

        /// <summary>Takes over the lap and distance that a remote racer's game reported.</summary>
        public void ApplyRemote(int lap, float raceDistance)
        {
            Remote = true;
            if (Finished) return;
            Lap = Mathf.Clamp(lap, 0, totalLaps);
            RaceDistance = raceDistance;
        }

        /// <summary>
        /// True for a computer driver that runs on another player's game. Laps are still counted here in case this game takes
        /// over, but only the server can finish the kart.
        /// </summary>
        public bool Mirror { get; private set; }
        int mirrorLap;
        float mirrorDistance;

        /// <summary>Takes over the lap and distance that the kart's host reported.</summary>
        public void ApplyMirror(int lap, float raceDistance)
        {
            Mirror = true;
            mirrorLap = Mathf.Clamp(lap, 0, totalLaps);
            mirrorDistance = raceDistance;
            if (Finished) return;
            Lap = mirrorLap;
            RaceDistance = mirrorDistance;
        }

        /// <summary>Call this when this game takes over a mirrored kart. A finish that the old host never reported happens now.</summary>
        public void StopMirror()
        {
            if (!Mirror) return;
            Mirror = false;
            if (!Finished && track != null && crossings - 1 >= totalLaps) Finish(lapStartTime, totalLaps);
        }

        internal void RestoreMotion(int lap, float distance)
        {
            Mirror = Remote = false;
            if (Finished) return;
            Lap = crossings = Mathf.Clamp(lap, 0, totalLaps);
            RaceDistance = distance;
            lapsCounted = crossings;
            var completed = Mathf.Max(0, crossings - 1);
            if (LapTimes.Count > completed)
            {
                for (var i = completed; i < LapTimes.Count; i++) lapStartTime -= LapTimes[i];
                LapTimes.RemoveRange(completed, LapTimes.Count - completed);
                BestLap = -1f;
                foreach (var duration in LapTimes)
                    if (BestLap < 0f || duration < BestLap) BestLap = duration;
            }
            if (track == null || !track.HasMainPath) return;
            var path = track.MainPath;
            lapDistance = Mathf.Clamp(distance - (crossings - 1) * path.Length, 0f, path.Length);
            lineSide = SideOfLine(lapDistance);
            stage = 0;
            while (stage < path.CheckpointCount && lapDistance >= path.GetCheckpointDistance(stage)) stage++;
            lastCrossForward = crossings > 0 && lineSide >= 0f;
            undoStage = -1;
            LastSafeDistance = lapDistance;
            safeBranch = -1;
            RespawnOverride = null;
            ResetProjection();
        }

        /// <summary>Makes the racer finish with its next completed lap, even if the race has more laps.</summary>
        public void FinishAtNextLine() => FinishesAtLine = true;

        /// <summary>Takes over the lap times in seconds that a remote racer reported.</summary>
        public void SetRemoteLapTimes(IReadOnlyList<float> laps)
        {
            LapTimes.Clear();
            BestLap = -1f;
            for (var i = 0; i < laps.Count; i++)
            {
                LapTimes.Add(laps[i]);
                if (BestLap < 0f || laps[i] < BestLap) BestLap = laps[i];
            }
        }

        public event System.Action<RacerProgress> FinishedRace;

        /// <summary>Metres around the finish line within which crossings are measured against the line itself.</summary>
        const float LineZone = 25f;
        /// <summary>Metres a kart must drive back behind a checkpoint before it no longer counts as passed.</summary>
        const float KeyHysteresis = 5f;
        /// <summary>Metres by which another route must be closer before the kart switches to it.</summary>
        const float RouteHysteresis = 1f;
        const float ReacquireInterval = 0.2f;
        const float ReacquireMinScore = 8f;
        const float ReacquireGain = 0.6f;
        const float BaseAllowance = 3f;
        const float AllowanceSpeedFactor = 3f;
        const float JunctionMargin = 0.5f;
        const float OffMainRoadMax = 4f;
        const float BranchBoundsMinWidth = 10f;
        const float BranchBoundsWidths = 2f;
        const float BranchTolerance = 30f;
        const float BranchToleranceSpanShare = 0.5f;
        const float LineNearShare = 0.25f;
        const float TangentSmoothing = 3f;
        /// <summary>Cosine of the angle to the driving direction beyond which a kart faces the wrong way.</summary>
        const float WrongWayCos = -0.7071f;
        /// <summary>Distance from the line in road widths up to which a position counts as safe for respawns.</summary>
        const float SafeLateralWidths = 1.5f;

        Kart kart;
        TrackRuntime track;
        int segment = -1;
        int branch = -1;
        int branchSegment = -1;
        float branchDistance;
        int safeBranch = -1;
        float safeBranchDistance;
        float lapDistance;
        float lineSide;
        float reacquireTimer;
        bool relocate;
        float routeScore;

        int crossings;
        int lapsCounted;
        int stage;
        int undoStage;
        bool lastCrossForward;

        int totalLaps = 3;
        float raceClock;
        int clockTicks;
        float lapStartTime;
        float wrongWayTimer;
        bool running;

        void Awake() => kart = GetComponent<Kart>();

        /// <summary>Resets the racer for a new race. Call it when the kart stands on the grid.</summary>
        public void Begin(TrackRuntime t, int laps)
        {
            track = t;
            totalLaps = laps;
            segment = -1;
            branch = -1;
            safeBranch = -1;
            relocate = false;
            Locate(true);
            var len = track.MainPath.Length;
            var rawLap = PathDistance;
            lineSide = SideOfLine(rawLap);
            lapDistance = DistanceInLap(rawLap, lineSide);
            InitLapState(len);
            Lap = Mathf.Min(crossings, totalLaps);
            RaceDistance = (crossings - 1) * len + lapDistance;
            LastSafeDistance = PathDistance;
            Finished = false;
            FinishTime = 0f;
            FinishedLaps = 0;
            FinishesAtLine = false;
            WrongWay = false;
            wrongWayTimer = 0f;
            LapTimes.Clear();
            BestLap = -1f;
        }

        void InitLapState(float len)
        {
            var path = track.MainPath;
            if (lapDistance > len * 0.5f)
            {
                crossings = 0;
                stage = path.CheckpointCount;
            }
            else
            {
                crossings = 1;
                stage = 0;
                while (stage < path.CheckpointCount && lapDistance >= path.GetCheckpointDistance(stage)) stage++;
            }
            lapsCounted = crossings;
            undoStage = -1;
            lastCrossForward = false;
        }

        public void StartClock()
        {
            running = true;
            raceClock = 0;
            clockTicks = 0;
            lapStartTime = 0;
        }

        public void StopClock() => running = false;

        /// <summary>Moves this racer's clock when the race ticks are corrected to the server clock.</summary>
        public void ShiftClock(int ticks)
        {
            if (!running) return;
            clockTicks = Mathf.Max(0, clockTicks + ticks);
            raceClock = (float)(clockTicks * (double)Time.fixedDeltaTime);
        }

        void FixedUpdate()
        {
            if (track == null || !track.HasMainPath) return;
            var dt = Time.fixedDeltaTime;
            if (running) raceClock = (float)(++clockTicks * (double)dt);

            var prevLap = lapDistance;
            var prevSide = lineSide;
            Locate(relocate);
            relocate = false;
            UpdateLap(prevLap, prevSide, dt);
            var line = CurrentBranch;
            UpdateWrongWay(line, dt);
            UpdateSafePoint(line);
        }

        void UpdateWrongWay(TrackPath line, float dt)
        {
            var tangent = line != null ? line.GetTangent(branchDistance, TangentSmoothing) : track.MainPath.GetTangent(PathDistance, TangentSmoothing);
            var facing = Vector3.Dot(transform.forward, tangent);
            if (facing < WrongWayCos) wrongWayTimer += dt;
            else wrongWayTimer = 0f;
            WrongWay = wrongWayTimer > Core.GameRoot.Instance.Config.wrongWaySeconds;
        }

        static bool InBattle => RaceManager.Current != null && RaceManager.Current.IsBattle;

        void UpdateSafePoint(TrackPath line)
        {
            var width = line != null ? line.GetWidth(branchDistance) : track.MainPath.GetWidth(PathDistance);
            OffRouteDistance = Mathf.Max(0f, routeScore - 0.5f * width);
            if (kart == null || !kart.Physics.IsGrounded || !(LateralOffset < width * SafeLateralWidths) || (WrongWay && !InBattle)) return;
            LastSafeDistance = PathDistance;
            safeBranch = branch;
            safeBranchDistance = branchDistance;
            RespawnOverride = null;
        }

        void Locate(bool reset)
        {
            var path = track.MainPath;
            var pos = transform.position;
            var alts = track.Routes;
            if (branch >= 0 && branch < alts.Count) segment = path.SegmentAt(track.MapToMain(branch, branchDistance));
            else branch = -1;
            var allowance = ProjectionAllowance();
            var dMain = path.Track(pos, ref segment, reset ? float.NaN : PathDistance, allowance, out var latMain, out var scoreMain);
            ReacquireIfLost(path, pos, reset, ref dMain, ref latMain, ref scoreMain);
            if (branch >= 0 && TryStayOnBranch(alts[branch], pos, reset, allowance, scoreMain))
            {
                if (OffRoad(alts[branch], branchDistance, LateralOffset)) TryEnterBranch(path, pos, reset, routeScore, branch);
                return;
            }
            if ((reset || OffRoad(path, dMain, latMain)) && TryEnterBranch(path, pos, reset, scoreMain, -1)) return;
            SetProjection(dMain, latMain, scoreMain);
        }

        static bool OffRoad(TrackPath line, float distance, float lateral) => lateral > Mathf.Min(0.5f * line.GetWidth(distance), OffMainRoadMax);

        float ProjectionAllowance()
        {
            var speed = kart != null && kart.Physics != null && kart.Physics.Body != null ? kart.Physics.Body.linearVelocity.magnitude : 0f;
            return BaseAllowance + AllowanceSpeedFactor * speed * Time.fixedDeltaTime;
        }

        void ReacquireIfLost(TrackPath path, Vector3 pos, bool reset, ref float dMain, ref float latMain, ref float scoreMain)
        {
            reacquireTimer -= Time.fixedDeltaTime;
            var onRoute = !reset && branch >= 0;
            var current = onRoute ? routeScore : scoreMain;
            var width = onRoute ? track.Routes[branch].GetWidth(branchDistance) : path.GetWidth(dMain);
            if (!(reset || (reacquireTimer <= 0f && current > Mathf.Max(ReacquireMinScore, width)))) return;
            reacquireTimer = ReacquireInterval;
            var g = -1;
            var dG = path.Project(pos, ref g, out var latG, out var scoreG);
            if (!(scoreG < current * ReacquireGain)) return;
            if (onRoute) branch = -1;
            segment = g;
            dMain = dG;
            latMain = latG;
            scoreMain = scoreG;
        }

        bool TryStayOnBranch(TrackPath alt, Vector3 pos, bool reset, float allowance, float scoreMain)
        {
            var dA = alt.Track(pos, ref branchSegment, reset ? float.NaN : branchDistance, allowance, out var latA, out var scoreA);
            var atJunction = dA <= JunctionMargin || dA >= alt.Length - JunctionMargin;
            if ((atJunction && scoreMain <= scoreA + RouteHysteresis) || scoreMain + RouteHysteresis < scoreA)
            {
                branch = -1;
                return false;
            }
            branchDistance = dA;
            SetProjection(track.MapToMain(branch, dA), latA, scoreA);
            return true;
        }

        bool TryEnterBranch(TrackPath path, Vector3 pos, bool reset, float scoreToBeat, int current)
        {
            var alts = track.Routes;
            var best = -1;
            var bestScore = scoreToBeat - RouteHysteresis;
            float bestD = 0f, bestLat = 0f;
            var bestSeg = -1;
            for (var i = 0; i < alts.Count; i++)
            {
                var alt = alts[i];
                if (i == current || alt == null || alt.Count < 2) continue;
                var bounds = alt.WorldBounds;
                bounds.Expand(BranchBoundsWidths * Mathf.Max(BranchBoundsMinWidth, alt.GetNodeWidth(0)));
                if (!bounds.Contains(pos)) continue;
                var h = -1;
                var dA = alt.Project(pos, ref h, out var latA, out var scoreA);
                if (scoreA >= bestScore || dA <= JunctionMargin || dA >= alt.Length - JunctionMargin) continue;
                if (!reset && !CoversLapPosition(path, i, dA)) continue;
                best = i;
                bestScore = scoreA;
                bestD = dA;
                bestLat = latA;
                bestSeg = h;
            }
            if (best < 0) return false;
            branch = best;
            branchSegment = bestSeg;
            branchDistance = bestD;
            SetProjection(track.MapToMain(best, bestD), bestLat, bestScore);
            return true;
        }

        bool CoversLapPosition(TrackPath path, int route, float routeDistance)
        {
            var tolerance = BranchTolerance + BranchToleranceSpanShare * track.BranchSpan(route);
            return !(Mathf.Abs(path.Delta(PathDistance, track.MapToMain(route, routeDistance))) > tolerance);
        }

        void SetProjection(float pathDistance, float lateral, float score)
        {
            PathDistance = pathDistance;
            LateralOffset = lateral;
            routeScore = score;
        }

        float SignedLapOffset(float lap)
        {
            var len = track.MainPath.Length;
            return lap > len * 0.5f ? lap - len : lap;
        }

        float SideOfLine(float lap)
        {
            var s = SignedLapOffset(lap);
            return Mathf.Abs(s) < LineZone ? track.MainPath.SignedDistanceToFinish(transform.position) : s;
        }

        float DistanceInLap(float lap, float side)
        {
            var len = track.MainPath.Length;
            if (Mathf.Abs(SignedLapOffset(lap)) >= LineZone) return lap;
            return side >= 0f ? side : len + side;
        }

        void UpdateLap(float prevLap, float prevSide, float dt)
        {
            var len = track.MainPath.Length;
            var rawLap = PathDistance;
            lineSide = SideOfLine(rawLap);
            lapDistance = DistanceInLap(rawLap, lineSide);
            if (Finished || Remote) return;

            var near = Mathf.Abs(prevSide) < len * LineNearShare && Mathf.Abs(lineSide) < len * LineNearShare;
            if (near && prevSide < 0f && lineSide >= 0f)
            {
                var frac = prevSide / (prevSide - lineSide);
                CrossForward(raceClock - dt * (1f - frac));
            }
            else if (near && prevSide >= 0f && lineSide < 0f) CrossBackward();
            else UpdateKeys(prevLap, lapDistance, len);
            if (!Finished) RaceDistance = (crossings - 1) * len + lapDistance;
            if (Mirror && !Finished)
            {
                Lap = mirrorLap;
                RaceDistance = mirrorDistance;
            }
        }

        void UpdateKeys(float prevLap, float lap, float len)
        {
            if (Mathf.Abs(lap - prevLap) > len * 0.5f) return;
            var path = track.MainPath;
            var n = path.CheckpointCount;
            while (stage < n && prevLap < path.GetCheckpointDistance(stage) && lap >= path.GetCheckpointDistance(stage)) stage++;
            while (stage > 0 && lap < path.GetCheckpointDistance(stage - 1) - KeyHysteresis) stage--;
        }

        void CrossForward(float crossTime)
        {
            lastCrossForward = true;
            if (stage < track.MainPath.CheckpointCount)
            {
                undoStage = stage;
                stage = 0;
                return;
            }
            stage = 0;
            undoStage = -1;
            crossings++;
            Lap = Mathf.Min(crossings, totalLaps);
            if (crossings <= lapsCounted) return;
            lapsCounted = crossings;
            if (crossings == 1)
            {
                lapStartTime = crossTime;
                return;
            }
            if (running) RecordLap(crossTime);
            if (Mirror) return;
            if (crossings - 1 >= totalLaps) Finish(crossTime, totalLaps);
            else if (FinishesAtLine) Finish(crossTime, crossings - 1);
        }

        void RecordLap(float crossTime)
        {
            var lapTime = crossTime - lapStartTime;
            LapTimes.Add(lapTime);
            if (BestLap < 0 || lapTime < BestLap) BestLap = lapTime;
            lapStartTime = crossTime;
        }

        void Finish(float crossTime, int laps)
        {
            Finished = true;
            FinishTime = crossTime;
            FinishedLaps = laps;
            RaceDistance = laps * track.MainPath.Length;
            FinishedRace?.Invoke(this);
        }

        void CrossBackward()
        {
            if (lastCrossForward && stage == 0)
            {
                if (undoStage < 0)
                {
                    crossings--;
                    stage = track.MainPath.CheckpointCount;
                }
                else stage = undoStage;
            }
            else stage = 0;
            lastCrossForward = false;
            Lap = Mathf.Clamp(crossings, 0, totalLaps);
        }

        /// <summary>
        /// Respawn pose at a main-line distance, usually a bit before <see cref="LastSafeDistance"/>. It lies on the
        /// alternative route if the kart was last safe on one.
        /// </summary>
        public Pose GetRespawnPose(float distance, float lateralOffset = 0f)
        {
            if (track == null) return new Pose(transform.position, transform.rotation);
            ResolveSafeLine(distance, out var line, out var d);
            return track.GetRespawnPose(line, d, lateralOffset);
        }

        /// <summary>
        /// Moves a respawn distance back so that <paramref name="runUp"/> metres of road lie before the next jump. A kart
        /// needs them to get up to speed.
        /// </summary>
        public float BeforeGaps(float distance, float runUp)
        {
            if (track == null) return distance;
            for (var ahead = 0f; ahead < runUp; ahead += TrackGaps.Step)
                if (IsGap(distance + ahead)) return distance - (runUp - ahead);
            return distance;
        }

        bool IsGap(float distance)
        {
            ResolveSafeLine(distance, out var line, out var d);
            return TrackGaps.IsGap(track, line, d);
        }

        void ResolveSafeLine(float distance, out TrackPath line, out float lineDistance)
        {
            var alts = track.Routes;
            line = track.MainPath;
            lineDistance = distance;
            if (safeBranch < 0 || safeBranch >= alts.Count || alts[safeBranch] == null) return;
            var d = safeBranchDistance + (distance - LastSafeDistance);
            if (d >= 0f && track.IsRouteCut(safeBranch, d)) return;
            if (d >= 0f) line = alts[safeBranch];
            lineDistance = d >= 0f ? d : track.BranchJoinStart(safeBranch) + d;
        }

        /// <summary>Call this after teleporting the kart, so that its place on the track is searched again.</summary>
        public void ResetProjection()
        {
            if (track == null) return;
            relocate = true;
            branch = safeBranch;
            branchDistance = safeBranchDistance;
            branchSegment = -1;
            segment = track.MainPath.SegmentAt(LastSafeDistance);
        }

        /// <summary>Finishes a racer that did not cross the line. Does nothing if it has already finished.</summary>
        public void ForceFinish(float estimatedTime)
        {
            if (Finished) return;
            Finished = true;
            FinishTime = estimatedTime;
            FinishedLaps = totalLaps;
            FinishedRace?.Invoke(this);
        }

        /// <summary>Applies the finish the server accepted. It replaces the time of a finish that was already seen here.</summary>
        public void ServerFinish(float time, int laps)
        {
            FinishedLaps = Mathf.Clamp(laps, 0, totalLaps);
            if (Finished)
            {
                FinishTime = time;
                return;
            }
            Finished = true;
            FinishTime = time;
            if (track != null && track.HasMainPath && laps > 0) RaceDistance = FinishedLaps * track.MainPath.Length;
            FinishedRace?.Invoke(this);
        }
    }
}
