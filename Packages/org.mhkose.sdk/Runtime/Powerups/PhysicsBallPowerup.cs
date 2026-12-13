using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// MHK2 glibber ball (0x457550/0x457160): a thrown rigid sphere that bounces, settles and dissolves after
    /// <see cref="timeout"/>. It hits any kart it touches or sweeps past within <see cref="hitRadius"/>, and fall zones
    /// are not solid for it. Thrown all around its user (<see cref="throwAround"/>) it makes the TINcan beach balls.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PhysicsBallPowerup : PowerupBehaviour, INetProjectile
    {
        const float OriginalDamping = 3.1f;
        const float ReleaseBackoff = 0.05f;
        const float TunnelSnapGap = 0.02f;
        const float GroundProbeExtra = 0.15f;
        const float MinGroundNormalY = 0.5f;
        const float BounceSoundInterval = 0.1f;
        const float SegmentEpsilon = 1e-8f;
        // Share of an online position correction applied per step.
        const float CorrectionShare = 0.2f;

        public float throwSpeed = 80f;
        [Tooltip("Upward speed (m/s) the ball leaves with, on top of throwSpeed.")]
        [SerializeField] float throwUp = 1f;
        [Tooltip("Thrown in a random direction all around the user instead of ahead (beach balls). Every ball of a " +
                 "burst gets its own direction from the use's seed and its shot number.")]
        [SerializeField] bool throwAround;
        [Tooltip("Share of the user's velocity the ball takes along, 0 = none (glibber), 1 = all (beach balls keep up " +
                 "with the kart that threw them).")]
        [SerializeField, Range(0f, 1f)] float ownerVelocityShare;
        [Tooltip("Gap (m) between the thrower's chassis and the ball's surface where it is released, in front (or behind " +
                 "when thrown backwards). MHK2 released it 3 m from the kart's centre, past a kart right behind.")]
        [SerializeField] float spawnGap = 0.1f;
        [SerializeField] float spawnHeight = 1f;
        public float moveTime = 5f;
        [Tooltip("Seconds of damping after moveTime before the ball is frozen. It only freezes once it rests on solid ground.")]
        [SerializeField] float settleTime = 3f;
        [SerializeField] float timeout = 20f;
        [Tooltip("Up to this many seconds are added to the timeout at random (beach balls 3 to 5 s).")]
        [SerializeField, Min(0f)] float timeoutJitter;
        [Tooltip("Never hits the kart that threw it (balls released around the user).")]
        [SerializeField] bool sparesOwner;
        [Tooltip("Hits a kart whose centre the ball passes this close (m), besides any kart it touches.")]
        public float hitRadius = 1.3f;
        [Tooltip("Velocity kept when the anti-tunnelling guard bounces the ball off geometry it passed through.")]
        [SerializeField] float bounce = 0.8f;
        [SerializeField] StatusEffectDefinition hitEffect;
        [SerializeField] GameObject hitVfx;

        [Header("Sounds")]
        [Tooltip("Loop that follows the ball while it is thrown and rolling (stops when it comes to rest).")]
        [SerializeField] Audio.LoopSound flightLoop = new();
        [Tooltip("Loop while the ball lies at rest on the track.")]
        [SerializeField] Audio.LoopSound idleLoop = new();
        [Tooltip("One-shot when the ball bounces off the ground or a wall.")]
        [SerializeField] AudioClip bounceSound;
        [Tooltip("Bounces slower than this (m/s along the contact normal) are silent.")]
        [SerializeField] float bounceMinSpeed = 4f;
        [Tooltip("One-shot where it hits a kart (MHK2 PGB_hit).")]
        [SerializeField] AudioClip hitSound;
        [Tooltip("One-shot where it dissolves: timeout, or fallen below the track (MHK2 PGB_fail).")]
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

        /// <summary>Thrown in random directions all around the user (<see cref="throwAround"/>), not aimed ahead.</summary>
        public bool ThrowsAround => throwAround;
        public bool Flying => body != null && !done && !body.isKinematic;
        public Vector3 NetPosition => body != null ? body.position : transform.position;
        public Vector3 NetVelocity => body != null ? body.linearVelocity : Vector3.zero;

        public void Correct(Vector3 position, Vector3 velocity)
        {
            // Contact timing can freeze a remote copy while the owner's ball is still rolling.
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

        // A rigidbody moves through the physics step: a remote use cannot be caught up step by step.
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
                // Sweep from the thrower's centre, so a kart touching it is caught even on the first frame.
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
            // The original freezes the body 3 s after the damping starts. Here only once it lies on the ground,
            // so a ball that is still falling or rolling over an edge never hangs in mid-air.
            if (timer > moveTime + settleTime && OnGround()) Freeze();
        }

        // 0.95 per frame at about 60 fps in the original.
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

        // Continuous collision misses thin two-sided walls at 80 m/s now and then. The centre can never legitimately
        // cross static geometry, so a crossing is undone and the ball bounced off the surface.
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

        // Along the path the ball moved since the last step, so a fast ball cannot skip past a kart.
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
            // PhysX completed this step in the entrance frame. Contacts past the plane are not on the flight.
            var track = TrackRuntime.Current;
            if (track != null && track.TryCrossPortal(lastPosition, body.position, out _, out _)) return;
            // Bouncing off a kart's body is a hit too: the chassis keeps the ball further than hitRadius from its centre.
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
