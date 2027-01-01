using MHK.Audio;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Drives the user's kart along the racing line at high speed for a moment, then hands it back to the driver.</summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("MHK/Powerups/Route Dash Powerup")]
    public class RouteDashPowerup : PowerupBehaviour
    {
        const float TangentSmoothing = 3f;
        const float ProbeAbove = 2.5f;
        const float ProbeBelow = 4f;
        const int ProbeLayers = 3;
        const float ProbeStepBelow = 0.05f;
        const float MinGroundNormalY = 0.6f;
        const float RideLift = 0.01f;
        const float AlignSettle = 3f;
        const float LocateAllowance = 3f;
        const float MinStretch = 0.5f;
        const float MaxStretch = 2f;
        const float MinMove = 1e-4f;
        const float MinTime = 0.01f;

        [Header("Dash")]
        [Tooltip("Seconds the dash lasts.")]
        [SerializeField, Min(0f)] float duration = 1f;
        [Tooltip("Speed of the dash in m/s. Multiply it by 3.6 to get the km/h shown in the race.")]
        [SerializeField, Min(0f)] float speed = 41.7f;
        [Tooltip("Share of the dash speed the kart keeps when the dash ends.")]
        [SerializeField, Range(0f, 1f)] float exitSpeedShare = 0.75f;
        [Tooltip("Seconds the kart takes to line up with the racing line at the start.")]
        [SerializeField, Min(0f)] float alignTime = 0.1f;
        [Tooltip("Smallest distance in metres between the kart's centre and the edge of the road.")]
        [SerializeField, Min(0f)] float edgeMargin = 1.5f;
        [Tooltip("Optional status effect the user has during the dash.")]
        [SerializeField] StatusEffectDefinition dashEffect;
        internal StatusEffectDefinition DashEffect => dashEffect;
        internal float DashDuration => duration;

        [Header("Sounds")]
        [Tooltip("Played at the kart when the dash starts.")]
        [SerializeField] AudioClip startSound;
        [Tooltip("Loop that follows the kart during the dash.")]
        [SerializeField] LoopSound dashLoop = new();

        float elapsed;
        bool carrying, ended, wasDetecting;
        TrackRuntime track;
        TrackPath line;
        int routeIndex = -1;
        float lineDistance;
        int direction = 1;
        float keptLateral, lateral;
        float lift, stretch = 1f, restHeight;
        Vector3 groundNormal = Vector3.up;
        Vector3 lastRail;
        bool rejoined;
        Effects.EffectLoopSound loop;

        protected internal override bool FastForwards => false;

        protected override void OnLaunch()
        {
            if (Owner == null) { Remove(); return; }
            Owner.Respawned += OnOwnerRespawned;
            if (dashEffect != null) Owner.Effects.Apply(dashEffect, Owner, duration, Usage);
            PlaySfx(startSound, Owner.transform);
            loop = Effects.EffectLoopSound.Play(Owner.gameObject, dashLoop);
            if (MovesHere(Owner) && !Owner.Physics.Suspended && TryTakeLine()) TakeOver();
        }

        void OnDestroy()
        {
            if (Owner != null) Owner.Respawned -= OnOwnerRespawned;
            Release(false);
        }

        void OnOwnerRespawned(Kart k)
        {
            if (ended) return;
            Release(false);
            Remove();
        }

        protected override void Step(float dt)
        {
            if (Owner == null) { Remove(); return; }
            if (carrying && (Owner.Eliminated || Owner.Effects.Frozen)) { End(false); return; }
            if (carrying && RaceOver()) { End(true); return; }
            if (elapsed >= duration) { End(true); return; }
            elapsed += dt;
            if (carrying) Carry(dt);
        }

        bool RaceOver()
        {
            var race = RaceManager.Current;
            if (race != null && (race.Phase == RacePhase.Finished || race.Phase == RacePhase.Results)) return true;
            return Owner.Progress != null && Owner.Progress.Finished;
        }

        bool TryTakeLine()
        {
            track = TrackRuntime.Current;
            var progress = Owner.Progress;
            if (track == null || !track.HasMainPath || progress == null) return false;
            var branch = progress.CurrentBranch;
            routeIndex = track.RouteIndex(branch);
            line = routeIndex >= 0 ? branch : track.MainPath;
            var from = routeIndex >= 0 ? progress.BranchDistance : progress.PathDistance;
            var hint = line.SegmentAt(from);
            var position = Owner.Physics.Body.position;
            lineDistance = line.Track(position, ref hint, from, LocateAllowance, out _, out _);
            direction = DashDirection();
            keptLateral = lateral = LateralOf(position);
            return true;
        }

        int DashDirection()
        {
            var race = RaceManager.Current;
            if (race == null || !race.IsBattle) return 1;
            return Vector3.Dot(Owner.transform.forward, line.GetTangent(lineDistance, TangentSmoothing)) < 0f ? -1 : 1;
        }

        float LateralOf(Vector3 position) =>
            Vector3.Dot(position - line.GetPoint(lineDistance), line.GetRight(lineDistance, TangentSmoothing));

        void TakeOver()
        {
            var physics = Owner.Physics;
            var body = physics.Body;
            restHeight = physics.RestHeight;
            groundNormal = body.rotation * Vector3.up;
            lastRail = Rail();
            if (!FindGround(lastRail, out var ground, out _)) ground = lastRail;
            lift = body.position.y - (ground + groundNormal * (restHeight + RideLift)).y;
            wasDetecting = body.detectCollisions;
            physics.Suspended = true;
            body.detectCollisions = false;
            carrying = true;
        }

        Vector3 Rail() => line.GetPoint(lineDistance) + line.GetRight(lineDistance, TangentSmoothing) * lateral;

        void Carry(float dt)
        {
            var body = Owner.Physics.Body;
            var settle = Core.Smoothing.Factor(AlignSettle / Mathf.Max(MinTime, alignTime), dt);
            var metres = speed * dt * stretch;
            var gate = ItemSweep.Ahead(line, lineDistance, direction * metres, out var approach);
            if (gate != null && gate.TryCrossing(body.position, body.position + gate.transform.forward * metres, out _))
            {
                gate.Transport(Owner);
                groundNormal = gate.PortalRotation * groundNormal;
                lastRail = gate.ThroughPortal(lastRail);
                lineDistance = line.Project(gate.respawnPoint.position);
                metres -= approach;
            }
            Advance(metres);
            var maxLateral = Mathf.Max(0f, 0.5f * line.GetWidth(lineDistance) - edgeMargin);
            lateral = Mathf.Lerp(lateral, Mathf.Clamp(keptLateral, -maxLateral, maxLateral), settle);
            var rail = Rail();
            MeasureStretch(rail, dt);

            if (!FindGround(rail, out var ground, out var normal))
            {
                ground = rail;
                normal = Vector3.up;
            }
            groundNormal = Vector3.Slerp(groundNormal, normal, settle);
            lift *= 1f - settle;
            var target = ground + groundNormal * (restHeight + RideLift) + Vector3.up * lift;
            body.linearVelocity = (target - body.position) / dt;
            body.angularVelocity = Vector3.zero;
            var forward = Vector3.ProjectOnPlane(line.GetTangent(lineDistance, TangentSmoothing) * direction, groundNormal);
            if (forward.sqrMagnitude > MinMove)
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(forward, groundNormal), settle));
        }

        void Advance(float metres)
        {
            lineDistance += direction * metres;
            if (routeIndex < 0)
            {
                lineDistance = line.WrapDistance(lineDistance);
                return;
            }
            var beyond = direction > 0 ? lineDistance - line.Length : -lineDistance;
            if (beyond < 0f) return;
            var join = direction > 0 ? track.BranchJoinEnd(routeIndex) : track.BranchJoinStart(routeIndex);
            line = track.MainPath;
            routeIndex = -1;
            lineDistance = line.WrapDistance(join + direction * beyond);
            keptLateral = lateral = LateralOf(Owner.Physics.Body.position);
            rejoined = true;
        }

        void MeasureStretch(Vector3 rail, float dt)
        {
            var moved = (rail - lastRail).magnitude;
            if (!rejoined && moved > MinMove) stretch = Mathf.Clamp(stretch * speed * dt / moved, MinStretch, MaxStretch);
            rejoined = false;
            lastRail = rail;
        }

        bool FindGround(Vector3 point, out Vector3 ground, out Vector3 normal)
        {
            ground = point;
            normal = Vector3.up;
            var mask = track.ObstacleMask;
            var origin = point + Vector3.up * ProbeAbove;
            var bottom = point.y - ProbeBelow;
            var best = float.MaxValue;
            for (var k = 0; k < ProbeLayers && origin.y > bottom; k++)
            {
                if (!GroundProbe.Down(origin, origin.y - bottom, mask, out var hit)) break;
                origin.y = hit.point.y - ProbeStepBelow;
                if (hit.normal.y < MinGroundNormalY) continue;
                var cost = Mathf.Abs(hit.point.y - point.y);
                if (!(cost < best)) continue;
                best = cost;
                ground = hit.point;
                normal = hit.normal;
            }
            return best < float.MaxValue;
        }

        void End(bool driveOn)
        {
            Release(driveOn);
            Remove();
        }

        void Release(bool driveOn)
        {
            if (ended) return;
            ended = true;
            Effects.EffectLoopSound.Stop(ref loop);
            if (Owner == null) return;
            if (dashEffect != null) Owner.Effects.Remove(dashEffect);
            if (!carrying) return;
            carrying = false;
            var physics = Owner.Physics;
            var body = physics.Body;
            physics.Suspended = false;
            body.detectCollisions = wasDetecting;
            if (!driveOn) return;
            var along = Vector3.ProjectOnPlane(line.GetTangent(lineDistance, TangentSmoothing) * direction, groundNormal);
            var heading = along.sqrMagnitude > MinMove ? along.normalized : body.rotation * Vector3.forward;
            body.linearVelocity = heading * (speed * exitSpeedShare);
            body.angularVelocity = Vector3.zero;
        }
    }
}
