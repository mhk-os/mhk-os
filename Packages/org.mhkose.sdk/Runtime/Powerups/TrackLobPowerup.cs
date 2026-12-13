using System.Collections.Generic;
using MHK.Core;
using MHK.Race;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Powerups
{
    /// <summary>
    /// Lobs the item along the racing line in the direction of the throw (MHK Extra water bomb).
    /// The faster the thrower drives, the farther it flies. On landing it shows <see cref="landedVisual"/> and/or
    /// <see cref="landedDecal"/> and enables <see cref="activateOnLanding"/> (e.g. the puddle's <see cref="HazardTrap"/>).
    /// </summary>
    public class TrackLobPowerup : PowerupBehaviour, ILandingPowerup, INetProjectile
    {
        const float TangentSmoothing = 3f;
        const float FlatMinSqr = 1e-4f;
        const float GroundProbeUp = 6f;
        const float GroundProbeDown = 24f;
        const float MinDuration = 0.05f;

        [Header("Target")]
        [Tooltip("Distance ahead along the racing line where the item lands when thrown standing still (m).")]
        public float throwDistance = 20f;
        [Tooltip("Extra distance per m/s of the thrower's forward speed (s). At 25 m/s a value of 1.2 adds 30 m.")]
        public float distancePerSpeed = 1.2f;
        [Tooltip("Share of the thrower's sideways offset from the racing line kept at the landing spot.")]
        [SerializeField, Range(0f, 1f)] float keepLateralOffset = 0.5f;
        [Tooltip("The landing spot stays within this share of the half road width around the racing line.")]
        [SerializeField, Range(0f, 1f)] float maxLateralShare = 0.7f;
        [SerializeField] LayerMask groundMask = ~0;
        [SerializeField] float groundOffset = 0.03f;
        [SerializeField] bool alignToGround = true;

        [Header("Flight")]
        [Tooltip("Flight time (s) = flightTime + flightTimePerMetre × distance.")]
        [SerializeField] float flightTime = 0.8f;
        [SerializeField] float flightTimePerMetre = 0.01f;
        [Tooltip("Height of the arc's apex above the straight line between thrower and landing spot (m) = arcHeight + arcHeightPerMetre × distance.")]
        [SerializeField] float arcHeight = 3f;
        [SerializeField] float arcHeightPerMetre = 0.08f;
        [SerializeField] Vector3 launchOffset = new(0f, 1f, 1.2f);
        [Tooltip("Tumble of the flight visual (degrees per second).")]
        [SerializeField] Vector3 tumble = new(260f, 90f, 0f);

        [Header("Presentation")]
        [SerializeField] GameObject flightVisual;
        [SerializeField] GameObject landedVisual;
        [Tooltip("Stamped onto the ground on landing (projected onto slopes and bumps).")]
        [SerializeField] GroundDecal landedDecal;
        [SerializeField] float landedDecalRadius = 2f;
        [Tooltip("Disabled during the flight, enabled on landing.")]
        [SerializeField] Behaviour[] activateOnLanding;
        [SerializeField] GameObject landVfx;

        [Header("Sounds")]
        [Tooltip("One-shot where the item leaves the thrower's hand.")]
        [SerializeField] AudioClip launchSound;
        [Tooltip("Loop that follows the item along its arc (stops when it lands).")]
        [SerializeField] Audio.LoopSound flightLoop = new();
        [Tooltip("One-shot where the item lands.")]
        [SerializeField] AudioClip landSound;

        // One knot at each aperture. The two sides share a time and velocity (in their respective frames).
        struct Knot
        {
            public TrackZone gate;
            public Vector3 point, velocity;
            public float time;
        }

        Knot start, landing;
        List<Knot> crossings;
        int crossed;
        Vector3 landForward;
        float t;
        bool flying;
        Effects.EffectLoopSound loop;

        Knot Next => crossings != null && crossed < crossings.Count ? crossings[crossed] : landing;
        public bool Landed { get; private set; }
        public bool Flying => flying;
        public Vector3 NetPosition => SimulatedPosition;
        public Vector3 NetVelocity { get; private set; }

        public void Correct(Vector3 position, Vector3 velocity)
        {
            if (!flying) return;
            // A faster authoritative throw can be through the opening already. Advance the leg now,
            // otherwise the correction would pull the balloon past the gate and back to the entrance.
            var from = SimulatedPosition;
            var end = Next;
            while (end.gate != null)
            {
                var gate = end.gate;
                if (Vector3.Dot(position - gate.respawnPoint.position, gate.respawnPoint.forward) < 0f
                    || (gate.ThroughPortal(from) - position).sqrMagnitude >= (from - position).sqrMagnitude) break;
                Advance(end);
                from = start.point;
                end = Next;
            }
            // Refit only the unfinished leg. Moving the whole parabola would also move the gate and the puddle.
            start.point = from + CorrectionDelta(from, position, ref velocity);
            start.velocity = NetVelocity = velocity;
            start.time = t;
        }

        internal override void SettleRemote(Vector3 position)
        {
            var normal = ItemPhysics.TryGroundBelow(position, 1f, 1f, out var hit, groundMask) ? hit.normal : Vector3.up;
            Land(position - normal * groundOffset, normal);
            base.SettleRemote(position);
        }

        protected override void OnLaunch()
        {
            var o = Owner.transform;
            var offset = launchOffset;
            if (Context.backwards) offset.z = -offset.z;
            var direction = Context.backwards ? -o.forward : o.forward;
            var rotation = Quaternion.Euler(0f, o.eulerAngles.y + (Context.backwards ? 180f : 0f), 0f);
            var range = ThrowDistance();
            // The hand can already be through the gate. Start planning on that side and charge only the
            // approach, not the gap or the rest of the hand offset, against the range from the kart.
            var release = new ItemSweep(o.position, o.TransformPoint(offset));
            while (release.Gate != null)
            {
                range -= Vector3.Dot(release.To - release.From, direction);
                var turn = release.Gate.PortalRotation;
                direction = turn * direction;
                rotation = turn * rotation;
                release.Next();
            }
            start.point = release.To;
            transform.SetPositionAndRotation(start.point, rotation);
            PlanFlight(release.From, direction, range);
            SetEnabled(activateOnLanding, false);
            if (flightVisual != null) flightVisual.SetActive(true);
            if (landedVisual != null) landedVisual.SetActive(false);
            if (landedDecal != null) landedDecal.Radius = 0f;
            flying = true;
            PlaySfx(launchSound, start.point);
            loop = Effects.EffectLoopSound.Play(gameObject, flightLoop);
            InterpolatePose();
        }

        void PlanFlight(Vector3 origin, Vector3 direction, float range)
        {
            // While finding the destination, knot times are distances flown, excluding all portal transfers.
            var last = start.point;
            var distance = 0f;
            if (TrackRuntime.TryGetMainPath(out var path))
            {
                // Progress can still describe the approach in the tick of a teleport. Remote uses also need
                // the projection of the actual release pose, not the owner's current position.
                var d = Owner.IsRemote || TrackRuntime.Current.Portals.Count != 0
                    ? path.Project(origin) : Owner.Progress.PathDistance;
                var forward = PathForward(path, d);
                var sign = Vector3.Dot(forward, direction) < 0f ? -1f : 1f;
                var lateral = Vector3.Dot(origin - path.GetPoint(d), Vector3.Cross(Vector3.up, forward)) * sign * keepLateralOffset;
                for (var i = 0; i < TrackRuntime.Current.Portals.Count; i++)
                {
                    var gate = ItemSweep.Ahead(path, d, sign * range, out var approach);
                    if (gate == null) break;
                    var rail = path.GetPoint(d + sign * approach);
                    AddCrossing(gate, rail + gate.transform.right * lateral);
                    d = path.Project(gate.ThroughPortal(rail));
                    range -= approach;
                }
                d += sign * range;
                landForward = PathForward(path, d) * sign;
                var halfWidth = path.GetWidth(d) * 0.5f * maxLateralShare;
                landing.point = path.GetPoint(d) + Vector3.Cross(Vector3.up, landForward) * Mathf.Clamp(lateral, -halfWidth, halfWidth);
            }
            else
            {
                landForward = GeometryUtil.FlatNormalized(direction, Vector3.forward, FlatMinSqr);
                var sweep = new ItemSweep(origin, origin + landForward * range);
                while (sweep.Gate != null)
                {
                    AddCrossing(sweep.Gate, sweep.To);
                    landForward = sweep.Gate.PortalRotation * landForward;
                    sweep.Next();
                }
                landing.point = sweep.To;
            }

            if (FindFloor(landing.point, out var ground)) landing.point = ground.point;
            SetArc(last, distance + Vector3.Distance(last, landing.point));

            void AddCrossing(TrackZone gate, Vector3 point)
            {
                point = InAperture(gate, point);
                distance += Vector3.Distance(last, point);
                (crossings ??= ListPool<Knot>.Get()).Add(new Knot { gate = gate, point = point, time = distance });
                last = gate.ThroughPortal(point);
            }
        }

        void SetArc(Vector3 last, float distance)
        {
            var first = Next.point;
            landing.time = Mathf.Max(MinDuration, flightTime + flightTimePerMetre * distance);
            var speed = distance / landing.time;
            var apex = arcHeight + arcHeightPerMetre * distance;
            var lift = 4f * apex / landing.time;
            NetVelocity = start.velocity = (first - start.point).normalized * speed + Vector3.up * lift;
            landing.velocity = (landing.point - last).normalized * speed - Vector3.up * lift;
            if (crossings == null) return;
            for (var i = 0; i < crossings.Count; i++)
            {
                var knot = crossings[i];
                var s = distance > 0f ? knot.time / distance : 0f;
                knot.time = s * landing.time;
                var frame = knot.gate.transform;
                knot.point = InAperture(knot.gate, knot.point + frame.up * (4f * apex * s * (1f - s)));
                knot.velocity = frame.forward * speed + frame.up * (lift * (1f - 2f * s));
                crossings[i] = knot;
            }
        }

        void OnDestroy()
        {
            if (crossings != null) ListPool<Knot>.Release(crossings);
        }

        static Vector3 PathForward(TrackPath path, float d) =>
            GeometryUtil.FlatNormalized(ItemSweep.PathAim(path, d, TangentSmoothing) - ItemSweep.PathAim(path, d, -TangentSmoothing),
                Vector3.forward, FlatMinSqr);

        // A fast lob can crest above the opening. A bend on either side can put its chord beside it.
        // Steer the arc through the interior of the actual trigger rather than enlarging it for other items.
        static Vector3 InAperture(TrackZone gate, Vector3 point)
        {
            var box = gate.GetComponent<BoxCollider>();
            var local = gate.transform.InverseTransformPoint(point) - box.center;
            var limit = box.size * 0.45f;
            local.x = Mathf.Clamp(local.x, -limit.x, limit.x);
            local.y = Mathf.Clamp(local.y, -limit.y, limit.y);
            local.z = -box.center.z;
            return gate.transform.TransformPoint(local + box.center);
        }

        float ThrowDistance()
        {
            var speed = Owner.IsRemote ? OwnerSpeedAlong(Owner.transform.forward) : Owner.Physics != null ? Owner.Physics.ForwardSpeed : 0f;
            return throwDistance + distancePerSpeed * Mathf.Max(0f, speed);
        }

        protected override void Step(float dt)
        {
            if (!flying) return;
            t += dt;
            var end = Next;
            while (end.gate != null && t >= end.time)
            {
                var gate = end.gate;
                var normal = gate.transform.forward;
                if (!gate.TryCrossing(end.point - normal, end.point + normal, out _))
                {
                    Remove();
                    return;
                }
                Advance(end);
                end = Next;
            }
            if (t < end.time)
            {
                Fly(end);
                return;
            }

            // Only the owner's settled report can arm the puddle. An early predicted landing could hit
            // a kart or expire before the real splash arrives.
            if (OnlineItems.Active && Usage != 0 && !OnlineItems.IsReported(Owner))
            {
                Move(start.time >= landing.time ? start.point : landing.point);
                NetVelocity = Vector3.zero;
                return;
            }
            Move(landing.point);
            if (FindFloor(landing.point, out var ground)) Land(ground.point, ground.normal);
            else Remove();
        }

        void Advance(Knot end)
        {
            start.point = end.gate.ThroughPortal(end.point);
            start.velocity = end.gate.PortalRotation * end.velocity;
            start.time = end.time;
            CrossPortal(end.gate, start.point);
            crossed++;
        }

        // Cubic Hermite with the entry and exit velocities. Without a gate this is the original parabola.
        // At a crossing the remainder of the same tick is evaluated entirely in the exit frame.
        void Fly(Knot end)
        {
            var duration = end.time - start.time;
            var s = (t - start.time) / duration;
            var delta = end.point - start.point;
            var b = start.velocity * duration;
            var c = 3f * delta - 2f * b - end.velocity * duration;
            var d = b + end.velocity * duration - 2f * delta;
            var point = start.point + s * (b + s * (c + s * d));
            NetVelocity = (b + s * (2f * c + 3f * s * d)) / duration;
            if (end.gate != null) transform.position = point;
            else Move(point);
        }

        // The chord to the final target can also meet a gate off the racing line.
        void Move(Vector3 to)
        {
            var sweep = new ItemSweep(transform.position, to);
            while (sweep.Gate != null)
            {
                var gate = sweep.Gate;
                var turn = gate.PortalRotation;
                start.point = gate.ThroughPortal(start.point);
                start.velocity = turn * start.velocity;
                landing.point = gate.ThroughPortal(landing.point);
                landing.velocity = turn * landing.velocity;
                landForward = turn * landForward;
                NetVelocity = turn * NetVelocity;
                sweep.Next(this);
            }
            transform.position = sweep.To;
        }

        // Look below low roofs first. A bridge can fall away between launch and landing.
        bool FindFloor(Vector3 point, out RaycastHit hit) =>
            ItemPhysics.TryGroundBelow(point, 1f, GroundProbeDown, out hit, groundMask)
            || ItemPhysics.TryGroundBelow(point, GroundProbeUp, 0f, out hit, groundMask);

        // Only the model tumbles between physics steps.
        void Update()
        {
            if (flying && flightVisual != null) flightVisual.transform.Rotate(tumble * Time.deltaTime, Space.Self);
        }

        void Land(Vector3 point, Vector3 normal)
        {
            var yaw = Quaternion.LookRotation(landForward, Vector3.up);
            var rotation = alignToGround ? Quaternion.FromToRotation(Vector3.up, normal) * yaw : yaw;
            transform.SetPositionAndRotation(point + normal * groundOffset, rotation);
            InterpolatePose();
            NetVelocity = Vector3.zero;
            if (flightVisual != null) flightVisual.SetActive(false);
            if (landedVisual != null) landedVisual.SetActive(true);
            if (landedDecal != null)
                landedDecal.Stamp(landedDecal.transform.position, landedDecal.transform.rotation, landedDecalRadius);
            if (Landed) return;
            flying = false;
            Landed = true;
            SetEnabled(activateOnLanding, true);
            Effects.EffectLoopSound.Stop(ref loop);
            PowerupFx.Spawn(landVfx, point, landSound, soundVolume);
        }
    }
}
