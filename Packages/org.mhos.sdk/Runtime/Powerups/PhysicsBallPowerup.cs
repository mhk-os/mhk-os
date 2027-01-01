using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Throws a ball that bounces and rolls until it hits a kart or its time runs out. Give the prefab a sphere collider,
    /// which sets the size of the ball.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [AddComponentMenu("MHK/Powerups/Physics Ball Powerup")]
    public class PhysicsBallPowerup : PowerupBehaviour, INetProjectile
    {
        const float OriginalDamping = 3.1f;
        const float ReleaseBackoff = 0.05f;
        const float TunnelSnapGap = 0.02f;
        const float GroundProbeExtra = 0.15f;
        const float MinGroundNormalY = 0.5f;
        const float BounceSoundInterval = 0.1f;
        const float SegmentEpsilon = 1e-8f;
        const float CorrectionShare = 0.2f;

        [Tooltip("Speed of the throw in m/s.")]
        public float throwSpeed = 80f;
        [Tooltip("Upward speed in m/s added to the throw.")]
        [SerializeField] float throwUp = 1f;
        [Tooltip("Throws the ball in a random direction around the kart. In a burst every ball gets its own direction.")]
        [SerializeField] bool throwAround;
        [Tooltip("Share of the kart's velocity added to the throw. 0 adds none and 1 adds all of it.")]
        [SerializeField, Range(0f, 1f)] float ownerVelocityShare;
        [Tooltip("Gap in metres between the kart and the ball where it is released.")]
        [SerializeField] float spawnGap = 0.1f;
        [Tooltip("Height in metres above the kart's origin at which the ball is released.")]
        [SerializeField] float spawnHeight = 1f;
        [Tooltip("Seconds the ball moves freely before it is slowed down.")]
        public float moveTime = 5f;
        [Tooltip("Seconds the ball is slowed down before it stops for good. It only stops once it lies on the ground.")]
        [SerializeField] float settleTime = 3f;
        [Tooltip("Seconds until the ball disappears.")]
        [SerializeField] float timeout = 20f;
        [Tooltip("Up to this many seconds are added to the Timeout at random.")]
        [SerializeField, Min(0f)] float timeoutJitter;
        [Tooltip("The ball never hits the kart that threw it.")]
        [SerializeField] bool sparesOwner;
        [Tooltip("Distance in metres between the ball and a kart's centre at which the kart is hit. A kart that touches the " +
                 "ball is always hit.")]
        public float hitRadius = 1.3f;
        [Tooltip("Share of its speed a fast ball keeps when it is stopped from passing through a wall. Other bounces use the " +
                 "collider's physics material.")]
        [SerializeField] float bounce = 0.8f;
        [Tooltip("Status effect given to the kart that is hit.")]
        [SerializeField] StatusEffectDefinition hitEffect;
        [Tooltip("Effect prefab spawned when the ball hits a kart or disappears.")]
        [SerializeField] GameObject hitVfx;

        [Header("Sounds")]
        [Tooltip("Loop that follows the ball while it moves.")]
        [SerializeField] Audio.LoopSound flightLoop = new();
        [Tooltip("Loop played while the ball lies still.")]
        [SerializeField] Audio.LoopSound idleLoop = new();
        [Tooltip("Played when the ball bounces.")]
        [SerializeField] AudioClip bounceSound;
        [Tooltip("Slowest impact in m/s that plays the Bounce Sound.")]
        [SerializeField] float bounceMinSpeed = 4f;
        [Tooltip("Played where the ball hits a kart.")]
        [SerializeField] AudioClip hitSound;
        [Tooltip("Played where the ball disappears without hitting a kart.")]
        [SerializeField] AudioClip failSound;

        Rigidbody body;
        Collider[] colliders;
        float timer, lifetime;
        float radius = 0.5f;
        int mask;
        Vector3 lastPosition, sweptFrom;
        bool done;
        float lastBounceTime = -1f;
        Effects.EffectLoopSound loop;
        Vector3 bodyCorrection;

        public bool ThrowsAround => throwAround;
        public bool Flying => body != null && !done && !body.isKinematic;
        public Vector3 NetPosition => body != null ? body.position : transform.position;
        public Vector3 NetVelocity => body != null ? body.linearVelocity : Vector3.zero;

        public void Correct(Vector3 position, Vector3 velocity)
        {
            if (body == null || done) return;
            if (body.isKinematic)
            {
                body.isKinematic = false;
                Effects.EffectLoopSound.Stop(ref loop);
                loop = Effects.EffectLoopSound.Play(gameObject, flightLoop);
            }
            bodyCorrection = CorrectionDelta(body.position, position, ref velocity);
            body.linearVelocity = velocity;
        }

        internal override void SettleRemote(Vector3 position)
        {
            if (Flying) Freeze();
            bodyCorrection = Vector3.zero;
            body.position = sweptFrom = lastPosition = position;
            base.SettleRemote(position);
        }

        protected internal override bool FastForwards => false;

        protected internal override float NetHitReach => hitRadius + radius;

        protected internal override void OnNetHit(Kart victim)
        {
            if (done) return;
            done = true;
            DespawnOnHit(hitVfx, NetPosition, hitSound);
        }

        protected override void OnLaunch()
        {
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
            if (TryGetComponent<SphereCollider>(out var sphere))
            {
                var s = transform.lossyScale;
                radius = sphere.radius * Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            }
            mask = ItemPhysics.MaskFor(gameObject.layer);
            IgnoreOwnerAndFallZones();

            var t = Owner.transform;
            var sign = Context.backwards ? -1f : 1f;
            var seed = OnlineItems.SeedOf(Usage);
            var dir = t.forward * sign;
            if (throwAround) dir = Quaternion.AngleAxis(RaceClock.Value01(seed, 2 * Context.shot) * 360f, t.up) * t.forward;
            lifetime = timeout + RaceClock.Value01(seed, 2 * Context.shot + 1) * timeoutJitter;
            var origin = t.position + Vector3.up * spawnHeight;
            body.linearVelocity = dir * throwSpeed + t.up * throwUp + OwnerVelocity * ownerVelocityShare;
            if (!Release(origin, dir)) return;
            loop = Effects.EffectLoopSound.Play(gameObject, flightLoop);
        }

        void IgnoreOwnerAndFallZones()
        {
            foreach (var c in Owner.GetComponentsInChildren<Collider>())
                foreach (var mine in colliders)
                    Physics.IgnoreCollision(c, mine);
            ItemPhysics.IgnorePassThrough(colliders);
        }

        bool Release(Vector3 origin, Vector3 dir)
        {
            var reach = Mathf.Max(0f, OwnerChassisReach(dir)) + radius + spawnGap;
            var sweep = new ItemSweep(origin, origin + dir * reach);
            do
            {
                sweptFrom = sweep.From;
                var delta = sweep.To - sweep.From;
                if (ItemPhysics.SphereCast(sweep.From, radius, delta.normalized, delta.magnitude, out var hit, mask))
                {
                    lastPosition = sweep.From + delta.normalized * Mathf.Max(0f, hit.distance - ReleaseBackoff);
                    break;
                }
                lastPosition = sweep.To;
                if (sweep.Gate != null && CheckHits(sweep.To)) return false;
            } while (sweep.Next(this));
            body.position = transform.position = lastPosition;
            return true;
        }

        internal override void CrossPortal(TrackZone gate, Vector3 exit)
        {
            var turn = gate.PortalRotation;
            var mode = body.interpolation;
            body.interpolation = RigidbodyInterpolation.None;
            var rotation = turn * body.rotation;
            body.position = exit;
            body.rotation = rotation;
            transform.SetPositionAndRotation(exit, rotation);
            body.linearVelocity = turn * body.linearVelocity;
            body.angularVelocity = turn * body.angularVelocity;
            body.interpolation = mode;
            bodyCorrection = turn * bodyCorrection;
            sweptFrom = lastPosition = exit;
            ClearTrails();
        }

        protected override void Step(float dt)
        {
            if (body == null || done) return;
            timer += dt;
            if (timer > lifetime)
            {
                Dissolve();
                return;
            }
            if (body.isKinematic)
            {
                CheckHits(body.position);
                return;
            }
            if (!SweepBody(body.position)) return;
            if (TrackRuntime.IsBelowKillHeight(body.position))
            {
                Dissolve();
                return;
            }
            if (bodyCorrection != Vector3.zero)
            {
                var move = bodyCorrection * CorrectionShare;
                bodyCorrection -= move;
                if (bodyCorrection.sqrMagnitude < 1e-6f) bodyCorrection = Vector3.zero;
                if (!SweepBody(body.position + move)) return;
            }
            if (timer > moveTime) Damp();
            if (timer > moveTime + settleTime && OnGround()) Freeze();
        }

        void Damp()
        {
            var k = Mathf.Exp(-OriginalDamping * Time.fixedDeltaTime);
            var v = body.linearVelocity;
            body.linearVelocity = new Vector3(v.x * k, v.y, v.z * k);
            body.angularVelocity *= k;
        }

        void Freeze()
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            Effects.EffectLoopSound.Stop(ref loop);
            loop = Effects.EffectLoopSound.Play(gameObject, idleLoop);
        }

        bool SweepBody(Vector3 destination)
        {
            var sweep = new ItemSweep(lastPosition, destination);
            do
            {
                if (ItemPhysics.Linecast(sweep.From, sweep.To, out var hit, mask))
                {
                    var p = hit.point + hit.normal * (radius + TunnelSnapGap);
                    if (CheckHits(p)) return false;
                    body.position = lastPosition = p;
                    var v = body.linearVelocity;
                    if (Vector3.Dot(v, hit.normal) < 0f)
                    {
                        if (bounceSound != null && -Vector3.Dot(v, hit.normal) >= bounceMinSpeed) PlayBounce(hit.point);
                        body.linearVelocity = Vector3.Reflect(v, hit.normal) * bounce;
                    }
                    return true;
                }
                if (CheckHits(sweep.To)) return false;
            } while (sweep.Next(this));
            lastPosition = sweep.To;
            if (body.position != lastPosition) body.position = lastPosition;
            return true;
        }

        bool OnGround() =>
            ItemPhysics.Raycast(body.position, Vector3.down, radius + GroundProbeExtra, out var hit, mask) && hit.normal.y > MinGroundNormalY;

        bool CheckHits(Vector3 p)
        {
            var r2 = hitRadius * hitRadius;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (GeometryUtil.DistanceSqToSegment(k.transform.position, sweptFrom, p, SegmentEpsilon) > r2) continue;
                if (TryHit(k, p)) return true;
            }
            sweptFrom = p;
            return false;
        }

        bool TryHit(Kart k, Vector3 at)
        {
            if (done || !IsTangible(k) || OwnerImmune(k) || (sparesOwner && k == Owner)) return false;
            HitKart(k, hitEffect);
            done = true;
            DespawnOnHit(hitVfx, at, hitSound);
            return true;
        }

        void Dissolve()
        {
            done = true;
            Despawn(hitVfx, transform.position, failSound);
        }

        void OnCollisionEnter(Collision c)
        {
            if (done) return;
            var track = TrackRuntime.Current;
            if (track != null && track.TryCrossPortal(lastPosition, body.position, out _, out _)) return;
            if (c.rigidbody != null && c.rigidbody.TryGetComponent<Kart>(out var kart) && TryHit(kart, transform.position)) return;
            if (bounceSound == null || c.contactCount == 0) return;
            var contact = c.GetContact(0);
            if (Mathf.Abs(Vector3.Dot(c.relativeVelocity, contact.normal)) < bounceMinSpeed) return;
            PlayBounce(contact.point);
        }

        void PlayBounce(Vector3 at)
        {
            if (Time.time - lastBounceTime < BounceSoundInterval) return;
            lastBounceTime = Time.time;
            PlaySfx(bounceSound, at);
        }
    }
}
