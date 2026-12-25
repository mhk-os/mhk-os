using MHK.Audio;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Powerups
{
    public readonly struct PowerupContext
    {
        public readonly Kart owner;
        public readonly PowerupDefinition definition;
        public readonly bool backwards;
        /// <summary>Id of this use, shared by everything it spawns. A kart loses health only once per use. 0 means none.</summary>
        public readonly int usage;
        /// <summary>Race tick of the use. Online, the other clients get the sender's tick.</summary>
        public readonly int tick;
        /// <summary>Target the user chose, sent with an online use. Null while <see cref="targetGiven"/> is set means there was none.</summary>
        public readonly Kart target;
        public readonly bool targetGiven;
        /// <summary>Number of this shot within a burst, starting at 0.</summary>
        public readonly int shot;

        public PowerupContext(Kart owner, PowerupDefinition definition, bool backwards, int usage)
            : this(owner, definition, backwards, usage, RaceClock.Ticks, null, false) { }

        public PowerupContext(Kart owner, PowerupDefinition definition, bool backwards, int usage, int tick, Kart target, bool targetGiven,
                              int shot = 0)
        {
            this.owner = owner;
            this.definition = definition;
            this.backwards = backwards;
            this.usage = usage;
            this.tick = tick;
            this.target = target;
            this.targetGiven = targetGiven;
            this.shot = shot;
        }

        public PowerupContext WithShot(int n) => new(owner, definition, backwards, usage, tick, target, targetGiven, n);
    }

    /// <summary>A behaviour that carries its object to the place where it comes to rest.</summary>
    public interface ILandingPowerup
    {
        bool Landed { get; }
    }

    /// <summary>A moving item whose owner reports its state online. The other clients correct theirs to match.</summary>
    public interface INetProjectile
    {
        /// <summary>False once the object rests. The owner then sends its landing position.</summary>
        bool Flying { get; }
        /// <summary>Position of the last simulated step.</summary>
        Vector3 NetPosition { get; }
        Vector3 NetVelocity { get; }
        /// <summary>Blends towards a reported state that is already extrapolated to the current tick.</summary>
        void Correct(Vector3 position, Vector3 velocity);
    }

    /// <summary>
    /// Base of the components on a powerup's use prefab. Gameplay must run in <see cref="Step"/> and never on frame time,
    /// so that a use plays out alike on every online client.
    /// </summary>
    public abstract class PowerupBehaviour : MonoBehaviour
    {
        [Tooltip("Volume of the one-shot sounds of this component.")]
        [SerializeField, Range(0f, 1f)] protected float soundVolume = 1f;

        const float CorrectionShare = 0.2f;
        const float CorrectionDoneSqr = 1e-6f;

        ILandingPowerup landing;
        PoseInterpolation interpolation;
        Vector3 correction;

        protected PowerupContext Context { get; private set; }
        protected Kart Owner => Context.owner;
        /// <summary>Divide a kart velocity by this to get the unscaled speeds that items use.</summary>
        protected float SpeedScale => Owner != null && Owner.Physics != null ? Owner.Physics.SpeedScale : KartPhysics.GlobalSpeedScale;
        protected int LaunchTick => Context.tick;
        /// <summary>The kart this use aims at, sent with an online use. Null when it has none.</summary>
        public Kart ChosenTarget { get; protected set; }
        /// <summary>True while an <see cref="ILandingPowerup"/> on this object still carries it.</summary>
        protected bool InFlight => landing != null && !landing.Landed;
        /// <summary>True once an <see cref="ILandingPowerup"/> has put this object down. Always false without one.</summary>
        protected bool HasLanded => landing != null && landing.Landed;

        /// <summary>Seconds after the launch during which a placed or thrown hazard spares its owner.</summary>
        public static float OwnerHazardImmunity =>
            Core.GameRoot.Instance != null && Core.GameRoot.Instance.Config != null ? Core.GameRoot.Instance.Config.ownerHazardImmunity : 0f;

        public void Launch(PowerupContext ctx)
        {
            Context = ctx;
            TryGetComponent(out landing);
            OnLaunch();
        }

        protected abstract void OnLaunch();

        /// <summary>One physics step of gameplay. Not called while disabled.</summary>
        protected virtual void Step(float dt) { }

        /// <summary>
        /// Whether several steps can run at once to catch up with an online use that started earlier. Must be false for
        /// behaviours that move karts or rigidbodies through the physics step.
        /// </summary>
        protected internal virtual bool FastForwards => true;

        void FixedUpdate() => StepOnce();

        /// <summary>Simulates one physics step now. Also called to catch up with a late online use.</summary>
        internal void StepOnce()
        {
            Step(Time.fixedDeltaTime);
            if (interpolation != null) interpolation.Capture();
        }

        /// <summary>Draws this object between its simulated steps from now on. Call it after placing the object.</summary>
        protected void InterpolatePose()
        {
            if (interpolation == null && !TryGetComponent(out interpolation)) interpolation = gameObject.AddComponent<PoseInterpolation>();
            interpolation.Snap();
        }

        /// <summary>Position of the last simulated step. The transform may show an interpolated one.</summary>
        protected Vector3 SimulatedPosition => interpolation != null ? interpolation.SimulatedPosition : transform.position;

        /// <summary>True for the owner until <see cref="OwnerHazardImmunity"/> has passed. Other karts are never immune.</summary>
        protected bool OwnerImmune(Kart k) => k != null && k == Owner && RaceClock.SecondsAt(RaceClock.Ticks - LaunchTick) < OwnerHazardImmunity;

        /// <summary>The kart is racing and is not a ghost, so items can hit it.</summary>
        protected static bool IsTangible(Kart k) => k != null && !k.Eliminated && !k.Effects.Ghost;

        /// <summary>
        /// Applies the effect in the owner's name. Returns false when the kart refused it. A negative duration keeps the
        /// effect's own.
        /// </summary>
        protected bool HitKart(Kart k, StatusEffectDefinition effect, float durationOverride = -1f)
        {
            if (effect == null) return true;
            if (!KartReactions.Apply(k, effect, Owner, durationOverride, Usage)) return false;
            if (k == Owner && this is IPlantedHazard) Achievements.RaceAchievements.OwnHazard(k, Usage);
            return true;
        }

        protected int Usage => Context.usage;

        /// <summary>The owner's velocity in m/s. For a remote racer it comes from the latest reported state.</summary>
        protected Vector3 OwnerVelocity => OnlineItems.VelocityOf(Owner);

        /// <summary>True when this client simulates the kart. Items must never move a remote racer's kart.</summary>
        protected static bool MovesHere(Kart k) => k != null && !k.IsRemote;

        /// <summary>The owner's speed in m/s along a unit vector.</summary>
        protected float OwnerSpeedAlong(Vector3 direction) => Vector3.Dot(OwnerVelocity, direction);

        internal void MapRelease(Vector3 origin)
        {
            var sweep = new ItemSweep(origin, transform.position);
            if (sweep.Gate == null) return;
            while (sweep.Next(this)) { }
            transform.position = sweep.To;
        }

        internal virtual void CrossPortal(TrackZone gate, Vector3 exit)
        {
            correction = gate.PortalRotation * correction;
            transform.SetPositionAndRotation(exit, gate.PortalRotation * transform.rotation);
            if (interpolation != null) interpolation.Snap();
            ClearTrails();
        }

        internal void ClearTrails()
        {
            using (ListPool<TrailRenderer>.Get(out var trails))
            {
                GetComponentsInChildren(true, trails);
                foreach (var trail in trails) trail.Clear();
            }
            using (ListPool<ParticleSystem>.Get(out var particles))
            {
                GetComponentsInChildren(true, particles);
                foreach (var ps in particles)
                    if (ps.trails.enabled || ps.emission.rateOverDistanceMultiplier > 0f) ps.Clear(false);
            }
        }

        internal static Vector3 CorrectionDelta(Vector3 from, Vector3 target, ref Vector3 velocity)
        {
            var gate = ItemSweep.Aim(from, ref target, out _);
            if (gate != null) velocity = Quaternion.Inverse(gate.PortalRotation) * velocity;
            else
            {
                var local = from;
                var previous = ItemSweep.Unfold(target, ref local);
                if (previous != null)
                {
                    target = previous.ThroughPortal(target);
                    velocity = previous.PortalRotation * velocity;
                }
            }
            return target - from;
        }

        /// <summary>Starts blending towards the target and turns the velocity to match the side of a portal the shot is on.</summary>
        protected void BeginCorrection(Vector3 target, ref Vector3 velocity) =>
            correction = CorrectionDelta(SimulatedPosition, target, ref velocity);

        /// <summary>Moves the transform a share of the remaining correction. Call it at the start of a step.</summary>
        protected void ApplyCorrection()
        {
            if (correction == Vector3.zero) return;
            var move = correction * CorrectionShare;
            correction -= move;
            if (correction.sqrMagnitude < CorrectionDoneSqr) correction = Vector3.zero;
            var sweep = new ItemSweep(transform.position, transform.position + move);
            while (sweep.Next(this)) { }
            transform.position = sweep.To;
        }

        protected HeldMount HeldMountOr(HeldMount fallback) => Context.definition != null ? Context.definition.heldMount : fallback;

        protected void PlaySfx(AudioClip clip, Vector3 at, SoundRange range = null) => AudioManager.PlaySfx(clip, at, soundVolume, 1f, range);

        protected void PlaySfx(AudioClip clip, Transform target, SoundRange range = null) => AudioManager.PlaySfx(clip, target, soundVolume, 1f, range);

        /// <summary>Plays the end effects and removes this object. For an end that hit no kart.</summary>
        protected void Despawn(GameObject vfx, Vector3 at, AudioClip sound, SoundRange range = null)
        {
            PowerupFx.Spawn(vfx, at, sound, soundVolume, range);
            Remove();
        }

        /// <summary>Plays the end effects and removes this object. For a shot or hazard that hit a kart.</summary>
        protected void DespawnOnHit(GameObject vfx, Vector3 at, AudioClip sound, SoundRange range = null)
        {
            PowerupFx.Spawn(vfx, at, sound, soundVolume, range);
            Vanish();
        }

        /// <summary>
        /// Deactivates this object at once and destroys it. Its particles and see-through parts still fade out.
        /// Use <see cref="Vanish"/> after hitting a kart.
        /// </summary>
        protected void Remove()
        {
            Effects.FadeOut.LeaveRemains(gameObject);
            RemoveNow();
        }

        /// <summary>Removes this object after it hit a kart. Only its particles and looping sounds fade out.</summary>
        protected void Vanish()
        {
            Effects.FadeOut.LeaveRemains(gameObject, Effects.FadeOut.RemainsSeconds, false);
            RemoveNow();
        }

        void RemoveNow()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        internal virtual void SettleRemote(Vector3 position)
        {
            correction = Vector3.zero;
            transform.position = position;
            if (interpolation != null) interpolation.Snap();
        }

        /// <summary>Removes the object without effects or remains, for a use the server rejected.</summary>
        internal void Discard() => RemoveNow();

        /// <summary>Called when another client confirmed a hit by this part. Must not apply anything to the victim.</summary>
        protected internal virtual void OnNetHit(Kart victim) { }

        /// <summary>Distance in metres from <see cref="NetHitPosition"/> within which this part hits a kart. 0 when a hit never ends it.</summary>
        protected internal virtual float NetHitReach => 0f;

        internal Vector3 NetHitPosition => SimulatedPosition;

        /// <summary>Metres from the owner's origin to the edge of its chassis along a unit vector. 0 without a chassis.</summary>
        protected float OwnerChassisReach(Vector3 direction)
        {
            var chassis = Owner != null && Owner.Physics != null ? Owner.Physics.Chassis : null;
            if (chassis == null) return 0f;
            var t = chassis.transform;
            var s = t.lossyScale;
            var half = new Vector3(chassis.size.x * Mathf.Abs(s.x), chassis.size.y * Mathf.Abs(s.y), chassis.size.z * Mathf.Abs(s.z)) * 0.5f;
            return Vector3.Dot(t.TransformPoint(chassis.center) - Owner.transform.position, direction)
                   + half.x * Mathf.Abs(Vector3.Dot(t.right, direction))
                   + half.y * Mathf.Abs(Vector3.Dot(t.up, direction))
                   + half.z * Mathf.Abs(Vector3.Dot(t.forward, direction));
        }

        protected static void SetEnabled(Behaviour[] behaviours, bool on)
        {
            if (behaviours == null) return;
            foreach (var b in behaviours)
                if (b != null) b.enabled = on;
        }
    }
}
