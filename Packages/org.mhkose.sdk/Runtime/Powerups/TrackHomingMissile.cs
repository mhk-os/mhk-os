using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// MHK2 homing missile (activate 0x4578a0, update 0x457b30): flies along the racing line towards the current race
    /// leader, locks on once armed and close, and switches targets if the lead changes. It flies through other karts.
    /// Ghost Ride and Molehill still attract and consume it, but block its damage.
    /// While the locked target is respawn-protected the missile waits behind it and strikes when the protection ends,
    /// so a respawn never dodges it.
    /// </summary>
    public partial class TrackHomingMissile : PowerupBehaviour, INetProjectile
    {
        const float LaunchHeight = 1f;
        const float VerticalWeight = 0.25f;
        const float ArriveDistance = 1f;
        const float HitDistance = 2f;
        const float MinTravelSqr = 1e-4f;
        const float MinCorrectSpeedSqr = 0.01f;

        [SerializeField] float speed = 70f;
        [SerializeField] float lockedSpeed = 90f;
        [SerializeField] float armDelay = 2f;
        [SerializeField] float lifetime = 15f;
        [SerializeField] float activationDistance = 100f;
        [SerializeField] float lockDistance = 20f;
        [SerializeField] float cruiseLookAhead = 10f;
        [SerializeField] float cruiseHeight = 2f;
        [Tooltip("Distance (m) behind a respawn-protected target where the missile waits for the protection to end. Its " +
                 "lifetime does not run while it waits.")]
        [SerializeField] float waitDistance = 6f;
        [SerializeField] float lockedHeight = 1.25f;
        [SerializeField] StatusEffectDefinition hitEffect;
        [SerializeField] GameObject impactVfx;
        [Tooltip("Loop that follows the missile while it flies (MHK2 PSR_move).")]
        [SerializeField] Audio.LoopSound flightLoop = new();
        [Tooltip("One-shot when it locks on its target (MHK2 PSR_targetlocked).")]
        [SerializeField] AudioClip lockSound;
        [Tooltip("One-shot where it hits its target (MHK2 PSR_hit).")]
        [SerializeField] AudioClip hitSound;
        [Tooltip("One-shot where it ends without a hit: lifetime over or target missed (MHK2 PSR_fail).")]
        [SerializeField] AudioClip failSound;
        [Tooltip("How far the hit and fail one-shots carry (a floor volume above 0 makes them heard anywhere on the track).")]
        [SerializeField] Audio.SoundRange endSoundRange = new();
        [Tooltip("Spin of the model around its flight axis (deg/s).")]
        [SerializeField] float rollSpeed = 180f;
        [SerializeField] Transform model;

        float life, arm, currentSpeed;
        int dir = 1;
        int segment = -1;
        Vector3 travel;

        [AutoStaticsCleanup] static readonly List<TrackHomingMissile> active = new();
        /// <summary>Missiles in flight (AI threat detection).</summary>
        public static IReadOnlyList<TrackHomingMissile> Active => active;
        /// <summary>The current race leader.</summary>
        public Kart Hunted => ChosenTarget;
        public bool Locked { get; private set; }
        /// <summary>The arm delay has passed, so it can lock on (before that it flies past karts).</summary>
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
            // Original world speeds, lifetime and arm delay (not scaled with the karts).
            life = lifetime;
            arm = armDelay;
            currentSpeed = speed;
            travel = Owner.transform.forward;
            transform.SetPositionAndRotation(Owner.transform.position + Vector3.up * LaunchHeight, Quaternion.LookRotation(travel, Vector3.up));
            ChosenTarget = PowerupTargeting.RaceLeader();
            Effects.EffectLoopSound.Play(gameObject, flightLoop);
            InterpolatePose();
        }

        // The model's roll is visual only: it follows frame time.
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
