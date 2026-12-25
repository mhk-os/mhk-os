using MHK.Core;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Drops the item behind the kart or throws it. Add a <see cref="HazardTrap"/>, <see cref="AreaEffectPowerup"/> or
    /// <see cref="MagnetPowerup"/> to give it an effect.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Placement Powerup")]
    public class PlacementPowerup : PowerupBehaviour, ILandingPowerup, INetProjectile
    {
        /// <summary>Metres ahead of the kart where a throw starts, or behind it for a backward throw.</summary>
        public const float ThrowOriginForward = 1.5f;
        public const float ThrowOriginUp = 0.5f;
        const float DiscardSlopeLimit = 45f;
        const float WallRestitution = 0.3f;
        const float BounceSoundInterval = 0.15f;
        const float ContactLift = 0.3f;
        const float ContactDrop = 0.1f;
        const float MaxFlightProbeUp = 1f;
        const float MaxFlightProbeDown = 29f;
        const float DropGap = 0.1f;
        const float DropProbeUp = 1f;
        const float DropProbeDown = 14f;

        [Tooltip("Distance in metres from the kart's centre to the dropped item. Not used with Drop Clear Of Chassis.")]
        [SerializeField] float dropDistance = 2.2f;
        [Tooltip("Drops the item right behind the kart's chassis, whatever the size of the kart and the item.")]
        [SerializeField] bool dropClearOfChassis;
        [Tooltip("Throws the item ahead when it is used without looking back. Off drops it behind the kart.")]
        public bool throwForward = true;
        [Tooltip("Throws the item backwards when it is used while looking back. Off drops it behind the kart.")]
        public bool throwBackwards;
        [Tooltip("Horizontal speed of a throw in m/s.")]
        public float throwSpeed = 25f;
        [Tooltip("Upward speed of a throw in m/s.")]
        public float throwUpSpeed = 6f;
        [Tooltip("Share of the kart's velocity added to a forward throw. 0 adds none and 1 adds all of it.")]
        [SerializeField] float inheritVelocity = 0.8f;
        [Tooltip("Height in metres above the ground at which the item comes to rest.")]
        [SerializeField] float groundOffset = 0.05f;
        [Tooltip("Layers the item can hit and land on.")]
        [SerializeField] LayerMask groundMask = ~0;
        [Tooltip("Downward acceleration of a thrown item in m/s².")]
        public float gravity = 20f;
        [Tooltip("Steepest ground in degrees that the item can land on. On steeper ground it is lost when this is below 45. " +
                 "From 45 up a thrown item bounces off.")]
        [SerializeField] float maxGroundSlope = 60f;
        [Tooltip("Seconds after which a thrown item stops flying and lands on the ground below it.")]
        public float maxFlightTime = 5f;
        [Tooltip("Tilts the item to match the slope it lands on.")]
        [SerializeField] bool alignToGround = true;

        [Header("Sounds")]
        [Tooltip("Loop that follows a thrown item until it lands.")]
        [SerializeField] Audio.LoopSound flightLoop = new();
        [Tooltip("Played when a thrown item bounces off a wall.")]
        [SerializeField] AudioClip bounceSound;
        [Tooltip("Played when a thrown item lands. Dropped items don't play it, so give those a Use Sound in the powerup definition.")]
        [SerializeField] AudioClip landSound;
        [Tooltip("Played when the item is lost because there is no ground below it or the ground is too steep.")]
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
            var distance = dropClearOfChassis ? Mathf.Max(0f, OwnerChassisReach(back)) + DropGap + MeshReach(-back) : dropDistance;
            var origin = Owner.transform.position;
            var point = ItemSweep.Map(origin, origin + back * distance, out var turn);
            transform.rotation = turn * transform.rotation;
            if (!ItemPhysics.TryGroundBelow(point, DropProbeUp, DropProbeDown, out var hit, groundMask)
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
