using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Direction in which a straight shot is fired.</summary>
    public enum ProjectileAim
    {
        [Tooltip("The way the kart points, including its tilt.")] KartForward,
        [Tooltip("Along the racing line, in the direction the kart is facing.")] TrackDirection,
    }

    /// <summary>Fires a shot that flies in a straight line and hits karts in its way. Gravity does not affect it.</summary>
    [AddComponentMenu("MHK/Powerups/Straight Projectile")]
    public class StraightProjectile : ProjectileBehaviour, INetProjectile
    {
        const float SegmentEpsilon = 1e-8f;
        const float MinCorrectSpeedSqr = 0.01f;
        const float HitVfxHeight = 0.6f;
        const float JoinDistance = 6f;
        const float TangentSmoothing = 3f;

        [Header("Flight")]
        [Tooltip("Direction in which the shot is fired. Looking back reverses it.")]
        public ProjectileAim aim = ProjectileAim.KartForward;
        [Tooltip("The shot flies at least this many m/s faster than the kart that fired it. A negative value turns this off.")]
        public float minSpeedOverOwner = -1f;
        [Tooltip("Height in metres above the kart's origin at which the shot starts.")]
        [SerializeField] float launchHeight = 0.6f;
        [Tooltip("Size of the shot when it hits walls and ground, as a radius in metres.")]
        [SerializeField] float collisionRadius = 0.15f;
        [Tooltip("Lets the shot fly through walls and ground. It then ends only on a kart or when its lifetime runs out.")]
        public bool passThroughWorld;
        [Tooltip("Makes the shot explode on loose props such as crates. When off, it flies through them.")]
        [SerializeField] bool explodeOnProps;

        [Header("Hits")]
        [Tooltip("Lets the shot fly on after hitting a kart. Each kart is hit at most once.")]
        [SerializeField] bool piercing;
        [Tooltip("Seconds until the shot can hit the kart that fired it. A negative value means never.")]
        [SerializeField] float ownerImmunity = -1f;

        [Header("Presentation")]
        [Tooltip("Effect prefab spawned at each kart that is hit.")]
        [SerializeField] GameObject hitVfx;
        [Tooltip("Effect prefab spawned where the shot ends on a wall, the ground or a prop.")]
        [SerializeField] GameObject terrainVfx;
        [Tooltip("Effect prefab spawned where the shot ends because its lifetime ran out.")]
        [SerializeField] GameObject expireVfx;
        [Tooltip("Optional child with the model. It starts where the held item was and glides onto the flight path. Needs a " +
                 "Held Projectile Aim on the held prefab.")]
        [SerializeField] Transform visual;

        Vector3 direction;
        bool launched, corrected;
        readonly HashSet<Kart> hitKarts = new();
        Vector3 visualRest, joinOffset;
        float flown;
        bool joining;

        void Reset()
        {
            lifetime = 30f;
            hitRadius = 1.2f;
        }

        /// <summary>Unit direction of a shot. The held preview uses it too, so both point the same way.</summary>
        public static Vector3 AimDirection(Kart owner, ProjectileAim aim, bool backwards)
        {
            var forward = owner.transform.forward;
            var dir = forward;
            if (aim == ProjectileAim.TrackDirection)
            {
                var tangent = owner.Progress.LineTangent(TangentSmoothing);
                if (TrackRuntime.TryGetMainPath(out var path) && owner.Progress.CurrentBranch == null)
                {
                    var distance = owner.Progress.PathDistance;
                    var gate = ItemSweep.Ahead(path, distance, TangentSmoothing, out _)
                               ?? ItemSweep.Ahead(path, distance, -TangentSmoothing, out _);
                    if (gate != null) tangent = gate.transform.forward;
                }
                if (tangent.sqrMagnitude > 0.5f) dir = Vector3.Dot(tangent, forward) < 0f ? -tangent.normalized : tangent.normalized;
            }
            return backwards ? -dir : dir;
        }

        public static Quaternion AimRotation(Kart owner, ProjectileAim aim, Vector3 direction) =>
            Quaternion.LookRotation(direction, aim == ProjectileAim.KartForward ? owner.transform.up : Vector3.up);

        public bool Flying => launched;
        public Vector3 NetPosition => SimulatedPosition;
        public Vector3 NetVelocity => direction * speed;

        public void Correct(Vector3 position, Vector3 velocity)
        {
            BeginCorrection(position, ref velocity);
            speed = velocity.magnitude;
            if (velocity.sqrMagnitude > MinCorrectSpeedSqr)
            {
                direction = velocity / speed;
                corrected = true;
            }
        }

        protected internal override float NetHitReach => hitRadius;

        protected internal override void OnNetHit(Kart victim)
        {
            if (!hitKarts.Add(victim) || piercing) return;
            PowerupFx.Spawn(hitVfx, victim.transform.position + victim.transform.up * HitVfxHeight, hitSound, soundVolume);
            BlastProps(transform.position);
            Vanish();
        }

        protected override void OnLaunch()
        {
            var t = Owner.transform;
            direction = AimDirection(Owner, aim, Context.backwards);
            transform.SetPositionAndRotation(t.position + t.up * launchHeight + direction * spawnDistance,
                AimRotation(Owner, aim, direction));
            if (minSpeedOverOwner >= 0f && Owner.Physics != null)
                speed = Mathf.Max(speed, OwnerSpeedAlong(direction) + minSpeedOverOwner);
            launched = true;
            StartAtHeldItem();
            MapRelease(t.position);
            PlayLaunch();
            InterpolatePose();
        }

        void StartAtHeldItem()
        {
            var inv = Owner.Inventory;
            var held = inv != null ? inv.HeldVisual : null;
            if (visual == null || held == null || !held.TryGetComponent<HeldProjectileAim>(out _)) return;
            visualRest = visual.localPosition;
            joinOffset = held.position - transform.position;
            joining = true;
            UpdateJoin();
            inv.HideHeldVisual(Context.definition != null ? Context.definition.useCooldown : 0f);
        }

        void UpdateJoin()
        {
            var k = joining ? 1f - Mathf.SmoothStep(0f, 1f, flown / JoinDistance) : 0f;
            visual.localPosition = visualRest + transform.InverseTransformVector(joinOffset * k);
            if (k <= 0f) joining = false;
        }

        internal override void CrossPortal(TrackZone gate, Vector3 exit)
        {
            direction = gate.PortalRotation * direction;
            joinOffset = gate.PortalRotation * joinOffset;
            base.CrossPortal(gate, exit);
        }

        protected override void Step(float dt)
        {
            if (!launched || TickLifetime(dt, expireVfx)) return;
            if (corrected)
            {
                transform.rotation = Quaternion.FromToRotation(transform.forward, direction) * transform.rotation;
                corrected = false;
            }
            ApplyCorrection();
            Decelerate(dt);
            var sweep = new ItemSweep(transform.position, transform.position + direction * (speed * dt));
            do
            {
                if (Fly(sweep.From, sweep.To)) return;
            } while (sweep.Next(this));
            if (joining) UpdateJoin();
        }

        bool Fly(Vector3 from, Vector3 to)
        {
            var stepLength = (to - from).magnitude;
            var wall = default(RaycastHit);
            var blocked = !passThroughWorld && ItemPhysics.SphereCast(from, collisionRadius, direction, stepLength, out wall, worldMask);
            if (explodeOnProps && !passThroughWorld && ItemPhysics.SphereCastProp(from, collisionRadius, direction, stepLength, out var prop, worldMask)
                && (!blocked || prop.distance < wall.distance))
            {
                wall = prop;
                blocked = true;
            }
            if (blocked) to = from + direction * wall.distance;
            if (CheckHits(from, to)) return true;
            if (blocked)
            {
                BlastProps(wall.point);
                Despawn(terrainVfx, wall.point, terrainSound);
                return true;
            }
            transform.position = to;
            if (joining) flown += stepLength;
            return false;
        }

        bool CheckHits(Vector3 from, Vector3 to)
        {
            var r2 = hitRadius * hitRadius;
            for (var i = Kart.All.Count - 1; i >= 0; i--)
            {
                var k = Kart.All[i];
                if (!IsTangible(k) || hitKarts.Contains(k)) continue;
                if (k == Owner && (ownerImmunity < 0f || Age < ownerImmunity)) continue;
                var p = k.transform.position;
                if (GeometryUtil.DistanceSqToSegment(p, from, to, SegmentEpsilon) > r2) continue;

                hitKarts.Add(k);
                HitKart(k, hitEffect);
                PowerupFx.Spawn(hitVfx, p + k.transform.up * HitVfxHeight, hitSound, soundVolume);
                if (!piercing)
                {
                    BlastProps(p);
                    Vanish();
                    return true;
                }
            }
            return false;
        }
    }
}
