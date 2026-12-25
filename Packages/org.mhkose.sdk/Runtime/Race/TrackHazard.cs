using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>How a track hazard hits karts.</summary>
    public enum HazardKind
    {
        /// <summary>Hits on any contact. Its colliders become triggers.</summary>
        Touch,
        /// <summary>Hits a kart only when it comes down on its roof. From the side it is a solid wall.</summary>
        Stomp,
        /// <summary>Blocks karts without costing health. Protected karts can drive through it.</summary>
        Solid,
    }

    /// <summary>Moving obstacle that applies a status effect to karts it hits. Move it with a Prop Animator.</summary>
    /// <remarks>Must run after the Prop Animator in each physics step.</remarks>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(10)]
    [AddComponentMenu("MHK/Track/Track Hazard")]
    public partial class TrackHazard : MonoBehaviour
    {
        [Tooltip("When the hazard hits a kart.")]
        public HazardKind kind = HazardKind.Touch;
        [Tooltip("ID of the status effect for karts that are hit. Leave it empty on a Solid hazard that only pushes.")]
        public string effectId = KartReactions.Flatten;
        [Tooltip("Speed in metres per second at which a Solid hazard throws karts back. Zero makes it a plain moving wall.")]
        [Min(0f)] public float knockback;
        [Tooltip("Computer drivers steer out of its way when it comes towards them along the road.")]
        public bool aiAvoids;

        [NoAutoStaticsCleanup] static readonly ContactPoint[] Contacts = new ContactPoint[16];
        [AutoStaticsCleanup] static readonly List<TrackHazard> avoided = new();
        [AutoStaticsCleanup] internal static readonly Dictionary<Collider, Rigidbody> Machines = new();
        [AutoStaticsCleanup] internal static int Revision;
        const float MaxSpeed = 80f;
        const float StompMinDownSpeed = 0.3f, StompMinVerticalNormal = 0.6f, StompMinRoofHeight = 0.3f;

        Rigidbody body;
        Collider shape;
        Collider[] shapes;
        StatusEffectDefinition effect;
        bool effectResolved;
        Vector3 stepStartPos;
        Quaternion stepStartRot = Quaternion.identity;

        public static IReadOnlyList<TrackHazard> Avoided => avoided;

        public Vector3 Position => shape != null ? shape.bounds.center : body.position;

        /// <summary>Half the width in metres, from the x size of a box collider or else from the bounds.</summary>
        public float HalfWidth { get; private set; }

        /// <summary>Velocity in m/s over the last physics step. Teleports are left out.</summary>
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

        void OnCollisionEnter(Collision c)
        {
            if (kind == HazardKind.Solid && knockback > 0f && c.contactCount > 0)
                Rebound(c.collider, -c.GetContact(0).normal);
            else Hit(c);
        }

        void Rebound(Collider other, Vector3 away)
        {
            var kart = LocalKart(other);
            if (kart == null || kart.Effects.IsProtected || Powerups.OnlineItems.IsMirror(kart)) return;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) return;
            away.Normalize();
            if (!string.IsNullOrEmpty(effectId) && !kart.Effects.Has(Effect))
                KartReactions.Apply(kart, Effect);
            var rb = kart.Physics.Body;
            var missing = knockback - Vector3.Dot(rb.linearVelocity, away);
            if (missing > 0f) rb.linearVelocity += missing * away;
        }

        void OnCollisionStay(Collision c) => Hit(c);
        void OnTriggerEnter(Collider other) => Touch(other);
        void OnTriggerStay(Collider other) => Touch(other);

        void Touch(Collider other)
        {
            if (kind != HazardKind.Touch || !Victim(other, out var kart, out var def)) return;
            if (KartReactions.ApplyHazard(kart, def) && def.respawnOnEnd)
                kart.Physics.BeginHazardRecovery(body);
        }

        void Hit(Collision c)
        {
            if (kind == HazardKind.Stomp && Victim(c.collider, out var kart, out var def) && Stomps(kart, c)) KartReactions.ApplyHazard(kart, def);
        }

        Kart LocalKart(Collider other)
        {
            var kart = Kart.FromCollider(other);
            return kart == null || kart.IsRemote || kart.Eliminated || kart.Progress.Finished || kart.Effects.Ghost
                || kart.Effects.HasRespawnPending || kart.Effects.Modifiers.hazardBurst != null || kart.Physics.PassingHazard(body)
                ? null : kart;
        }

        bool Victim(Collider other, out Kart kart, out StatusEffectDefinition def)
        {
            kart = LocalKart(other);
            def = kart != null ? Effect : null;
            return def != null && !kart.Effects.Has(def);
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
                if (Mathf.Abs(Vector3.Dot(cp.normal, up)) < StompMinVerticalNormal) continue;
                if (Vector3.Dot(cp.point - centre, up) < StompMinRoofHeight * halfHeight) continue;
                var local = Quaternion.Inverse(body.rotation) * (cp.point - body.position);
                var before = stepStartPos + stepStartRot * local;
                var hazardVel = (cp.point - before) / dt;
                if (Vector3.Dot(hazardVel - kartBody.GetPointVelocity(cp.point), up) <= -StompMinDownSpeed) return true;
            }
            return false;
        }
    }
}
