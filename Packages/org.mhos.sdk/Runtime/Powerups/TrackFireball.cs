using MHK.AI;
using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Fires a ball that follows the road and hits the race leader. It passes through all other karts, and can hit the kart
    /// that fired it if that kart leads.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Track Fireball")]
    public class TrackFireball : ProjectileBehaviour, INetProjectile
    {
        const float MaxSubstepDistance = 0.5f;
        const float Skin = 0.02f;
        const float JunctionMargin = 0.5f;
        const float ForkReach = AIRacingLine.RouteRunOn + 5f;
        const float TargetLaneReach = 12f;
        const float InterceptConeDot = -0.70710678f;
        const float GroundProbeAbove = 2f;
        const float GroundProbeBelow = 30f;
        const float GapDepth = 1f;
        const float MaxGapRun = 12f;
        const float AvoidStep = 0.6f;
        const int AvoidSteps = 4;
        const float WalkableNormalY = 0.5f;

        [Header("Track flight")]
        [Tooltip("Height in metres above the ground at which the ball flies.")]
        [SerializeField] float hoverHeight = 1.2f;
        [Tooltip("Radius in metres of the ball when it hits walls.")]
        [SerializeField] float collisionRadius = 0.2f;
        [Tooltip("Distance in metres ahead of the ball at which it aims for the racing line.")]
        [SerializeField] float lookAhead = 3f;
        [Tooltip("How fast the ball can turn, in degrees per second.")]
        [SerializeField] float turnRateDegrees = 900f;
        [Tooltip("Seconds after a launch at an angle to the road during which the ball turns more slowly.")]
        [SerializeField, Min(0f)] float launchSteeringTime = 0.3f;
        [Tooltip("How fast the ball can turn during the Launch Steering Time, in degrees per second.")]
        [SerializeField, Min(0f)] float launchTurnRateDegrees = 180f;
        [Tooltip("Seconds the ball stops when it hits a wall.")]
        [SerializeField, Min(0f)] float wallPauseTime = 0.14f;
        [Tooltip("Seconds the ball then moves away from the wall before it goes on.")]
        [SerializeField, Min(0f)] float wallRecoveryTime = 0.35f;
        [Tooltip("Child with the model that spins. Its pivot must be in the middle of the ball.")]
        [SerializeField] Transform visual;
        [Tooltip("How fast the Visual spins, in degrees per second.")]
        [SerializeField] float spinDegreesPerSecond = 720f;

        [Header("Leader pursuit")]
        [Tooltip("Distance in metres behind the leader at which the ball starts to slow down.")]
        [SerializeField, Min(0.1f)] float leaderSlowDistance = 4f;
        [Tooltip("Speed of the ball right behind the leader, as a share of the leader's normal top speed. Below 1 the leader " +
                 "can stay ahead of it.")]
        [SerializeField, Range(0.1f, 1f)] float leaderSpeedShare = 0.95f;
        [Tooltip("Seconds after the launch before the ball can go for the kart that fired it.")]
        [SerializeField, Min(0f)] float selfTargetDelay = 1f;
        [Tooltip("Distance in metres by which the ball sways to each side close behind the leader. 0 means it does not sway.")]
        [SerializeField, Min(0f)] float pursuitDriftWidth = 0.65f;
        [Tooltip("Seconds for one sway to both sides.")]
        [SerializeField, Min(0.1f)] float pursuitDriftPeriod = 2.4f;
        [Tooltip("Distance in metres within which the ball steers straight at a leader it can see.")]
        [SerializeField, Min(0.1f)] float leaderInterceptDistance = 10.625f;
        [Tooltip("How fast the ball can turn while it steers straight at the leader, in degrees per second.")]
        [SerializeField, Min(0f)] float leaderInterceptTurnRate = 2700f;

        [Header("Ahead waiting")]
        [Tooltip("Speed in m/s at which the ball creeps along when it is far ahead of the leader.")]
        [SerializeField, Min(0f)] float waitingCreepSpeed = 3f;
        [Tooltip("Speed of the ball just ahead of the leader, as a share of the leader's normal top speed.")]
        [SerializeField, Range(0.1f, 1f)] float waitingNearSpeedShare = 0.85f;
        [Tooltip("Distance in metres ahead of the leader beyond which the ball creeps and waits.")]
        [SerializeField, Min(0.1f)] float waitingPressDistance = 12.75f;
        [Tooltip("Seconds from one creeping move to the next.")]
        [SerializeField, Min(0.01f)] float waitingPulsePeriod = 0.5f;
        [Tooltip("Seconds each creeping move lasts. The ball stands still for the rest of the Waiting Pulse Period.")]
        [SerializeField, Min(0.01f)] float waitingPulseDuration = 0.2f;

        [Header("End effect")]
        [Tooltip("Effect prefab spawned wherever the ball ends.")]
        [SerializeField] GameObject endVfx;
        [Tooltip("Extra effect prefab spawned where the ball hits the leader.")]
        [SerializeField] GameObject impactVfx;

        readonly RaycastHit[] sweepHits = new RaycastHit[16];
        readonly Collider[] overlaps = new Collider[16];
        TrackRuntime track;
        TrackPath main;
        int mainHint = -1, routeHint = -1, routeIndex = -1;
        float mainDistance, routeDistance, raceDistance;
        bool enteredRoute, holding, ownerCleared, spent, angledRelease;
        Vector3 direction, flightCorrection, velocity, recoveryDirection;
        float wallPauseRemaining, wallRecoveryRemaining, gapRun;
        Quaternion visualRotation;
        float spin;

        public bool Flying => isActiveAndEnabled;
        public Vector3 NetPosition => SimulatedPosition;
        public Vector3 NetVelocity => holding ? Vector3.zero : velocity;
        /// <summary>The alternative route the ball has chosen, even before it reaches the fork. Otherwise the main path.</summary>
        public TrackPath FollowedPath => routeIndex >= 0 ? track.Routes[routeIndex] : main;
        /// <summary>Metres along <see cref="FollowedPath"/>. Negative before the fork of an alternative route.</summary>
        public float FollowedDistance => routeIndex >= 0 ? routeDistance : mainDistance;

        public void Correct(Vector3 position, Vector3 newVelocity)
        {
            flightCorrection = CorrectionDelta(SimulatedPosition, position, ref newVelocity);
            newVelocity.y = 0f;
            if (newVelocity.sqrMagnitude > 0.01f) direction = newVelocity.normalized;
        }

        protected internal override float NetHitReach
        {
            get
            {
                if (hitRadius <= 0f) return 0f;
                var reach = 0f;
                var karts = Kart.All;
                for (var i = 0; i < karts.Count; i++)
                {
                    var kart = karts[i];
                    var chassis = kart.Physics.Chassis;
                    if (chassis == null) continue;
                    var bounds = chassis.bounds;
                    reach = Mathf.Max(reach, (bounds.center - kart.transform.position).magnitude + bounds.extents.magnitude);
                }
                return hitRadius + reach;
            }
        }
        protected internal override void OnNetHit(Kart victim) => FinishImpact(SimulatedPosition);

        protected override void OnLaunch()
        {
            track = TrackRuntime.Current;
            main = track != null && track.HasMainPath ? track.MainPath : null;
            ChosenTarget = LeaderTarget();
            direction = Vector3.ProjectOnPlane(Owner.transform.forward, Vector3.up).normalized;
            transform.position = Owner.transform.position + Vector3.up * hoverHeight;
            if (main != null)
            {
                AdoptLaunchRoute();
                raceDistance = Owner.Progress.RaceDistance + main.Delta(Owner.Progress.PathDistance, mainDistance);
                var course = FollowedPath.GetFlatTangent(Mathf.Max(0f, FollowedDistance));
                if (Vector3.Dot(direction, course) <= 0.1f) direction = course;
                angledRelease = Vector3.Angle(direction, course) > 5f;
            }
            if (direction.sqrMagnitude < 0.01f) direction = Vector3.forward;
            var liftFrom = Owner.transform.position + Vector3.up * (collisionRadius + Skin);
            SweepMove(liftFrom, transform.position, out var lifted, out _);
            var clear = Fly(lifted, direction * spawnDistance, null, out var wallNormal);
            if (!clear && main != null) BeginWallRecovery(wallNormal);
            if (visual != null) visualRotation = visual.localRotation;
            PlayLaunch();
            InterpolatePose();
            ownerCleared = !LeaderContact(Owner, transform.position, transform.position, out _);
        }

        protected override void Step(float dt)
        {
            if (spent) return;
            if (TickLifetime(dt, endVfx)) return;
            ChosenTarget = LeaderTarget();
            SpinVisual(dt);
            holding = false;
            velocity = Vector3.zero;
            var target = ChosenTarget;
            var targetReady = target != null && !target.Effects.HasRespawnPending && !target.Effects.RespawnProtected;
            if (flightCorrection.sqrMagnitude > 0.000001f)
            {
                var move = flightCorrection * 0.2f;
                flightCorrection -= move;
                if (!Fly(transform.position, move, targetReady ? target : null, out _, correcting: true))
                    flightCorrection = Vector3.zero;
                if (spent) return;
            }
            if (!ownerCleared && !LeaderContact(Owner, transform.position, transform.position, out _)) ownerCleared = true;
            if (targetReady && TryHitLeader(target, transform.position, transform.position)) return;
            if (main == null)
            {
                holding = true;
                return;
            }
            var rearReach = targetReady ? RearReach(target) : 0f;
            if (wallPauseRemaining > 0f)
            {
                wallPauseRemaining = Mathf.Max(0f, wallPauseRemaining - dt);
                holding = true;
                return;
            }
            var steps = Mathf.Max(1, Mathf.CeilToInt(speed * dt / MaxSubstepDistance));
            var subDt = dt / steps;
            for (var i = 0; i < steps; i++)
            {
                UpdateNavigation();
                if (routeIndex >= 0 && enteredRoute && track.IsRouteCut(routeIndex, routeDistance))
                {
                    holding = true;
                    break;
                }
                var gap = targetReady ? target.Progress.RaceDistance - raceDistance : float.PositiveInfinity;
                var waiting = gap < 0f;
                var travelSpeed = waiting ? WaitingSpeed(target, -gap) : PursuitSpeed(targetReady ? target : null, gap - rearReach);
                if (waiting)
                {
                    if (travelSpeed <= 0f)
                    {
                        holding = true;
                        return;
                    }
                }
                var aim = AimPoint(targetReady ? target : null, rearReach, out var intercepting);
                var desired = Vector3.ProjectOnPlane(aim - transform.position, Vector3.up);
                if (desired.sqrMagnitude < 0.0001f && wallRecoveryRemaining <= 0f) { holding = true; break; }
                var recovering = wallRecoveryRemaining > 0f;
                if (recovering)
                {
                    wallRecoveryRemaining = Mathf.Max(0f, wallRecoveryRemaining - subDt);
                    direction = recoveryDirection;
                    travelSpeed = speed * 0.5f;
                }
                else
                {
                    var turn = Vector3.Angle(direction, desired);
                    var releasing = angledRelease && Age < launchSteeringTime;
                    var steering = releasing ? launchTurnRateDegrees : turnRateDegrees;
                    if (intercepting && !releasing) steering = Mathf.Max(steering, leaderInterceptTurnRate);
                    var turnStep = steering * subDt;
                    direction = Vector3.RotateTowards(direction, desired.normalized, turnStep * Mathf.Deg2Rad, 0f);
                    if (intercepting) turn = Mathf.Max(0f, turn - turnStep);
                    travelSpeed *= Mathf.Clamp01(1f - turn / 100f);
                }
                var clear = Fly(transform.position, direction * (travelSpeed * subDt),
                    targetReady ? target : null, out var wallNormal, subDt);
                if (spent) return;
                if (clear) continue;
                BeginWallRecovery(wallNormal);
                holding = true;
                velocity = Vector3.zero;
                break;
            }
        }

        bool Fly(Vector3 from, Vector3 move, Kart target, out Vector3 wallNormal, float dt = 0f, bool correcting = false)
        {
            var sweep = new ItemSweep(from, from + move);
            var travelled = Vector3.zero;
            do
            {
                var to = sweep.To;
                var overGap = false;
                if (!correcting && sweep.Gate == null)
                {
                    to = Hover(to, out overGap);
                    if (dt > 0f) to.y = Mathf.Max(to.y, sweep.From.y - (sweep.To - sweep.From).magnitude);
                }
                Vector3 reached;
                var clear = correcting
                    ? SweepMove(sweep.From, to, out reached, out wallNormal)
                    : FlyTo(sweep.From, to, out reached, out wallNormal);
                transform.SetPositionAndRotation(reached, Quaternion.LookRotation(direction, Vector3.up));
                if (target != null && TryHitLeader(target, sweep.From, reached)) return false;
                if (dt > 0f)
                {
                    var delta = reached - sweep.From;
                    travelled += delta;
                    if (sweep.Gate != null) travelled = sweep.Gate.PortalRotation * travelled;
                    gapRun = overGap ? gapRun + Vector3.ProjectOnPlane(delta, Vector3.up).magnitude : 0f;
                }
                if (!clear) return false;
            } while (sweep.Next(this));
            if (dt > 0f) velocity = travelled / dt;
            return true;
        }

        internal override void CrossPortal(TrackZone gate, Vector3 exit)
        {
            var turn = gate.PortalRotation;
            direction = turn * direction;
            recoveryDirection = turn * recoveryDirection;
            flightCorrection = turn * flightCorrection;
            base.CrossPortal(gate, exit);
            if (main == null) return;
            var before = mainDistance;
            DropRoute();
            mainHint = -1;
            AdoptLaunchRoute();
            raceDistance += main.WrapDistance(mainDistance - before);
        }

        void BeginWallRecovery(Vector3 normal)
        {
            normal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
            var course = FollowedPath.GetFlatTangent(Mathf.Max(0f, FollowedDistance));
            if (normal.sqrMagnitude < 0.01f) normal = -direction;
            var tangent = Vector3.ProjectOnPlane(course, normal).normalized;
            if (tangent.sqrMagnitude < 0.01f)
            {
                tangent = Vector3.Cross(Vector3.up, normal).normalized;
                if (Vector3.Dot(tangent, direction) < 0f) tangent = -tangent;
            }
            recoveryDirection = (tangent + normal * 0.35f).normalized;
            if (wallRecoveryRemaining <= 0f) wallPauseRemaining = wallPauseTime;
            wallRecoveryRemaining = wallRecoveryTime;
        }

        Kart LeaderTarget()
        {
            var leader = PowerupTargeting.RaceLeader();
            return leader == Owner && Age < selfTargetDelay ? null : leader;
        }

        float RearReach(Kart target)
        {
            var chassis = target.Physics.Chassis;
            if (chassis == null) return 0f;
            var t = chassis.transform;
            var scale = t.lossyScale;
            var half = Vector3.Scale(chassis.size * 0.5f, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            var back = -direction;
            return Mathf.Max(0f, Vector3.Dot(t.TransformPoint(chassis.center) - target.transform.position, back)
                + half.x * Mathf.Abs(Vector3.Dot(t.right, back))
                + half.y * Mathf.Abs(Vector3.Dot(t.up, back))
                + half.z * Mathf.Abs(Vector3.Dot(t.forward, back)));
        }

        float PursuitSpeed(Kart target, float gap)
        {
            if (target == null || gap >= leaderSlowDistance) return speed;
            var closeSpeed = Mathf.Min(speed, target.NormalTopSpeed * leaderSpeedShare);
            var approach = Mathf.InverseLerp(leaderSlowDistance * 0.45f, leaderSlowDistance, gap);
            return Mathf.Lerp(closeSpeed, speed, approach);
        }

        float WaitingSpeed(Kart target, float distance)
        {
            var creep = Mathf.Min(speed, waitingCreepSpeed);
            var near = Mathf.Clamp(target.NormalTopSpeed * waitingNearSpeedShare, creep, speed);
            if (distance <= waitingPressDistance) return near;
            return Mathf.Repeat(Age, waitingPulsePeriod) < waitingPulseDuration ? creep : 0f;
        }

        void SpinVisual(float dt)
        {
            if (visual == null) return;
            spin = Mathf.Repeat(spin + spinDegreesPerSecond * dt, 360f);
            visual.localRotation = visualRotation * Quaternion.AngleAxis(spin, Vector3.right);
        }

        void AdoptLaunchRoute()
        {
            var point = transform.position - Vector3.up * hoverHeight;
            mainDistance = main.Project(point, ref mainHint, out _);
            var best = ProjectionScore(main, mainDistance, point);
            for (var i = 0; i < track.Routes.Count; i++)
            {
                var route = track.Routes[i];
                var hint = -1;
                var d = route.Project(point, ref hint, out _);
                var score = ProjectionScore(route, d, point);
                if (Owner.Progress.CurrentBranch == route && score <= best + JunctionMargin) score -= JunctionMargin;
                if (score >= best) continue;
                best = score;
                routeIndex = i;
                routeDistance = d;
                routeHint = hint;
                enteredRoute = true;
            }
            if (routeIndex >= 0)
            {
                mainDistance = track.MapToMain(routeIndex, routeDistance);
                mainHint = main.SegmentAt(mainDistance);
            }
        }

        static float ProjectionScore(TrackPath path, float distance, Vector3 point)
        {
            var delta = point - path.GetPoint(distance);
            delta.y *= TrackPath.HeightWeight;
            return delta.magnitude;
        }

        void UpdateNavigation()
        {
            var previous = mainDistance;
            FollowRoute();
            raceDistance += main.Delta(previous, mainDistance);
        }

        void FollowRoute()
        {
            var point = transform.position - Vector3.up * hoverHeight;
            mainDistance = main.Track(point, ref mainHint, routeIndex < 0 ? mainDistance : float.NaN,
                MaxSubstepDistance * 2f, out _, out _);
            if (routeIndex >= 0)
            {
                var route = track.Routes[routeIndex];
                if (!enteredRoute)
                {
                    if (track.IsRouteCut(routeIndex)) { DropRoute(); return; }
                    var toFork = main.Delta(mainDistance, track.BranchJoinStart(routeIndex));
                    var entry = route.Project(point, ref routeHint, out _);
                    if (toFork > 0f && (entry <= JunctionMargin ||
                        ProjectionScore(route, entry, point) > ProjectionScore(main, mainDistance, point) + JunctionMargin))
                    {
                        routeDistance = -toFork;
                        return;
                    }
                    enteredRoute = true;
                    routeDistance = entry;
                }
                else routeDistance = route.Track(point, ref routeHint, routeDistance,
                    MaxSubstepDistance * 2f, out _, out _);
                var onMain = routeDistance >= route.Length - JunctionMargin;
                if (!onMain && routeDistance >= route.Length - AIRacingLine.RouteRunOn)
                {
                    var pastMerge = main.Delta(track.BranchJoinEnd(routeIndex), mainDistance);
                    onMain = pastMerge >= JunctionMargin && pastMerge <= AIRacingLine.RouteRunOn
                        && ProjectionScore(main, mainDistance, point) <= ProjectionScore(route, routeDistance, point) + JunctionMargin;
                }
                if (!onMain)
                {
                    mainDistance = track.MapToMain(routeIndex, routeDistance);
                    mainHint = main.SegmentAt(mainDistance);
                    return;
                }
                DropRoute();
            }
            ChooseFork();
        }

        void DropRoute()
        {
            routeIndex = -1;
            routeHint = -1;
            enteredRoute = false;
        }

        void ChooseFork()
        {
            if (ChosenTarget == null) return;
            var targetRoute = ChosenTarget.Progress.CurrentBranch;
            var targetAhead = main.WrapDistance(ChosenTarget.Progress.PathDistance - mainDistance);
            var bestSaving = 0f;
            var bestFork = float.PositiveInfinity;
            for (var i = 0; i < track.Routes.Count; i++)
            {
                if (track.IsRouteCut(i)) continue;
                var fork = main.WrapDistance(track.BranchJoinStart(i) - mainDistance);
                if (fork < JunctionMargin || fork > ForkReach) continue;
                var route = track.Routes[i];
                var huntsRoute = targetRoute == route;
                var span = track.BranchSpan(i);
                var saving = span - route.Length;
                if (!huntsRoute && (saving <= JunctionMargin || fork + span > targetAhead)) continue;
                if (huntsRoute)
                {
                    routeIndex = i;
                    routeDistance = -fork;
                    return;
                }
                if (saving < bestSaving || (Mathf.Approximately(saving, bestSaving) && fork >= bestFork)) continue;
                bestSaving = saving;
                bestFork = fork;
                routeIndex = i;
                routeDistance = -fork;
            }
        }

        Vector3 AimPoint(Kart target, float rearReach, out bool intercepting)
        {
            var path = FollowedPath;
            var d = FollowedDistance;
            intercepting = false;
            if (d >= 0f && ItemSweep.Ahead(path, d, lookAhead, out var distance) is { } gate)
                return path.GetPoint(d + distance) + gate.transform.forward * (lookAhead - distance);
            var samePath = target != null && target.Progress.CurrentBranch == (routeIndex >= 0 ? path : null);
            var td = samePath ? (routeIndex >= 0 ? target.Progress.BranchDistance : target.Progress.PathDistance) : 0f;
            var rootGap = samePath ? path.Delta(d, td) : float.PositiveInfinity;
            var gap = rootGap - rearReach;
            if (samePath && Mathf.Abs(rootGap) <= leaderInterceptDistance)
            {
                var delta = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
                var distanceSq = delta.sqrMagnitude;
                if (distanceSq <= leaderInterceptDistance * leaderInterceptDistance
                    && Vector3.Dot(direction, delta) >= InterceptConeDot * Mathf.Sqrt(distanceSq))
                {
                    var sight = transform.position + delta;
                    intercepting = !Physics.Linecast(transform.position, sight, ObstacleMask, QueryTriggerInteraction.Ignore);
                }
            }
            var drift = 0f;
            if (gap >= 0f && gap < TargetLaneReach && pursuitDriftWidth > 0f)
            {
                var weight = Mathf.InverseLerp(hitRadius, hitRadius + 0.5f, gap)
                    * (1f - Mathf.InverseLerp(lookAhead, TargetLaneReach, gap));
                drift = Mathf.Sin(Age * (2f * Mathf.PI / pursuitDriftPeriod)) * pursuitDriftWidth * weight;
            }
            if (intercepting && drift == 0f) return target.transform.position;
            var margin = GameRoot.Instance != null && GameRoot.Instance.Config != null
                ? GameRoot.Instance.Config.aiRacingLineMargin : collisionRadius;
            var road = AIRacingLine.Of(track, path, margin);
            if (intercepting)
            {
                var targetLane = road.RoadLaneOf(target.transform.position, td);
                var driftLane = DriftLane(road, td, targetLane, drift);
                return target.transform.position + (road.PointAt(td, driftLane) - road.PointAt(td, targetLane));
            }
            var ahead = road.LookAheadDistance(transform.position, d, lookAhead, 0);
            var lane = road.Lane(ahead, 0);
            if (gap >= 0f && gap < TargetLaneReach)
            {
                var targetLane = Mathf.Clamp(road.RoadLaneOf(target.transform.position, td), 0.05f, 0.95f);
                lane = Mathf.Lerp(lane, targetLane, 1f - gap / TargetLaneReach);
                if (drift != 0f) lane = DriftLane(road, ahead, lane, drift);
            }
            return ClearAim(road, ahead, lane);
        }

        Vector3 ClearAim(AIRacingLine road, float distance, float lane)
        {
            var aim = road.PointAt(distance, lane);
            if (Reachable(aim)) return aim;
            var width = road.Width(distance);
            road.RoadEdges(distance, out var left, out var right);
            var inset = Mathf.Min(collisionRadius / width, (right - left) * 0.5f);
            var side = road.RoadLaneOf(transform.position, distance) < lane ? -1f : 1f;
            for (var i = 1; i <= AvoidSteps; i++)
                for (var s = 0; s < 2; s++, side = -side)
                {
                    var candidate = lane + side * i * AvoidStep / width;
                    if (candidate < left + inset || candidate > right - inset) continue;
                    var point = road.PointAt(distance, candidate);
                    if (Reachable(point)) return point;
                }
            return aim;
        }

        bool Reachable(Vector3 aim)
        {
            var from = transform.position;
            var delta = Vector3.ProjectOnPlane(aim - from, Vector3.up);
            var length = delta.magnitude;
            if (length < 0.01f) return true;
            var count = Physics.SphereCastNonAlloc(from, collisionRadius, delta / length, sweepHits, length,
                ObstacleMask, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = sweepHits[i];
                if (hit.distance <= 0f || hit.normal.y >= WalkableNormalY || Kart.FromCollider(hit.collider) != null
                    || hit.collider.transform.IsChildOf(transform)) continue;
                return false;
            }
            return true;
        }

        float DriftLane(AIRacingLine road, float distance, float lane, float drift)
        {
            var width = road.Width(distance);
            road.RoadEdges(distance, out var left, out var right);
            var inset = Mathf.Min(collisionRadius / width, (right - left) * 0.5f);
            return Mathf.Clamp(lane + drift / width, Mathf.Min(lane, left + inset), Mathf.Max(lane, right - inset));
        }

        Vector3 Hover(Vector3 position, out bool overGap)
        {
            var above = GroundProbeAbove;
            if (Physics.Raycast(position, Vector3.up, out var roof, above, ObstacleMask, QueryTriggerInteraction.Ignore))
                above = Mathf.Max(0f, roof.distance - Skin);
            var groundY = GroundProbe.Down(position, above, GroundProbeBelow, ObstacleMask, out var ground)
                && !ItemPhysics.IsPassThrough(ground.collider) ? ground.point.y : float.NegativeInfinity;
            var level = position.y - hoverHeight;
            overGap = groundY < level - GapDepth;
            if (overGap && gapRun < MaxGapRun) groundY = level;
            if (float.IsNegativeInfinity(groundY)) return position;
            var clearance = collisionRadius + Skin;
            var height = hoverHeight > clearance
                ? clearance + Headroom(new Vector3(position.x, groundY + clearance, position.z), hoverHeight - clearance)
                : hoverHeight;
            position.y = groundY + height;
            return position;
        }

        float Headroom(Vector3 from, float distance)
        {
            var count = Physics.SphereCastNonAlloc(from, collisionRadius, Vector3.up, sweepHits, distance + Skin,
                ObstacleMask, QueryTriggerInteraction.Ignore);
            var free = distance;
            for (var i = 0; i < count; i++)
            {
                var hit = sweepHits[i];
                if (hit.distance <= 0f || Kart.FromCollider(hit.collider) != null || hit.collider.transform.IsChildOf(transform)) continue;
                free = Mathf.Min(free, Mathf.Max(0f, hit.distance - Skin));
            }
            return free;
        }

        int ObstacleMask => worldMask & ~GameLayers.KartAndItemMask;

        bool FlyTo(Vector3 from, Vector3 to, out Vector3 reached, out Vector3 normal)
        {
            if (to.y < from.y)
            {
                if (SweepMove(from, new Vector3(to.x, from.y, to.z), out var level, out _))
                {
                    SweepMove(level, new Vector3(level.x, to.y, level.z), out reached, out _);
                    normal = Vector3.zero;
                    return true;
                }
                if (SweepMove(from, new Vector3(from.x, to.y, from.z), out var low, out _)
                    && SweepMove(low, to, out reached, out normal)) return true;
            }
            return SweepMove(from, to, out reached, out normal);
        }

        bool SweepMove(Vector3 from, Vector3 requested, out Vector3 reached, out Vector3 normal)
        {
            reached = from;
            normal = Vector3.zero;
            var overlapCount = Physics.OverlapSphereNonAlloc(from, collisionRadius - Skin, overlaps,
                ObstacleMask, QueryTriggerInteraction.Ignore);
            if (overlapCount == overlaps.Length) return false;
            for (var i = 0; i < overlapCount; i++)
                if (Kart.FromCollider(overlaps[i]) == null && !overlaps[i].transform.IsChildOf(transform)) return false;
            var delta = requested - from;
            var length = delta.magnitude;
            if (length < 0.00001f) return true;
            var count = Physics.SphereCastNonAlloc(from, collisionRadius, delta / length, sweepHits,
                length + Skin, ObstacleMask, QueryTriggerInteraction.Ignore);
            var allowed = length;
            if (count == sweepHits.Length) return false;
            for (var i = 0; i < count; i++)
            {
                var hit = sweepHits[i];
                if (Kart.FromCollider(hit.collider) != null || hit.collider.transform.IsChildOf(transform)) continue;
                var limit = Mathf.Max(0f, hit.distance - Skin);
                if (limit >= allowed) continue;
                allowed = limit;
                normal = hit.normal;
            }
            reached = from + delta * (allowed / length);
            return allowed >= length;
        }

        bool LeaderContact(Kart target, Vector3 from, Vector3 to, out Vector3 contact)
        {
            contact = to;
            if (target == null || hitRadius <= 0f) return false;
            var chassis = target.Physics.Chassis;
            if (chassis == null || !chassis.enabled || !chassis.gameObject.activeInHierarchy) return false;
            var count = Physics.OverlapCapsuleNonAlloc(from, to, hitRadius, overlaps,
                1 << chassis.gameObject.layer, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                if (overlaps[i] != chassis) continue;
                var nearest = GeometryUtil.ClosestOnSegment(chassis.bounds.center, from, to, 1e-8f);
                contact = chassis.ClosestPoint(nearest);
                return !Physics.Linecast(from, contact, ObstacleMask, QueryTriggerInteraction.Ignore);
            }
            return false;
        }

        bool TryHitLeader(Kart target, Vector3 from, Vector3 to)
        {
            if (target == Owner && !ownerCleared) return false;
            if (!LeaderContact(target, from, to, out var contact)) return false;
            if (spent) return true;
            spent = true;
            HitKart(target, hitEffect);
            SpawnImpact(contact);
            return true;
        }

        void FinishImpact(Vector3 contact)
        {
            if (spent || !gameObject.activeSelf) return;
            spent = true;
            SpawnImpact(contact);
        }

        void SpawnImpact(Vector3 contact)
        {
            PowerupFx.Spawn(impactVfx, contact);
            DespawnOnHit(endVfx, contact, hitSound);
        }
    }
}
