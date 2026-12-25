using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Fires a shot that skims the ground and hits the first kart it meets. It can follow the racing line and home in on a target.</summary>
    [AddComponentMenu("MHK/Powerups/Projectile Powerup")]
    public class ProjectilePowerup : ProjectileBehaviour, INetProjectile
    {
        /// <summary>A shot flies at least this many m/s faster than its owner, unless <see cref="ignoreOwnerSpeed"/> is set.</summary>
        public const float OwnerSpeedMargin = 5f;
        const float SweepRadius = 0.25f;
        const float SweepSkin = 0.3f;
        const float MaxDrivableSlope = 50f;
        const float GroundProbeUp = 2f;
        const float GroundProbeDown = 6f;
        const float HoverSharpness = 20f;
        const float SegmentEpsilon = 1e-8f;
        const float MinCorrectSpeedSqr = 0.01f;
        const float MinTravelSqr = 1e-4f;
        const float WaitArriveDistance = 0.5f;
        const float PathTangentSmoothing = 3f;

        [Header("Flight")]
        [Tooltip("Always launches at Speed. When off, the shot is launched faster if needed to outrun the kart that fired it.")]
        public bool ignoreOwnerSpeed;
        [Tooltip("Fires the shot backwards when the driver looks back. A shot fired backwards does not home in.")]
        public bool allowBackwards = true;
        [Tooltip("Seconds after the launch during which the shot cannot hit the kart that fired it.")]
        [SerializeField] float ownerImmunity = 0.6f;
        [Tooltip("Keeps the shot at Hover Height above the ground. When off, it flies level.")]
        [SerializeField] bool followGround = true;
        [Tooltip("Height in metres at which the shot starts and follows the ground.")]
        [SerializeField] float hoverHeight = 0.45f;
        [Tooltip("Number of times the shot bounces off walls before it explodes on one. With 0 it explodes on the first wall.")]
        [SerializeField] int wallBounces;
        [Tooltip("Makes loose props such as crates stop the shot like a wall, whatever side it touches.")]
        [SerializeField] bool explodeOnProps = true;
        [Tooltip("Steers the shot along the racing line in the direction it was fired, until it goes for a target.")]
        public bool followTrackPath;
        [Tooltip("Distance in metres ahead of the shot at which it aims for the racing line.")]
        [SerializeField] float pathLookAhead = 8f;

        [Header("Homing")]
        [Tooltip("Makes the shot steer towards a target.")]
        public bool homing;
        [Tooltip("Which kart the shot goes for. It is chosen when the shot is fired.")]
        public TargetSelection targetSelection = TargetSelection.NextAhead;
        [Tooltip("Seconds after the launch before the shot starts to home in.")]
        [SerializeField] float homingArmDelay;
        [Tooltip("Distance to the target in metres within which the shot steers towards it.")]
        public float activationDistance = 100f;
        [Tooltip("Distance to the target in metres within which the shot locks on and changes to Locked Speed.")]
        [SerializeField] float lockDistance = 20f;
        [Tooltip("Speed in m/s once the shot has locked on.")]
        [SerializeField] float lockedSpeed = 50f;
        [Tooltip("How fast the shot can turn, in degrees per second. Also used when it follows the racing line.")]
        [SerializeField] float turnRateDegrees = 240f;
        [Tooltip("Distance in metres behind a respawning target at which the shot waits until the target can be hit again. " +
                 "Its lifetime stops while it waits.")]
        [SerializeField] float respawnWaitDistance = 6f;

        [Header("Impact")]
        [Tooltip("Effect prefab spawned wherever the shot ends.")]
        [SerializeField] GameObject impactVfx;
        [Tooltip("Played where the shot bounces off a wall.")]
        [SerializeField] AudioClip bounceSound;

        Vector3 direction;
        Kart target;
        bool locked;
        bool holding;
        int bounces;
        int pathSegment = -1;
        float pathDirection = 1f;

        public bool Flying => true;
        public Vector3 NetPosition => SimulatedPosition;
        public Vector3 NetVelocity => holding ? Vector3.zero : direction * (locked ? lockedSpeed : speed);

        public void Correct(Vector3 position, Vector3 velocity)
        {
            BeginCorrection(position, ref velocity);
            if (velocity.sqrMagnitude > MinCorrectSpeedSqr)
            {
                var correctedSpeed = velocity.magnitude;
                direction = velocity / correctedSpeed;
                if (locked) lockedSpeed = correctedSpeed;
                else speed = correctedSpeed;
            }
        }

        protected internal override void OnNetHit(Kart victim)
        {
            BlastProps(SimulatedPosition);
            DespawnOnHit(impactVfx, SimulatedPosition, hitSound);
        }

        protected internal override float NetHitReach => hitRadius;

        protected override void OnLaunch()
        {
            var t = Owner.transform;
            var backwards = allowBackwards && Context.backwards;
            direction = backwards ? -t.forward : t.forward;
            direction.y = 0;
            direction.Normalize();
            transform.SetPositionAndRotation(t.position + direction * spawnDistance + Vector3.up * hoverHeight,
                Quaternion.LookRotation(direction, Vector3.up));
            if (homing && !backwards) target = Context.targetGiven ? Context.target : PowerupTargeting.First(Owner, targetSelection, includeGhosts: true);
            if (followTrackPath && TrackRuntime.TryGetMainPath(out _)) pathDirection = PathDirectionAlong(t.position, direction);
            ChosenTarget = target;
            if (!ignoreOwnerSpeed) speed = Mathf.Max(speed, OwnerSpeedAlong(direction) + OwnerSpeedMargin);
            MapRelease(t.position);
            PlayLaunch();
            InterpolatePose();
        }

        protected override void Step(float dt)
        {
            if (TargetRespawning)
            {
                ApplyCorrection();
                WaitForTarget(dt);
                return;
            }
            holding = false;
            if (TickLifetime(dt, impactVfx)) return;
            ApplyCorrection();
            Steer(dt);
            Decelerate(dt);
            var currentSpeed = locked ? lockedSpeed : speed;
            Fly(currentSpeed * dt, dt, true);
        }

        internal override void CrossPortal(TrackZone gate, Vector3 exit)
        {
            direction = gate.PortalRotation * direction;
            pathSegment = -1;
            base.CrossPortal(gate, exit);
        }

        void Fly(float distance, float dt, bool collide)
        {
            var secondsPerMetre = distance > 0f ? dt / distance : 0f;
            var sweep = new ItemSweep(transform.position, transform.position + direction * distance);
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            do
            {
                var length = (sweep.To - sweep.From).magnitude;
                var wall = default(RaycastHit);
                var blocked = collide && TryHitWall(length + (sweep.Gate == null ? SweepSkin : 0f), out wall);
                if (blocked) length = Mathf.Max(0f, wall.distance - SweepSkin);
                var pos = blocked ? sweep.From + direction * length : sweep.To;
                if (followGround && sweep.Gate == null)
                    pos.y = HoverAbove(pos, secondsPerMetre > 0f ? length * secondsPerMetre : dt);
                transform.position = pos;
                if (collide && CheckHits(sweep.From, pos)) return;
                distance = Mathf.Max(0f, distance - length);
                if (!blocked)
                {
                    if (!sweep.Next(this)) return;
                    continue;
                }
                if (bounces >= wallBounces)
                {
                    BlastProps(pos);
                    Despawn(impactVfx, pos, terrainSound);
                    return;
                }
                bounces++;
                direction = Vector3.ProjectOnPlane(Vector3.Reflect(direction, wall.normal), Vector3.up).normalized;
                transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
                PlaySfx(bounceSound, wall.point);
                if (distance <= 0f) return;
                sweep = new ItemSweep(pos, pos + direction * distance);
            } while (true);
        }

        bool TargetRespawning => homing && target != null && target.isActiveAndEnabled && !target.Eliminated
                                 && (target.Effects.HasRespawnPending || target.Effects.RespawnProtected);

        void WaitForTarget(float dt)
        {
            holding = true;
            if (target.Effects.HasRespawnPending || !TrackRuntime.TryGetMainPath(out var path)) return;
            var myD = path.Project(transform.position, ref pathSegment, out _);
            var waitAt = ItemSweep.Destination(path, target.Progress.PathDistance, -respawnWaitDistance, out _);
            var delta = path.Delta(myD, waitAt);
            if (Mathf.Abs(delta) < WaitArriveDistance) return;
            var aim = ItemSweep.PathAim(path, myD, Mathf.Sign(delta) * Mathf.Min(Mathf.Abs(delta), pathLookAhead));
            var to = aim - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < MinTravelSqr) return;
            holding = false;
            direction = to.normalized;
            Fly(Mathf.Min(speed * dt, to.magnitude), dt, false);
        }

        bool TryHitWall(float length, out RaycastHit wall) =>
            Physics.SphereCast(transform.position, SweepRadius, direction, out wall, length, worldMask, QueryTriggerInteraction.Ignore)
            && Kart.FromCollider(wall.collider) == null
            && (Vector3.Angle(wall.normal, Vector3.up) > MaxDrivableSlope || (explodeOnProps && wall.rigidbody != null && !wall.rigidbody.isKinematic));

        float HoverAbove(Vector3 pos, float dt) =>
            GroundProbe.Down(pos, GroundProbeUp, GroundProbeDown, worldMask, out var ground)
                ? Mathf.Lerp(pos.y, ground.point.y + hoverHeight, Smoothing.Factor(HoverSharpness, dt))
                : pos.y;

        void Steer(float dt)
        {
            if (!TryGetAim(out var aim)) return;
            var desired = aim - transform.position;
            desired.y = 0;
            if (desired.sqrMagnitude < 0.01f) return;
            direction = Vector3.RotateTowards(direction, desired.normalized, turnRateDegrees * Mathf.Deg2Rad * dt, 0f);
        }

        bool TryGetAim(out Vector3 aim)
        {
            aim = default;
            if (homing && Age >= homingArmDelay && target != null && target.isActiveAndEnabled)
            {
                aim = target.transform.position;
                ItemSweep.Aim(transform.position, ref aim, out var dist);
                if (dist < lockDistance) locked = true;
                if (dist < activationDistance || locked) return true;
            }
            if (!followTrackPath || !TrackRuntime.TryGetMainPath(out var path)) return false;
            var d = path.Project(transform.position, ref pathSegment, out _);
            aim = ItemSweep.PathAim(path, d, pathDirection * pathLookAhead);
            return true;
        }

        float PathDirectionAlong(Vector3 position, Vector3 launch)
        {
            var path = TrackRuntime.Current.MainPath;
            var d = path.Project(position, ref pathSegment, out _);
            var forward = ItemSweep.PathAim(path, d, PathTangentSmoothing) - ItemSweep.PathAim(path, d, -PathTangentSmoothing);
            return Vector3.Dot(forward, launch) < 0f ? -1f : 1f;
        }

        bool CheckHits(Vector3 from, Vector3 to)
        {
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if ((k == Owner && Age < ownerImmunity) || k.IsGhost || (!homing && k.Effects.Ghost)) continue;
                if (GeometryUtil.DistanceSqToSegment(k.transform.position, from, to, SegmentEpsilon, 1f) >= hitRadius * hitRadius) continue;
                HitKart(k, hitEffect);
                BlastProps(transform.position);
                DespawnOnHit(impactVfx, transform.position, hitSound);
                return true;
            }
            return false;
        }
    }
}
