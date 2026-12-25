using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>
    /// Root component of a kart. It passes the driver's input to the physics and handles health, respawns and
    /// elimination.
    /// </summary>
    [RequireComponent(typeof(KartPhysics), typeof(KartEffects), typeof(PowerupInventory))]
    [RequireComponent(typeof(RacerProgress))]
    public partial class Kart : MonoBehaviour, IKartView
    {
        const int MaxRespawnSpotTries = 10;
        const float RespawnCooldownSeconds = 1f;

        public KartPhysics Physics { get; private set; }
        public KartEffects Effects { get; private set; }
        public PowerupInventory Inventory { get; private set; }
        public RacerProgress Progress { get; private set; }
        public KartVisual Visual { get; private set; }

        public CharacterDefinition Character { get; private set; }
        public KartDefinition KartDef { get; private set; }
        public RacerSetup Setup { get; private set; }
        public int RacerIndex { get; private set; }
        public bool IsHuman => Setup != null && Setup.isHuman;
        public string DisplayName => Setup != null && !string.IsNullOrEmpty(Setup.displayName) ? Setup.displayName : Character != null ? Character.DisplayName : name;

        public IKartDriver Driver { get; set; }
        /// <summary>When false the kart ignores its driver.</summary>
        public bool ControlsEnabled { get; set; }
        /// <summary>
        /// True for a kart that another client simulates in an online race. It only follows the received state.
        /// </summary>
        public bool IsRemote { get; private set; }
        public KartInput CurrentInput => input;
        /// <summary>Input the physics used in the last tick, after effects and the countdown have changed it.</summary>
        public KartInput EffectiveInput { get; private set; }
        public bool Headlights { get; private set; }

        /// <summary>Forward speed as a share of the normal top speed. Above 1 while boosted or downhill.</summary>
        public float SpeedFraction => Physics != null ? Physics.ForwardSpeed / NormalTopSpeed : 0f;

        /// <summary>Top speed in metres per second at full throttle on a flat road without effects.</summary>
        public float NormalTopSpeed
        {
            get
            {
                if (Physics == null) return 1f;
                var profile = Physics.Profile;
                var config = GameRoot.Instance != null ? GameRoot.Instance.Config : null;
                var torque = config != null ? config.driveTorqueScale : 1f;
                if (profile != topSpeedProfile || Physics.ClassFactor != topSpeedClass || Physics.SpeedScale != topSpeedScale || torque != topSpeedTorque)
                {
                    topSpeedProfile = profile;
                    topSpeedClass = Physics.ClassFactor;
                    topSpeedScale = Physics.SpeedScale;
                    topSpeedTorque = torque;
                    normalTopSpeed = Mathf.Max(1f, KartPhysics.FlatTopSpeed(profile, topSpeedClass, topSpeedScale, torque));
                }
                return normalTopSpeed;
            }
        }
        KartPhysicsProfile topSpeedProfile;
        float topSpeedClass, topSpeedScale, topSpeedTorque, normalTopSpeed = 1f;

        /// <summary>Extra horizontal field of view in degrees from boosts. It grows with speed.</summary>
        public float CameraFovBoost
        {
            get
            {
                if (Effects == null || Physics == null) return 0f;
                var degrees = 0f;
                var active = Effects.Active;
                for (var i = 0; i < active.Count; i++) degrees = Mathf.Max(degrees, active[i].Definition.cameraFovBoost);
                return degrees <= 0f ? 0f : degrees * Mathf.Clamp01(SpeedFraction);
            }
        }

        bool IKartView.RaceOver => !IsGhost && (Progress.Finished || Eliminated);
        float IKartView.SteerAngle => Physics.SteerAngle;
        float IKartView.SteerCommand01 => Physics.SteerCommand01;
        float IKartView.ForwardSpeed => Physics.ForwardSpeed;
        float IKartView.ForwardSpeedOriginal => Physics.ForwardSpeedOriginal;
        bool IKartView.JustLanded => Physics.JustLanded;
        int IKartView.GroundContacts => Physics.ContactCount;
        float IKartView.SpinAngle => Effects.RenderSpinAngle;
        float IKartView.ScaleMultiplier => Effects.ScaleMultiplier;
        float IKartView.VerticalScale => Effects.VerticalScale;
        float IKartView.Opacity => (IsGhost ? Mathf.Min(Effects.Opacity, GameRoot.Instance.Config.ghostKartOpacity) : Effects.Opacity) * LeaveFade;
        /// <summary>Set to 0 to fade out a kart that leaves the track.</summary>
        internal float LeaveFade { get; set; } = 1f;
        bool IKartView.Burned => Effects.Burned;
        Color IKartView.ModelTint => Effects.ModelTint;
        bool IKartView.Hidden => Effects.Hidden;
        bool IKartView.WheelsHidden => Effects.WheelsHidden;
        BodyBob IKartView.BodyBob => Effects.BodyBob;
        Vector3 IKartView.QuakeOffset => KartQuake.CameraOffset(this);
        bool IKartView.IsEffectAttachment(Transform t) => Effects.IsEffectAttachment(t);

        public event Action<Kart> Respawned;
        public event Action<Kart, Collision> Collided;

        /// <summary>Karts are only knocked out at 0 in battles.</summary>
        public int Health { get; private set; }
        /// <summary>Knocked out of a battle or Last Man Standing. The kart stays parked unless it drives on as a ghost.</summary>
        public bool Eliminated { get; private set; }

        /// <summary>
        /// Lets an eliminated kart drive on. It is see-through, passes through other karts and cannot be hit, and its
        /// own hits cost no health. The rules still count it as out.
        /// </summary>
        public bool IsGhost
        {
            get => isGhost;
            set
            {
                if (value == isGhost) return;
                isGhost = value;
                if (!value)
                {
                    if (Eliminated) ControlsEnabled = false;
                    return;
                }
                ControlsEnabled = true;
                LeaveFade = 1f;
                if (Visual != null) Visual.ReleaseWin();
            }
        }
        bool isGhost;

        [AutoStaticsCleanup] static readonly List<Kart> all = new();
        public static IReadOnlyList<Kart> All => all;

        KartInput input;
        bool respawnRequested;
        float respawnCooldown;
        /// <summary>Has to cover every powerup use that can still hit, including hazards lying on the track.</summary>
        const int DamagedUsageMemory = 32;
        readonly int[] damagedUsages = new int[DamagedUsageMemory];
        int nextDamagedUsage;

        void Awake()
        {
            Physics = GetComponent<KartPhysics>();
            Effects = GetComponent<KartEffects>();
            Inventory = GetComponent<PowerupInventory>();
            Progress = GetComponent<RacerProgress>();
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>Null when the collider does not belong to a kart.</summary>
        public static Kart FromCollider(Collider c)
        {
            if (c == null) return null;
            var body = c.attachedRigidbody;
            if (body != null && body.TryGetComponent(out Kart kart)) return kart;
            return c.GetComponentInParent<Kart>();
        }

        public KartSlipstream Slipstream { get; } = new();

        /// <summary>Called once by the race after the kart is created.</summary>
        public void Initialize(int racerIndex, RacerSetup setup, CharacterDefinition character, KartDefinition kartDef, KartPhysicsProfile physicsProfile)
        {
            RacerIndex = racerIndex;
            Setup = setup;
            Character = character;
            KartDef = kartDef;
            name = $"Kart {racerIndex} ({(character != null ? character.DisplayName : null)})";
            Health = GameRoot.Instance.Config.maxHealth;
            Array.Clear(damagedUsages, 0, DamagedUsageMemory);
            nextDamagedUsage = 0;
            Physics.Profile = physicsProfile;
            SlipstreamField.Attach(RaceManager.Current);
            Visual = KartVisual.Build(this, character, kartDef);
        }

        void FixedUpdate()
        {
            if (IsRemote) return;
            if (Driver != null) Driver.UpdateInput(this, ref input);
            var effective = FilterInput(input);
            EffectiveInput = effective;
            Physics.Step(effective, Time.fixedDeltaTime);
            if (ControlsEnabled) Inventory.HandleInput(effective);
            CheckRespawnTriggers(effective);
        }

        /// <summary>
        /// The headlights key is read here, because the driver's input is also polled as a probe and would lose
        /// presses.
        /// </summary>
        void Update()
        {
            if (IsRemote || Driver is not Input.PlayerKartDriver player || !player.HeadlightsPressed()) return;
            var race = RaceManager.Current;
            if (race == null || !race.Paused) SetHeadlights(!Headlights);
        }

        public void SetHeadlights(bool on)
        {
            if (on == Headlights) return;
            Headlights = on;
            if (Visual != null) Visual.SetHeadlights(on);
        }

        /// <summary>Hands the kart over to another client. From then on it only follows the received state.</summary>
        internal void BecomeRemote()
        {
            IsRemote = true;
            Driver = null;
            Physics.Body.isKinematic = true;
            Physics.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Physics.Body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        /// <summary>Takes a remote kart over and simulates it here from its current pose.</summary>
        internal void BecomeLocal(IKartDriver driver, Vector3 velocity)
        {
            IsRemote = false;
            Driver = driver;
            var body = Physics.Body;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
        }

        internal void SetRemoteInput(in KartInput remote)
        {
            input = remote;
            EffectiveInput = remote;
        }

        /// <summary>Sets the health a remote racer's own client reports.</summary>
        public void SetRemoteHealth(int health)
        {
            if (IsRemote) RestoreHealth(health);
        }

        internal void RestoreHealth(int health)
        {
            if (!Eliminated) Health = Mathf.Clamp(health, 0, GameRoot.Instance.Config.maxHealth);
        }

        KartInput FilterInput(KartInput effective)
        {
            if (!ControlsEnabled || Effects.ControlsLocked)
            {
                effective.steer = 0;
                effective.throttle = 0;
                effective.brake = 0;
                effective.parked = !ControlsEnabled || Effects.Frozen;
                effective.fire = false;
            }
            if (Effects.SteeringInverted) effective.steer = -effective.steer;
            if (Effects.ThrottleBlocked) effective.throttle = 0f;
            if (Effects.ItemUseBlocked) effective.fire = false;
            if (Effects.ForceThrottle && ControlsEnabled)
            {
                effective.throttle = 1f;
                effective.brake = 0f;
            }
            return effective;
        }

        void CheckRespawnTriggers(in KartInput effective)
        {
            respawnCooldown -= Time.fixedDeltaTime;
            var track = TrackRuntime.Current;
            if (TrackRuntime.IsBelowKillHeight(transform.position)) respawnRequested = true;
            if (Physics.IsGrounded) ReactToSurface(Physics.Surface);
            if (track != null && Falling(track)) TouchDropGeometry();
            if (CollapsingBridge.IsDownAt(Physics.Body.position)) TouchDropGeometry();
            if (effective.respawn && RespawnAvailable) respawnRequested = true;
            if (Eliminated && !IsGhost) respawnRequested = false;
            if (respawnRequested && respawnCooldown <= 0f) RespawnBehind(GameRoot.Instance.Config.respawnBackDistance);
            respawnRequested = false;
        }

        void ReactToSurface(SurfaceKind kind)
        {
            if (kind == SurfaceKind.Deadly) respawnRequested = true;
            else if (kind == SurfaceKind.Drop) TouchDropGeometry();
        }

        public void RequestRespawn() => respawnRequested = true;

        /// <summary>False while a hit is running, right after a respawn and when the kart is not racing.</summary>
        public bool RespawnAvailable =>
            ControlsEnabled && (!Eliminated || IsGhost) && !Effects.HasRespawnPending && !Effects.HasHostileEffect && respawnCooldown <= 0f;

        /// <summary>
        /// Costs health only once per powerup use, however often that use hits. A usage of 0 always counts. Hits by
        /// ghost karts cost nothing.
        /// </summary>
        public void TakeDamage(int baseDamage, Kart attacker, int usage = 0)
        {
            if (Eliminated || baseDamage <= 0 || Progress.Finished || DamagedBy(usage)) return;
            if (attacker != null && attacker.IsGhost) return;
            var dealt = attacker != null ? attacker.Effects.DamageDealtMultiplier : 1f;
            var dmg = Mathf.FloorToInt(baseDamage * dealt * Effects.DamageTakenMultiplier);
            if (dmg <= 0) return;
            Health = Mathf.Clamp(Health - dmg, 0, GameRoot.Instance.Config.maxHealth);
            if (usage == 0) return;
            damagedUsages[nextDamagedUsage] = usage;
            nextDamagedUsage = (nextDamagedUsage + 1) % DamagedUsageMemory;
        }

        bool DamagedBy(int usage)
        {
            if (usage == 0) return false;
            for (var i = 0; i < DamagedUsageMemory; i++)
                if (damagedUsages[i] == usage) return true;
            return false;
        }

        public void Heal(int amount)
        {
            if (Eliminated || amount <= 0) return;
            Health = Mathf.Clamp(Health + amount, 0, GameRoot.Instance.Config.maxHealth);
        }

        /// <summary>Stops the kart where it is and plays its losing animation.</summary>
        public void Eliminate()
        {
            if (Eliminated) return;
            Eliminated = true;
            Health = 0;
            ControlsEnabled = false;
            Effects.ClearAll();
            Inventory.Clear();
            Celebrate(false);
        }

        /// <summary>Plays the win or lose animation and voice.</summary>
        public void Celebrate(bool won)
        {
            if (Visual != null) Visual.PlayWin(won);
            if (TryGetComponent<KartAudio>(out var audio)) audio.PlayWin(won);
        }

        /// <summary>Length in seconds of the longer clip of driver and kart model, 0 when neither has one.</summary>
        public float AnimationDuration(CharacterAnimRole role)
        {
            if (Visual != null) return Visual.ActionDuration(role);
            return Character != null && Character.TryResolve(role, out var b) ? b.Duration : 0f;
        }

        void TouchDropGeometry()
        {
            var drop = GameRoot.Instance.Config.dropEffect;
            if (drop == null) { respawnRequested = true; return; }
            if (!Effects.HasRespawnPending && !Effects.Apply(drop, this) && IsGhost) respawnRequested = true;
        }

        const float FallMinAirTime = 0.1f;

        bool Falling(TrackRuntime track)
        {
            if (track.fallDepth <= 0f || Physics.IsGrounded || Physics.AirTime < FallMinAirTime || Effects.HasRespawnPending)
                return false;
            return !GroundProbe.Any(transform.position, track.fallDepth, track.groundMask);
        }

        /// <summary>
        /// Puts the kart back on the racing line this many metres behind its last safe point, or further back when
        /// another kart is in the way. Buffs end and the held item stays.
        /// </summary>
        public void RespawnBehind(float backDistance)
        {
            if (!TrackRuntime.TryGetMainPath(out _)) return;
            var cfg = GameRoot.Instance.Config;
            var pose = RespawnPose(backDistance, cfg);
            Physics.Teleport(pose.position + Vector3.up * cfg.respawnDropHeight, pose.rotation);
            Progress.ResetProjection();
            Effects.ClearForRespawn();
            Effects.ProtectedUntilTick = RaceClock.Ticks + Mathf.CeilToInt(cfg.respawnProtectionSeconds / RaceClock.Step);
            respawnCooldown = RespawnCooldownSeconds;
            respawnRequested = false;
            Respawned?.Invoke(this);
        }

        Pose RespawnPose(float backDistance, GameConfig cfg)
        {
            if (Progress.RespawnOverride.HasValue) return Progress.RespawnOverride.Value;
            var d = Progress.BeforeGaps(Progress.LastSafeDistance - backDistance, cfg.gapRunUp);
            var pose = Progress.GetRespawnPose(d);
            for (var tries = 0; tries < MaxRespawnSpotTries && Occupied(pose.position); tries++)
                pose = Progress.GetRespawnPose(d -= cfg.respawnOccupiedStep);
            return pose;
        }

        bool Occupied(Vector3 spot)
        {
            if (IsGhost) return false;
            var r = GameRoot.Instance.Config.respawnClearRadius;
            for (var i = 0; i < all.Count; i++)
                if (all[i] != this && !all[i].IsGhost && (all[i].transform.position - spot).sqrMagnitude < r * r) return true;
            return false;
        }

        void OnCollisionEnter(Collision c)
        {
            var surface = TrackSurface.Of(c.collider);
            if (surface != null && !IsRemote) ReactToSurface(surface.kind);
            Collided?.Invoke(this, c);
        }
    }
}
