using System.Collections.Generic;
using MHK.Karts;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Zone kinds. Values are serialized (0 was MHK2's AI "speed limit" area, replaced by the computer drivers' own
    /// braking for bends ahead).
    /// </summary>
    public enum TrackZoneKind
    {
        [Tooltip("Karts entering use 'respawnPoint' for respawns until they are back on the racing line (MHK2 'respawn').")] RespawnPoint = 1,
        [Tooltip("Karts entering are respawned immediately.")] Kill = 2,
        [Tooltip("Speed pad: turns the kart to the zone's forward axis (in battles it keeps its heading and is boosted the way it faces), applies 'effectId' and raises its speed to its current top speed including that effect's multiplier (MHK3 SpeedUp), along the ground (horizontally for a kart in the air). An effect with gravityMultiplier = maxSpeedMultiplier² keeps the kart on the arcs it takes at its normal top speed over crests and jumps.")] Boost = 3,
        [Tooltip("Push: karts inside drift along the zone's forward axis at 'value' m/s on top of their own motion (conveyor belts, fans with 'pushFalloff').")] Push = 4,
        [Tooltip("Effect: karts inside have 'effectId' (re-applied whenever it has run out, so a short effect lasts while the kart stays inside: oil slicks).")] Effect = 5,
        [Tooltip("Portal: cross the centre plane along local +Z to leave at respawnPoint, facing along its local +Z. Use a second, opposed trigger for the return trip.")] Portal = 6,
    }

    /// <summary>
    /// Box trigger on a track with gameplay meaning for karts (respawn overrides, kill zones, speed pads, conveyor belts /
    /// fans, effect areas).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public partial class TrackZone : MonoBehaviour
    {
        [Tooltip("What the zone does to karts inside it.")]
        public TrackZoneKind kind = TrackZoneKind.RespawnPoint;
        [Tooltip("Push: drift speed (m/s) along the zone's forward axis, added to the kart's own motion (TINcan conveyor belts " +
                 "and fans move the robot's position, whatever its speed).")]
        public float value = 20f;
        [Tooltip("RespawnPoint: respawn pose. Portal: exit frame with +Z pointing out of the destination gate.")]
        public Transform respawnPoint;
        [Tooltip("Optional portal aperture centred in the trigger's XY plane, facing local -Z. It shows the view through the exit, including crossing karts.")]
        public MeshRenderer portalWindow;
        [Tooltip("Optional bridge through the void for clients that do not support portals. Removed from play when this gate takes over.")]
        public GameObject transferBridge;
        [Tooltip("Boost / Effect: status effect id applied (resolved through the content registry).")]
        public string effectId;
        [Tooltip("Push: the push speed falls off with the distance to the zone's origin: value / max(pushFalloffMinDistance, distance) (fans).")]
        public bool pushFalloff;
        [Tooltip("Push with falloff: distances below this (m) count as this, so the push stays finite at the centre.")]
        public float pushFalloffMinDistance = 2f;
        [Tooltip("Push: upper limit of the drift speed (m/s).")]
        public float pushMaxSpeed = 15f;

        readonly HashSet<Kart> pushed = new();
        Dictionary<Kart, int> padContacts;

        [AutoStaticsCleanup] static readonly List<TrackZone> speedPads = new();
        [AutoStaticsCleanup] static readonly List<TrackZone> killZones = new();
        /// <summary>All enabled speed pads (<see cref="TrackZoneKind.Boost"/>), for computer drivers.</summary>
        public static IReadOnlyList<TrackZone> SpeedPads => speedPads;
        /// <summary>All enabled kill zones (<see cref="TrackZoneKind.Kill"/>), for computer drivers.</summary>
        public static IReadOnlyList<TrackZone> KillZones => killZones;

        Modding.StatusEffectDefinition effect;
        bool effectResolved;
        BoxCollider box;

        void OnEnable()
        {
            if (kind == TrackZoneKind.Boost) speedPads.Add(this);
            if (kind == TrackZoneKind.Kill) killZones.Add(this);
            if (kind == TrackZoneKind.Portal && transferBridge != null && respawnPoint != null)
                transferBridge.SetActive(false);
        }

        void OnDisable()
        {
            speedPads.Remove(this);
            padContacts?.Clear();
            killZones.Remove(this);
        }

        /// <summary><paramref name="point"/> lies inside the zone's box.</summary>
        public bool Contains(Vector3 point)
        {
            if (box == null && !TryGetComponent(out box)) return false;
            var local = box.transform.InverseTransformPoint(point) - box.center;
            var half = box.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        Modding.StatusEffectDefinition Effect
        {
            get
            {
                if (effectResolved) return effect;
                effectResolved = true;
                effect = TrackEffect.Resolve(effectId);
                return effect;
            }
        }

        void OnTriggerEnter(Collider other)
        {
            var kart = Kart.FromCollider(other);
            // A remote racer meets the zones on its own client.
            if (kart == null || kart.IsRemote) return;
            switch (kind)
            {
                case TrackZoneKind.RespawnPoint:
                    if (respawnPoint != null) kart.Progress.SetRespawnOverride(new Pose(respawnPoint.position, respawnPoint.rotation));
                    break;
                case TrackZoneKind.Kill:
                    kart.RequestRespawn();
                    break;
                case TrackZoneKind.Boost:
                    padContacts ??= new();
                    padContacts.TryGetValue(kart, out var contacts);
                    padContacts[kart] = contacts + 1;
                    if (contacts == 0) Boost(kart);
                    break;
                case TrackZoneKind.Portal:
                    CrossPortal(kart);
                    break;
            }
        }

        void OnTriggerExit(Collider other)
        {
            if (padContacts == null) return;
            var kart = Kart.FromCollider(other);
            if (kart == null || !padContacts.TryGetValue(kart, out var contacts)) return;
            if (contacts == 1) padContacts.Remove(kart);
            else padContacts[kart] = contacts - 1;
        }

        void OnTriggerStay(Collider other)
        {
            if (kind != TrackZoneKind.Push && kind != TrackZoneKind.Effect && kind != TrackZoneKind.Portal) return;
            var kart = Kart.FromCollider(other);
            // Ghost karts (eliminated online karts that drive on) still get pushed and track effects.
            if (kart == null || (kart.Eliminated && !kart.IsGhost) || kart.IsRemote) return;
            if (kind == TrackZoneKind.Portal)
            {
                CrossPortal(kart);
                return;
            }
            if (kind == TrackZoneKind.Effect)
            {
                if (Effect != null && !kart.Effects.Has(Effect)) kart.Effects.Apply(Effect);
                return;
            }
            // Each kart once per physics step (its colliders all report the stay).
            if (!pushed.Add(kart)) return;
            var rb = kart.Physics.Body;
            var target = pushFalloff ? value / Mathf.Max(pushFalloffMinDistance, Vector3.Distance(kart.transform.position, transform.position)) : value;
            rb.position += transform.forward * (Mathf.Min(target, pushMaxSpeed) * Time.fixedDeltaTime);
        }

        // The axles can touch the trigger before the driver reaches the aperture. Use the body centre, not the
        // first collider contact. Keep the overshoot, drift, vertical speed and spin in the new frame. The box
        // must be deeper than a physics step at top speed. A second collider callback sees the body at the exit.
        void CrossPortal(Kart kart)
        {
            if (respawnPoint == null || (kart.Eliminated && !kart.IsGhost)) return;
            var body = kart.Physics.Body;
            var offset = body.position - transform.position;
            var forward = transform.forward;
            if (Vector3.Dot(offset, forward) < 0f || Vector3.Dot(body.linearVelocity, forward) <= 0f || !Contains(body.position)) return;
            Transport(kart);
        }

        /// <summary>Transfer a kart after a crossing, preserving overshoot, drift and spin. Also used by scripted kart motion.</summary>
        public void Transport(Kart kart)
        {
            var body = kart.Physics.Body;
            var turn = PortalRotation;
            var position = ThroughPortal(body.position);
            var rotation = turn * body.rotation;
            body.position = position;
            body.rotation = rotation;
            body.transform.SetPositionAndRotation(position, rotation);
            body.linearVelocity = turn * body.linearVelocity;
            body.angularVelocity = turn * body.angularVelocity;
            kart.Progress.ResetProjection();
            var chase = RaceManager.Current != null ? RaceManager.Current.ChaseCamera : null;
            if (chase != null && ReferenceEquals(chase.Target, kart)) chase.ThroughPortal(this);
        }

        /// <summary>Rotate directions, orientations and velocities from the entry into the exit frame.</summary>
        public Quaternion PortalRotation => respawnPoint.rotation * Quaternion.Inverse(transform.rotation);

        /// <summary>Map a world point through this gate, including any travel beyond the entry plane.</summary>
        public Vector3 ThroughPortal(Vector3 point) =>
            respawnPoint.position + PortalRotation * (point - transform.position);

        /// <summary>Test a forward sweep against the trigger's centre plane, even if neither endpoint is inside the box.</summary>
        public bool TryCrossing(Vector3 from, Vector3 to, out float fraction)
        {
            fraction = 0f;
            if (!isActiveAndEnabled || kind != TrackZoneKind.Portal || respawnPoint == null) return false;
            var normal = transform.forward;
            var distance = Vector3.Dot(transform.position - from, normal);
            var approach = Vector3.Dot(to - from, normal);
            if (distance < 0f || approach <= 0f || distance > approach) return false;
            var t = distance / approach;
            if (!Contains(Vector3.LerpUnclamped(from, to, t)) || !box.enabled) return false;
            fraction = t;
            return true;
        }

        void FixedUpdate()
        {
            if (pushed.Count > 0) pushed.Clear();
        }

        // Races: the pad turns the kart to its forward axis. Battles drive circuits both ways, so the pad boosts the kart the
        // way it faces and leaves its heading alone.
        void Boost(Kart kart)
        {
            if (kart.Eliminated && !kart.IsGhost) return;
            var rb = kart.Physics.Body;
            // On the ground the pad drives along the surface. A kart crossing it in the air (off a crest, nose up) only
            // gets horizontal speed and keeps its pitch and roll, so the pad never launches it upwards.
            var grounded = kart.Physics.IsGrounded;
            var up = grounded ? kart.transform.up : Vector3.up;
            var race = RaceManager.Current;
            var battle = race != null && race.IsBattle;
            var fwd = Vector3.ProjectOnPlane(battle ? kart.transform.forward : transform.forward, up).normalized;
            if (fwd.sqrMagnitude < 0.5f) return;
            if (!battle)
            {
                rb.rotation = grounded
                    ? Quaternion.LookRotation(fwd, up)
                    : Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.ProjectOnPlane(kart.transform.forward, up), fwd, up), up) * rb.rotation;
                rb.angularVelocity = Vector3.zero;
            }
            // MHK3 SpeedUp: the pad effect (higher top speed) first, then straight to the resulting top speed.
            if (Effect != null) kart.Effects.ApplySpeedPad(Effect);
            var speed = Mathf.Max(Vector3.Dot(rb.linearVelocity, fwd), kart.Physics.MaxSpeed());
            rb.linearVelocity = fwd * speed + Vector3.Project(rb.linearVelocity, up);
        }
    }
}
