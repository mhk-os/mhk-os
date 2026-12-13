using MHK.Core;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Places the powerup object in the world: thrown in a ballistic arc, forwards (<see cref="throwForward"/>) or with look
    /// back backwards (<see cref="throwBackwards"/>), or dropped behind the kart and stuck straight onto the solid ground
    /// below (MHK2: no fall). With no ground it is lost.
    /// Combine with <see cref="HazardTrap"/>, <see cref="AreaEffectPowerup"/> or <see cref="MagnetPowerup"/>.
    /// </summary>
    public class PlacementPowerup : PowerupBehaviour, ILandingPowerup, INetProjectile
    {
        /// <summary>Throw origin ahead of the kart, behind it for backward throws (m).</summary>
        public const float ThrowOriginForward = 1.5f;
        /// <summary>Throw origin above the kart (m).</summary>
        public const float ThrowOriginUp = 0.5f;
        const float DiscardSlopeLimit = 45f;
        const float WallRestitution = 0.3f;
        const float BounceSoundInterval = 0.15f;
        const float ContactLift = 0.3f;
        const float ContactDrop = 0.1f;
        const float MaxFlightProbeUp = 1f;
        const float MaxFlightProbeDown = 29f;

        [Tooltip("Dropped items: distance (m) from the placing kart's centre to the item's (MHK2 / MHK3 data), unless " +
                 "dropClearOfChassis.")]
        [SerializeField] float dropDistance = 2.2f;
        [Tooltip("Dropped items are placed just clear of the placing kart instead: their meshes start dropGap behind the " +
                 "back of its chassis, whatever the kart's size, so a kart right behind drives into them (x-field plate).")]
        [SerializeField] bool dropClearOfChassis;
        [Tooltip("Gap (m) between the placing kart's chassis and the dropped item's meshes (dropClearOfChassis).")]
        [SerializeField, Min(0f)] float dropGap = 0.1f;
        [Tooltip("When fired forwards, throw instead of dropping behind.")]
        public bool throwForward = true;
        [Tooltip("When fired with look back, throw backwards in the same arc instead of dropping behind (Pumpkin's " +
                 "grenade). The kart's speed is not added: it lands its throw distance behind the throw point.")]
        public bool throwBackwards;
        public float throwSpeed = 25f;
        public float throwUpSpeed = 6f;
        [Tooltip("Share of the kart's velocity added to a forward throw (MHK2 projectiles: 0).")]
        [SerializeField] float inheritVelocity = 0.8f;
        [SerializeField] float groundOffset = 0.05f;
        [SerializeField] LayerMask groundMask = ~0;
        public float gravity = 20f;
        [Tooltip("Landing on ground steeper than this discards the item (MHK2 black hole: normal.y < 0.85).")]
        [SerializeField] float maxGroundSlope = 60f;
        [Tooltip("Thrown items open where they are after this flight time (MHK2 black hole 'throwingTimer').")]
        public float maxFlightTime = 5f;
        [Tooltip("Orient to the ground normal when landing.")]
        [SerializeField] bool alignToGround = true;
        [Tooltip("Dropped items: the ground is searched from this far above the drop point...")]
        [SerializeField] float dropProbeUp = 1f;
        [Tooltip("...down to this far below it (MHK2: 14).")]
        [SerializeField] float dropProbeDown = 14f;

        [Header("Sounds")]
        [Tooltip("Loop that follows a thrown item while it flies (stops when it lands).")]
        [SerializeField] Audio.LoopSound flightLoop = new();
        [Tooltip("One-shot when a thrown item glances off a wall and keeps flying.")]
        [SerializeField] AudioClip bounceSound;
        [Tooltip("One-shot when a thrown item lands (items dropped behind stick at once and stay silent: use the definition's useSound).")]
        [SerializeField] AudioClip landSound;
        [Tooltip("One-shot where the item is lost: dropped or thrown over a chasm, or onto ground too steep to hold it.")]
        [SerializeField] AudioClip failSound;

        Vector3 velocity;
        ExplosiveCharge charge;
        bool flying;
        float flightTime, lastBounce = -1f;
        Effects.EffectLoopSound loop;

        public bool Landed { get; private set; }

        public bool Flying => flying;
        public Vector3 NetPosition => SimulatedPosition;
        public Vector3 NetVelocity => velocity;

        public void Correct(Vector3 position, Vector3 newVelocity)
        {
            if (!flying)
            {
                // A newer airborne report supersedes a predicted landing. Return the attached trap to flight.
                Landed = false;
                flying = true;
                transform.position = position;
                InterpolatePose();
                loop = Effects.EffectLoopSound.Play(gameObject, flightLoop);
            }
            BeginCorrection(position, ref newVelocity);
            velocity = newVelocity;
        }

        internal override void SettleRemote(Vector3 position)
        {
            var normal = ItemPhysics.TryGroundBelow(position, MaxFlightProbeUp, MaxFlightProbeUp, out var ground, groundMask)
                ? ground.normal : Vector3.up;
            Land(position - normal * groundOffset, normal, flying);
            base.SettleRemote(position);
        }

        bool DiscardsOnSteepGround => maxGroundSlope < DiscardSlopeLimit;

        protected override void OnLaunch()
        {
            var backwards = Context.backwards;
            transform.rotation = Quaternion.Euler(0, Owner.transform.eulerAngles.y, 0);
            if (backwards ? throwBackwards : throwForward) Throw(backwards);
            else Drop();
        }

        void Drop()
        {
            var back = transform.rotation * Vector3.back;
            var distance = dropClearOfChassis ? Mathf.Max(0f, OwnerChassisReach(back)) + dropGap + MeshReach(-back) : dropDistance;
            var origin = Owner.transform.position;
            var point = ItemSweep.Map(origin, origin + back * distance, out var turn);
            transform.rotation = turn * transform.rotation;
            if (!ItemPhysics.TryGroundBelow(point, dropProbeUp, dropProbeDown, out var hit, groundMask)
                || (Vector3.Angle(hit.normal, Vector3.up) > maxGroundSlope && DiscardsOnSteepGround))
            {
                Lose();
                return;
            }
            Land(hit.point, hit.normal, false);
        }

        void Throw(bool backwards)
        {
            var t = Owner.transform;
            var dir = backwards ? -t.forward : t.forward;
            // Landing distance as in the original: the kart velocity share is taken in original units (÷ SpeedScale).
            var kartVel = backwards ? Vector3.zero : OwnerVelocity * (inheritVelocity / SpeedScale);
            if (backwards) transform.rotation = Quaternion.Euler(0, t.eulerAngles.y + 180f, 0);
            transform.position = t.position + dir * ThrowOriginForward + Vector3.up * ThrowOriginUp;
            velocity = dir * throwSpeed + Vector3.up * throwUpSpeed + kartVel;
            MapRelease(t.position);
            TryGetComponent(out charge);
            flying = true;
            loop = Effects.EffectLoopSound.Play(gameObject, flightLoop);
            InterpolatePose();
        }

        // Corners of each mesh's local bounds, so a rotated plate is not oversized like a world AABB.
        float MeshReach(Vector3 direction)
        {
            var origin = transform.position;
            var reach = 0f;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!BoundsUtil.ModelSpace(r, out var space) || !r.enabled) continue;
                var b = r.localBounds;
                for (var i = 0; i < 8; i++)
                    reach = Mathf.Max(reach, Vector3.Dot(space.MultiplyPoint3x4(BoundsUtil.Corner(b, i)) - origin, direction));
            }
            return reach;
        }

        internal override void CrossPortal(Race.TrackZone gate, Vector3 exit)
        {
            velocity = gate.PortalRotation * velocity;
            base.CrossPortal(gate, exit);
        }

        protected override void Step(float dt)
        {
            if (!flying) return;
            ApplyCorrection();
            flightTime += dt;
            velocity += Vector3.down * (gravity * dt);
            var sweep = new ItemSweep(transform.position, transform.position + velocity * dt);
            do
            {
                if (TryResolveContact(sweep.To)) return;
                transform.position = sweep.To;
            } while (sweep.Next(this));
            if (Race.TrackRuntime.IsBelowKillHeight(sweep.To))
            {
                Lose();
                return;
            }
            if (flightTime > maxFlightTime) LandAfterMaxFlight();
        }

        // Fall zones are not solid for items (ItemPhysics): a trap thrown over a chasm falls into it.
        bool TryResolveContact(Vector3 next)
        {
            var from = transform.position;
            var blocked = ItemPhysics.Linecast(from + Vector3.up * ContactLift, next + Vector3.down * ContactDrop, out var hit, groundMask);
            if (charge != null && charge.isActiveAndEnabled && charge.TryContact(from, blocked ? hit.point : next)) return true;
            if (!blocked) return false;
            if (Vector3.Angle(hit.normal, Vector3.up) <= maxGroundSlope) Land(hit.point, hit.normal, true);
            else if (DiscardsOnSteepGround) Lose();
            else Bounce(hit);
            return true;
        }

        // A grazing item can touch the same wall on consecutive frames: one bounce sound per interval.
        void Bounce(RaycastHit hit)
        {
            velocity = Vector3.Reflect(velocity, hit.normal) * WallRestitution;
            if (flightTime - lastBounce > BounceSoundInterval) PlaySfx(bounceSound, hit.point);
            lastBounce = flightTime;
        }

        void LandAfterMaxFlight()
        {
            if (ItemPhysics.TryGroundBelow(transform.position, MaxFlightProbeUp, MaxFlightProbeDown, out var g, groundMask))
                Land(g.point, g.normal, true);
            else Land(transform.position, Vector3.up, true);
        }

        void Land(Vector3 point, Vector3 normal, bool thrown)
        {
            transform.position = point + normal * groundOffset;
            var yaw = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            transform.rotation = alignToGround ? Quaternion.FromToRotation(Vector3.up, normal) * yaw : yaw;
            flying = false;
            Landed = true;
            Effects.EffectLoopSound.Stop(ref loop);
            if (thrown) PlaySfx(landSound, transform.position);
        }

        void Lose()
        {
            flying = false;
            PlaySfx(failSound, transform.position);
            Remove();
        }
    }
}
