using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Fires a missile that flies along the racing line and hits the race leader. It passes through all other karts, and
    /// can hit the kart that fired it if that kart leads.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Track Homing Missile")]
    public partial class TrackHomingMissile : PowerupBehaviour, INetProjectile
    {
        const float LaunchHeight = 1f;
        const float VerticalWeight = 0.25f;
        const float ArriveDistance = 1f;
        const float HitDistance = 2f;
        const float MinTravelSqr = 1e-4f;
        const float MinCorrectSpeedSqr = 0.01f;

        [Tooltip("Speed in m/s while the missile follows the racing line.")]
        [SerializeField] float speed = 70f;
        [Tooltip("Speed in m/s once the missile has locked on.")]
        [SerializeField] float lockedSpeed = 90f;
        [Tooltip("Seconds after the launch before the missile can lock on.")]
        [SerializeField] float armDelay = 2f;
        [Tooltip("Seconds until the missile ends on its own.")]
        [SerializeField] float lifetime = 15f;
        [Tooltip("Distance in metres along the track. If the leader is further than this behind the missile, it turns round.")]
        [SerializeField] float activationDistance = 100f;
        [Tooltip("Distance in metres along the track within which the missile locks on to the leader.")]
        [SerializeField] float lockDistance = 20f;
        [Tooltip("Distance in metres ahead of the missile at which it aims for the racing line.")]
        [SerializeField] float cruiseLookAhead = 10f;
        [Tooltip("Height in metres above the racing line at which the missile flies.")]
        [SerializeField] float cruiseHeight = 2f;
        [Tooltip("Distance in metres behind a respawning leader at which the missile waits until it can hit. Its lifetime " +
                 "stops while it waits.")]
        [SerializeField] float waitDistance = 6f;
        [Tooltip("Height in metres above the leader's kart at which the missile aims once it has locked on.")]
        [SerializeField] float lockedHeight = 1.25f;
        [Tooltip("Status effect given to the leader when the missile hits.")]
        [SerializeField] StatusEffectDefinition hitEffect;
        [Tooltip("Effect prefab spawned wherever the missile ends.")]
        [SerializeField] GameObject impactVfx;
        [Tooltip("Loop that follows the missile while it flies.")]
        [SerializeField] Audio.LoopSound flightLoop = new();
        [Tooltip("Played when the missile locks on.")]
        [SerializeField] AudioClip lockSound;
        [Tooltip("Played where the missile hits the leader.")]
        [SerializeField] AudioClip hitSound;
        [Tooltip("Played where the missile ends without a hit.")]
        [SerializeField] AudioClip failSound;
        [Tooltip("How far the Hit Sound and Fail Sound can be heard.")]
        [SerializeField] Audio.SoundRange endSoundRange = new();
        [Tooltip("How fast the Model rolls in flight, in degrees per second.")]
        [SerializeField] float rollSpeed = 180f;
        [Tooltip("Child with the model that rolls in flight. If empty, nothing rolls.")]
        [SerializeField] Transform model;

        float life, arm, currentSpeed;
        int dir = 1;
        int segment = -1;
        Vector3 travel;

        [AutoStaticsCleanup] static readonly List<TrackHomingMissile> active = new();
        /// <summary>All missiles in flight.</summary>
        public static IReadOnlyList<TrackHomingMissile> Active => active;
        /// <summary>The current race leader. It changes when somebody else takes the lead.</summary>
        public Kart Hunted => ChosenTarget;
        public bool Locked { get; private set; }
        public bool Armed => arm <= 0f;

        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

        public bool Flying => true;
        public Vector3 NetPosition => SimulatedPosition;
        public Vector3 NetVelocity => travel * currentSpeed;

        public void Correct(Vector3 position, Vector3 velocity)
        {
            BeginCorrection(position, ref velocity);
            if (velocity.sqrMagnitude > MinCorrectSpeedSqr)
            {
                currentSpeed = velocity.magnitude;
                travel = velocity / currentSpeed;
            }
        }

        protected internal override void OnNetHit(Kart victim) => DespawnOnHit(impactVfx, SimulatedPosition, hitSound, endSoundRange);

        protected internal override float NetHitReach => HitDistance;

        protected override void OnLaunch()
        {
            life = lifetime;
            arm = armDelay;
            currentSpeed = speed;
            travel = Owner.transform.forward;
            transform.SetPositionAndRotation(Owner.transform.position + Vector3.up * LaunchHeight, Quaternion.LookRotation(travel, Vector3.up));
            ChosenTarget = PowerupTargeting.RaceLeader();
            Effects.EffectLoopSound.Play(gameObject, flightLoop);
            InterpolatePose();
        }

        void Update()
        {
            if (model != null) model.Rotate(0f, 0f, rollSpeed * Time.deltaTime, Space.Self);
        }

        protected override void Step(float dt)
        {
            ApplyCorrection();
            ChosenTarget = PowerupTargeting.RaceLeader();
            if (Locked && Hunted == null)
            {
                Locked = false;
                currentSpeed = speed;
            }
            var waiting = Locked && Hunted.Effects.RespawnProtected;
            if (!waiting) life -= dt;
            var track = TrackRuntime.Current;
            if (life < 0f || track == null || track.MainPath == null)
            {
                Finish(null);
                return;
            }
            var path = track.MainPath;
            var myD = path.Project(transform.position, ref segment, out _);
            Vector3 aim;
            if (!Locked) aim = CruiseAim(path, myD, dt);
            else if (waiting) aim = WaitAim();
            else if (TryStrikeLocked(out aim)) return;
            Fly(aim, dt, waiting);
        }

        Vector3 CruiseAim(TrackPath path, float myD, float dt)
        {
            if (Hunted != null)
            {
                var delta = path.Delta(myD, Hunted.Progress.PathDistance);
                if (delta < -activationDistance) dir = -1;
                else if (delta > activationDistance) dir = 1;
                arm -= dt;
                var ahead = delta * dir;
                if (arm <= 0f && ahead >= 0f && ahead < lockDistance) LockOn();
            }
            return ItemSweep.PathAim(path, myD, dir * cruiseLookAhead) + Vector3.up * cruiseHeight;
        }

        void LockOn()
        {
            Locked = true;
            currentSpeed = lockedSpeed;
            PlaySfx(lockSound, transform.position);
        }

        bool TryStrikeLocked(out Vector3 aim)
        {
            var tp = Hunted.transform.position;
            aim = new Vector3(tp.x, tp.y + lockedHeight, tp.z);
            if (ItemSweep.Aim(transform.position, ref aim, out _) != null) return false;
            var v = aim - transform.position;
            v.y *= VerticalWeight;
            if (v.magnitude >= ArriveDistance) return false;
            var w = tp - transform.position;
            w.y *= VerticalWeight;
            Finish(w.magnitude < HitDistance ? Hunted : null);
            return true;
        }

        Vector3 WaitAim()
        {
            var t = Hunted.transform;
            var aim = ItemSweep.Map(t.position, t.position - t.forward * waitDistance + Vector3.up * cruiseHeight, out _);
            ItemSweep.Aim(transform.position, ref aim, out _);
            return aim;
        }

        internal override void CrossPortal(TrackZone gate, Vector3 exit)
        {
            travel = gate.PortalRotation * travel;
            segment = -1;
            base.CrossPortal(gate, exit);
        }

        void Fly(Vector3 aim, float dt, bool stopAtAim)
        {
            var to = aim - transform.position;
            if (to.sqrMagnitude > MinTravelSqr) travel = to.normalized;
            var step = currentSpeed * dt;
            if (stopAtAim) step = Mathf.Min(step, to.magnitude);
            var sweep = new ItemSweep(transform.position, transform.position + travel * step);
            transform.rotation = Quaternion.LookRotation(travel, Vector3.up);
            do
            {
                transform.position = sweep.To;
                if (!Locked || stopAtAim) continue;
                var point = Hunted.transform.position + Vector3.up * lockedHeight;
                var contact = Core.GeometryUtil.ClosestOnSegment(point, sweep.From, sweep.To, 1e-8f);
                var delta = point - contact;
                delta.y *= VerticalWeight;
                if (delta.sqrMagnitude >= ArriveDistance * ArriveDistance) continue;
                transform.position = contact;
                TryStrikeLocked(out _);
                return;
            } while (sweep.Next(this));
        }

        void Finish(Kart victim)
        {
            if (victim == null)
            {
                Despawn(impactVfx, transform.position, failSound, endSoundRange);
                return;
            }
            HitKart(victim, hitEffect);
            DespawnOnHit(impactVfx, transform.position, hitSound, endSoundRange);
        }
    }
}
