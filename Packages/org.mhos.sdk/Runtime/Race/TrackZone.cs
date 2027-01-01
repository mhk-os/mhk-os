using System.Collections.Generic;
using MHK.Karts;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>What a track zone does to karts. The numbers are saved in scenes, so never change or reuse them.</summary>
    public enum TrackZoneKind
    {
        [Tooltip("After entering, karts respawn at Respawn Point until they are back on the racing line.")] RespawnPoint = 1,
        [Tooltip("Respawns karts as soon as they enter.")] Kill = 2,
        [Tooltip("Speed pad. Turns the kart to the zone's forward axis, applies the effect and brings the kart to its top speed. In battles the kart keeps its heading.")] Boost = 3,
        [Tooltip("Pushes karts inside along the zone's forward axis, on top of their own motion. Use it for conveyor belts and fans.")] Push = 4,
        [Tooltip("Karts have the effect for as long as they stay inside.")] Effect = 5,
        [Tooltip("Karts that cross the centre plane along the zone's forward axis come out at Respawn Point. The way back needs a second zone that faces the other way.")] Portal = 6,
    }

    /// <summary>Box trigger that acts on the karts inside it, such as a speed pad, a kill zone or a portal.</summary>
    [RequireComponent(typeof(BoxCollider))]
    [AddComponentMenu("MHK/Track/Track Zone")]
    public partial class TrackZone : MonoBehaviour
    {
        [Tooltip("What the zone does to karts.")]
        public TrackZoneKind kind = TrackZoneKind.RespawnPoint;
        [Tooltip("Speed in metres per second at which a Push zone moves karts.")]
        public float value = 20f;
        [Tooltip("Where karts respawn, or where they leave a portal. Its forward axis points in driving direction.")]
        public Transform respawnPoint;
        [Tooltip("Flat surface in the middle of the portal that shows the view from the exit. It must face against the zone's forward axis. Empty means no view.")]
        public MeshRenderer portalWindow;
        [Tooltip("Road to the exit for game versions without portals. It is switched off when the portal works. Can be empty.")]
        public GameObject transferBridge;
        [Tooltip("ID of the status effect that a Boost or Effect zone applies.")]
        public string effectId;
        [Tooltip("Makes a Push zone weaker with distance from its origin. Value is then divided by the distance in metres.")]
        public bool pushFalloff;
        [Tooltip("Distance in metres below which the push no longer gets stronger. Used with Push Falloff.")]
        public float pushFalloffMinDistance = 2f;

        /// <summary>Upper limit of a push zone's speed in m/s.</summary>
        public const float MaxPushSpeed = 15f;

        readonly HashSet<Kart> pushed = new();
        Dictionary<Kart, int> padContacts;

        [AutoStaticsCleanup] static readonly List<TrackZone> speedPads = new();
        [AutoStaticsCleanup] static readonly List<TrackZone> killZones = new();
        public static IReadOnlyList<TrackZone> SpeedPads => speedPads;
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
            if (!pushed.Add(kart)) return;
            var rb = kart.Physics.Body;
            var target = pushFalloff ? value / Mathf.Max(pushFalloffMinDistance, Vector3.Distance(kart.transform.position, transform.position)) : value;
            rb.position += transform.forward * (Mathf.Min(target, MaxPushSpeed) * Time.fixedDeltaTime);
        }

        void CrossPortal(Kart kart)
        {
            if (respawnPoint == null || (kart.Eliminated && !kart.IsGhost)) return;
            var body = kart.Physics.Body;
            var offset = body.position - transform.position;
            var forward = transform.forward;
            if (Vector3.Dot(offset, forward) < 0f || Vector3.Dot(body.linearVelocity, forward) <= 0f || !Contains(body.position)) return;
            Transport(kart);
        }

        /// <summary>Moves a kart to the exit and keeps its overshoot, speed and spin.</summary>
        public void Transport(Kart kart)
        {
            var body = kart.Physics.Body;
            var turn = PortalRotation;
            var position = ThroughPortal(body.position);
            var rotation = turn * body.rotation;
            kart.Physics.SnapPose(position, rotation);
            body.linearVelocity = turn * body.linearVelocity;
            body.angularVelocity = turn * body.angularVelocity;
            kart.Progress.ResetProjection();
            var chase = RaceManager.Current != null ? RaceManager.Current.ChaseCamera : null;
            if (chase != null && ReferenceEquals(chase.Target, kart)) chase.ThroughPortal(this);
        }

        /// <summary>Rotation from the entry's frame to the exit's.</summary>
        public Quaternion PortalRotation => respawnPoint.rotation * Quaternion.Inverse(transform.rotation);

        public Vector3 ThroughPortal(Vector3 point) =>
            respawnPoint.position + PortalRotation * (point - transform.position);

        /// <summary>Whether a forward move crosses the portal's centre plane. Works even if neither end is inside the box.</summary>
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

        void Boost(Kart kart)
        {
            if (kart.Eliminated && !kart.IsGhost) return;
            var rb = kart.Physics.Body;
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
            if (Effect != null) kart.Effects.ApplySpeedPad(Effect);
            var speed = Mathf.Max(Vector3.Dot(rb.linearVelocity, fwd), kart.Physics.MaxSpeed());
            rb.linearVelocity = fwd * speed + Vector3.Project(rb.linearVelocity, up);
        }
    }
}
