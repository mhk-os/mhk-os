using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    public enum HazardKind
    {
        /// <summary>Any contact squashes the kart (rolling cannonballs, tumbling boulders).</summary>
        Touch,
        /// <summary>Squashes only a kart it comes down on from above. Its sides are a solid (moving) wall.</summary>
        Stomp,
        /// <summary>Moving obstacle that can be driven through with protection but never squashes a kart.</summary>
        Solid,
    }

    /// <summary>
    /// Moving kinematic hazard (MHK3 and TINcan crushers) that applies <see cref="effectId"/> to karts it hits, costing
    /// them health (<see cref="KartReactions.ApplyHazard"/>). Touch hazards are triggers, Stomp hazards stay solid and
    /// only fire when coming down on a kart's roof. Moved by a
    /// <see cref="PropAnimator"/> on the <see cref="RaceClock"/>; execution order 10 so the step's start pose is read
    /// after the animator placed its bodies (it teleports them on the first step after GO and on replay seeks).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(10)]
    public partial class TrackHazard : MonoBehaviour
    {
        [Tooltip("Touch: any contact hits. Stomp: only coming down on a kart's roof hits. Solid: blocks without damage.")]
        public HazardKind kind = HazardKind.Touch;
        [Tooltip("Status effect id applied to the hit kart (resolved through the content registry). A shared reaction such " +
                 "as core.reaction.flatten, or a track game's own effect based on one (mhk3.hit.crushed).")]
        public string effectId = KartReactions.Flatten;
        [Tooltip("Stomp: minimum downward speed of the hazard relative to the kart at the contact (m/s).")]
        public float minDownSpeed = 0.3f;
        [Tooltip("Stomp: the contact normal must be at least this vertical (|dot(normal, kart up)|).")]
        [Range(0f, 1f)] public float minVerticalNormal = 0.6f;
        [Tooltip("Stomp: contact height above the kart's centre of mass as a fraction of the kart collider's half height.")]
        [Range(0f, 1f)] public float minRoofHeight = 0.3f;
        [Tooltip("Computer drivers steer out of its way while it comes towards them along the road (a train on the line).")]
        public bool aiAvoids;

        [NoAutoStaticsCleanup] static readonly ContactPoint[] Contacts = new ContactPoint[16];
        [AutoStaticsCleanup] static readonly List<TrackHazard> avoided = new();
        // Pair exclusions must already be in place before the first contact, including newly activated event props.
        [AutoStaticsCleanup] internal static readonly Dictionary<Collider, Rigidbody> Machines = new();
        [AutoStaticsCleanup] internal static int Revision;
        // A pose change faster than this between steps is a teleport (GO, a replay seek), not motion.
        const float MaxSpeed = 80f;

        Rigidbody body;
        Collider shape;
        Collider[] shapes;
        StatusEffectDefinition effect;
        bool effectResolved;
        Vector3 stepStartPos;
        Quaternion stepStartRot = Quaternion.identity;

        /// <summary>The enabled hazards with <see cref="aiAvoids"/> set.</summary>
        public static IReadOnlyList<TrackHazard> Avoided => avoided;

        /// <summary>Centre of the hazard's collider.</summary>
        public Vector3 Position => shape != null ? shape.bounds.center : body.position;

        /// <summary>Half its width across the way it moves (m), from a box collider's x size or else its bounds.</summary>
        public float HalfWidth { get; private set; }

        /// <summary>Velocity (m/s) over the last physics step.</summary>
        public Vector3 Velocity { get; private set; }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            shapes = GetComponentsInChildren<Collider>(true);
            foreach (var c in shapes)
            {
                if (c.attachedRigidbody != body) continue;
                if (shape == null) shape = c;
                if (kind == HazardKind.Touch) c.isTrigger = true;
            }
            HalfWidth = shape is BoxCollider box ? box.size.x * 0.5f * Mathf.Abs(box.transform.lossyScale.x)
                : shape != null ? Mathf.Min(shape.bounds.extents.x, shape.bounds.extents.z) : 0.5f;
        }

        void OnEnable()
        {
            stepStartPos = body.position;
            stepStartRot = body.rotation;
            Velocity = Vector3.zero;
            if (aiAvoids) avoided.Add(this);
            Register(body, shapes, true);
        }

        void OnDisable()
        {
            avoided.Remove(this);
            Register(body, shapes, false);
        }

        internal static void Register(Rigidbody owner, Collider[] colliders, bool active)
        {
            foreach (var c in colliders)
            {
                if (active)
                {
                    if (c.attachedRigidbody == owner) Machines[c] = owner;
                }
                else if (Machines.TryGetValue(c, out var registered) && registered == owner) Machines.Remove(c);
            }
            Revision++;
        }

        // Pose at the start of the physics step. Collision callbacks run after the step and compare against it.
        void FixedUpdate()
        {
            var velocity = (body.position - stepStartPos) / Time.fixedDeltaTime;
            if (velocity.sqrMagnitude < MaxSpeed * MaxSpeed) Velocity = velocity;
            stepStartPos = body.position;
            stepStartRot = body.rotation;
        }

        StatusEffectDefinition Effect
        {
            get
            {
                if (effectResolved) return effect;
                effectResolved = true;
                effect = TrackEffect.Resolve(effectId);
                if (effect == null) Debug.LogWarning($"[TrackHazard] {name}: effect '{effectId}' not found");
                return effect;
            }
        }

        // Solid machines only block; they do not apply a hit.
        void OnCollisionEnter(Collision c) => Hit(c);
        void OnCollisionStay(Collision c) => Hit(c);
        void OnTriggerEnter(Collider other) => Touch(other);
        void OnTriggerStay(Collider other) => Touch(other);

        void Touch(Collider other)
        {
            if (kind == HazardKind.Touch && Victim(other, out var kart, out var def)) KartReactions.ApplyHazard(kart, def);
        }

        void Hit(Collision c)
        {
            if (kind == HazardKind.Stomp && Victim(c.collider, out var kart, out var def) && Stomps(kart, c)) KartReactions.ApplyHazard(kart, def);
        }

        bool Victim(Collider other, out Kart kart, out StatusEffectDefinition def)
        {
            kart = Kart.FromCollider(other);
            // A remote racer is hit by hazards on its own client (its state shows the effect).
            // Trains keep running past the parked finishers while the results screen is up.
            def = kart == null || kart.IsRemote || kart.Eliminated || kart.Progress.Finished || kart.Effects.Ghost
                || kart.Effects.Modifiers.hazardBurst != null || kart.Physics.PassingHazard(body) ? null : Effect;
            return def != null && !kart.Effects.Has(def) && !kart.Effects.HasRespawnPending;
        }

        bool Stomps(Kart kart, Collision c)
        {
            var kartBody = kart.Physics.Body;
            var up = kart.transform.up;
            var centre = kartBody.worldCenterOfMass;
            var halfHeight = c.collider.bounds.extents.y;
            var dt = Time.fixedDeltaTime;
            var n = c.GetContacts(Contacts);
            for (var i = 0; i < n; i++)
            {
                var cp = Contacts[i];
                if (Mathf.Abs(Vector3.Dot(cp.normal, up)) < minVerticalNormal) continue;
                if (Vector3.Dot(cp.point - centre, up) < minRoofHeight * halfHeight) continue;
                // Velocity of the hazard's surface at the contact over the last step (kinematic: from its poses).
                var local = Quaternion.Inverse(body.rotation) * (cp.point - body.position);
                var before = stepStartPos + stepStartRot * local;
                var hazardVel = (cp.point - before) / dt;
                if (Vector3.Dot(hazardVel - kartBody.GetPointVelocity(cp.point), up) <= -minDownSpeed) return true;
            }
            return false;
        }
    }
}
