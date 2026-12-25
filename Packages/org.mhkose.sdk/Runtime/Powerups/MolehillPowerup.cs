using System.Collections.Generic;
using MHK.Audio;
using MHK.Karts;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Lets the kart dig in, tunnel under the track and pop up again, throwing karts above it aside. Add a
    /// <see cref="MolehillMound"/> to show the earth it pushes up.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("MHK/Powerups/Molehill Powerup")]
    public partial class MolehillPowerup : PowerupBehaviour
    {
        enum Phase { Waiting, Digging, Surfacing, Done }

        const float MaxRideHeight = 1.5f;
        const float RotationSharpness = 25f;
        const float LaunchGrace = 0.1f;
        const float SurfaceLift = 0.05f;
        const float FinishedLinger = 1.5f;
        const float SpringBack = 1.6f;
        const float MinTime = 0.01f;
        const float LaunchBelow = 0.5f;
        const float CentreDistance = 0.05f;
        const float MinSideDistance = 0.3f;
        const float UpLossBeside = 0.45f;
        const float TumbleRoll = 3f;
        const float SideBurstShare = 0.5f;
        const float RemoteSurfaceGrace = 0.5f;

        [AutoStaticsCleanup] static readonly List<MolehillPowerup> digging = new();

        [Header("Dig")]
        [Tooltip("Distance in metres the kart travels underground.")]
        public float digDistance = 56f;
        [Tooltip("Speed underground in m/s at normal kart speed.")]
        [SerializeField] float digSpeed = 30f;
        [Tooltip("Lowest speed underground as a multiple of the kart's speed when it dug in.")]
        [SerializeField] float entrySpeedFactor = 1.2f;
        [Tooltip("Seconds the kart takes to reach its speed underground.")]
        [SerializeField] float accelerationTime = 0.3f;
        [Tooltip("How fast the kart turns underground at full steering, in degrees per second.")]
        [SerializeField] float turnRate = 80f;
        [Tooltip("Seconds the steering takes to go from straight to full.")]
        [SerializeField] float turnResponse = 0.15f;
        [Tooltip("Seconds a kart in the air has to touch the ground. After that the item is lost.")]
        [SerializeField] float waitForGround = 1f;
        [Tooltip("Status effect the kart has while it is underground.")]
        [SerializeField] StatusEffectDefinition tunnelEffect;

        [Header("Ground checks")]
        [Tooltip("Layers the kart can dig through. Walls on these layers stop the dig.")]
        [SerializeField] LayerMask groundMask = ~0;
        [Tooltip("Distance in metres between two checks of the ground ahead.")]
        [SerializeField] float probeStep = 0.5f;
        [Tooltip("Height in metres the ground may rise or fall per metre travelled.")]
        [SerializeField] float maxClimb = 0.9f;
        [Tooltip("Extra height in metres allowed between two checks, for bumps and small steps.")]
        [SerializeField] float stepTolerance = 0.3f;
        [Tooltip("Steepest ground in degrees that the kart can dig through.")]
        [SerializeField] float maxSlope = 40f;
        [Tooltip("Height in metres above the ground at which a wall ends the dig.")]
        [SerializeField] float wallCheckHeight = 0.6f;
        [Tooltip("Distance in metres before an obstacle at which the kart comes up.")]
        [SerializeField] float surfaceClearance = 2f;

        [Header("Sinking and surfacing")]
        [Tooltip("Depth in metres to which the kart's model sinks.")]
        [SerializeField] float sinkDepth = 1.8f;
        [Tooltip("Seconds the kart takes to sink in.")]
        [SerializeField] float sinkTime = 0.35f;
        [Tooltip("Seconds the kart takes to rise out of the ground.")]
        [SerializeField] float popTime = 0.3f;
        [Tooltip("Upward speed in m/s when the kart pops out.")]
        [SerializeField] float popHop = 4f;
        [Tooltip("Forward speed when the kart pops out, as a share of its normal top speed.")]
        [SerializeField, Min(0f)] float exitSpeedShare = 1f;

        [Header("Karts it passes under")]
        [Tooltip("Status effect given to karts that are thrown aside. A kart that refuses it is not thrown.")]
        [SerializeField] StatusEffectDefinition hitEffect;
        [Tooltip("Horizontal distance in metres from the digging kart at which other karts are thrown.")]
        [SerializeField] float hitRadius = 1.9f;
        [Tooltip("Largest height in metres above the ground at which karts are thrown.")]
        [SerializeField] float hitHeight = 2f;
        [Tooltip("Upward speed in m/s of a kart right above the digging kart.")]
        [SerializeField] float launchUp = 7.5f;
        [Tooltip("Sideways speed in m/s of a kart beside the digging kart.")]
        [SerializeField] float launchSide = 7f;
        [Tooltip("Extra speed in m/s in the direction of the dig.")]
        [SerializeField] float launchForward = 2f;
        [Tooltip("Played at each kart that is thrown.")]
        [SerializeField] AudioClip hitSound;

        [Header("Presentation")]
        [Tooltip("Child with the Molehill Mound that shows the earth above the kart.")]
        [SerializeField] MolehillMound mound;
        [Tooltip("Number of possible paths checked to find the ground that the mound's texture must show.")]
        [SerializeField, Min(1)] int captureRays = 7;
        [Tooltip("Particles for the dust thrown up while digging. They take the dust colour of the ground.")]
        [SerializeField] ParticleSystem dirtSpray;
        [Tooltip("Particles for the dust thrown up when the kart digs in or pops out.")]
        [SerializeField] ParticleSystem dirtBurst;
        [Tooltip("Mesh particles for clods of earth. They use the material of the mound.")]
        [SerializeField] ParticleSystem clods;
        [Tooltip("Number of dust particles in a burst.")]
        [SerializeField] int burstCount = 45;
        [Tooltip("Number of clods in a burst.")]
        [SerializeField] int clodBurstCount = 16;
        [Tooltip("Number of clods thrown up per metre dug.")]
        [SerializeField] float clodsPerMetre = 0.8f;
        [Tooltip("Dust colour on ground that has no Track Surface.")]
        [SerializeField] Color defaultDust = new(0.55f, 0.42f, 0.28f, 0.85f);

        [Header("Sounds")]
        [Tooltip("Played where the kart digs in.")]
        [SerializeField] AudioClip digSound;
        [Tooltip("Loop that follows the kart while it is underground.")]
        [SerializeField] LoopSound tunnelLoop = new();
        [Tooltip("Played where the kart pops out.")]
        [SerializeField] AudioClip popSound;

        Phase phase = Phase.Waiting;
        float phaseTime;
        float travelled, speed, entrySpeed, rideHeight, yawRate;
        bool hidden;
        float visualOffset, appliedOffset;
        Transform visualRoot;
        MoleTunnel tunnel;
        MolehillDirtFx dirt;
        readonly List<Renderer> hiddenRenderers = new();
        readonly HashSet<Kart> launched = new();
        Effects.EffectLoopSound loop;

        bool Underground => phase == Phase.Digging || phase == Phase.Surfacing;

        /// <summary>The dig the kart is steering right now, or null. Only finds karts that this client moves.</summary>
        internal static MolehillPowerup DigOf(Kart kart)
        {
            for (var i = 0; i < digging.Count; i++)
                if (digging[i].Owner == kart) return digging[i];
            return null;
        }

        internal Vector3 Heading => tunnel.Heading;
        /// <summary>Point on the ground above the digging kart.</summary>
        internal Vector3 Head => tunnel.Ground;
        internal float Speed => speed;
        internal float Remaining => Mathf.Max(0f, digDistance - travelled);
        /// <summary>Degrees per second at full steering.</summary>
        internal float TurnRate => turnRate;
        /// <summary>Current turn rate as a share of <see cref="TurnRate"/>. Positive is right.</summary>
        internal float SteerShare => turnRate > 0f ? yawRate / turnRate : 0f;
        /// <summary>How far <see cref="SteerShare"/> can move in the given time.</summary>
        internal float SteerShareStep(float seconds) => seconds / Mathf.Max(MinTime, turnResponse);

        internal float UndergroundSpeed(float entrySpeed, float speedScale) => Mathf.Max(entrySpeed * entrySpeedFactor, digSpeed * speedScale);

        protected override void OnLaunch()
        {
            if (Owner == null) { Destroy(gameObject); return; }
            tunnel = new MoleTunnel(new MoleTunnel.Settings
            {
                groundMask = groundMask, probeStep = probeStep, maxClimb = maxClimb, stepTolerance = stepTolerance,
                maxSlope = maxSlope, wallCheckHeight = wallCheckHeight,
            });
            dirt = new MolehillDirtFx(dirtSpray, dirtBurst, clods, mound, burstCount, clodBurstCount, clodsPerMetre, defaultDust, groundMask);
            Owner.Respawned += OnOwnerRespawned;
            dirt.Spray(false);
        }

        void OnDestroy()
        {
            if (Owner != null) Owner.Respawned -= OnOwnerRespawned;
            if (Underground) RestoreOwner();
        }

        void OnOwnerRespawned(Kart k)
        {
            if (!Underground) return;
            RestoreOwner();
            EndDig();
        }

        protected internal override bool FastForwards => false;

        protected override void Step(float dt)
        {
            if (Owner == null) { if (phase != Phase.Done) EndDig(); return; }
            phaseTime += dt;
            switch (phase)
            {
                case Phase.Waiting:
                    if (Owner.Physics.IsGrounded && TryBeginDig()) break;
                    if (phaseTime > waitForGround) Remove();
                    break;
                case Phase.Digging:
                    Dig(dt);
                    break;
                case Phase.Surfacing:
                    LaunchKartsAtHead();
                    if (phaseTime >= popTime) EndDig();
                    break;
                case Phase.Done:
                    if (mound == null || mound.Finished) Destroy(gameObject, FinishedLinger);
                    break;
            }
        }

        void LateUpdate()
        {
            if (visualRoot == null) return;
            visualOffset = phase switch
            {
                Phase.Digging => SinkOffset(),
                Phase.Surfacing => -sinkDepth * (1f - EaseOutBack(Mathf.Clamp01(phaseTime / Mathf.Max(MinTime, popTime)))),
                _ => 0f,
            };
            ApplyVisualOffset();
        }

        float SinkOffset()
        {
            var t = Mathf.Clamp01(phaseTime / Mathf.Max(MinTime, sinkTime));
            if (t >= 1f && !hidden) Hide(true);
            return -sinkDepth * t * t;
        }

        static float EaseOutBack(float t)
        {
            var u = t - 1f;
            return 1f + (SpringBack + 1f) * u * u * u + SpringBack * u * u;
        }

        void ApplyVisualOffset()
        {
            if (visualRoot == null) return;
            visualRoot.localPosition += Vector3.up * (visualOffset - appliedOffset);
            appliedOffset = visualOffset;
        }

        bool TryBeginDig()
        {
            var kt = Owner.transform;
            if (!tunnel.TryBegin(kt, out var hit)) return false;
            yawRate = 0f;
            rideHeight = Mathf.Clamp(Vector3.Dot(kt.position - hit.point, hit.normal), 0f, MaxRideHeight);
            entrySpeed = Mathf.Max(0f, Owner.Physics.ForwardSpeed);
            speed = entrySpeed;
            travelled = 0f;
            Suspend();
            if (mound != null) mound.Begin(tunnel.Ground, tunnel.Normal, tunnel.Forward, CaptureArea(), tunnel.Heading);
            dirt.Burst(tunnel.Ground, tunnel.Normal, tunnel.Forward);
            PlaySfx(digSound, tunnel.Ground);
            loop = Effects.EffectLoopSound.Play(Owner.gameObject, tunnelLoop);
            dirt.Spray(true);
            phase = Phase.Digging;
            phaseTime = 0f;
            return true;
        }

        void Suspend()
        {
            if (MovesHere(Owner))
            {
                Owner.Physics.Suspended = true;
                Owner.Physics.Body.detectCollisions = false;
                digging.Add(this);
            }
            if (tunnelEffect != null) Owner.Effects.Apply(tunnelEffect, Owner, -1f, Usage);
            visualRoot = Owner.Visual != null ? Owner.Visual.transform : null;
        }

        float TargetSpeed() => UndergroundSpeed(entrySpeed, SpeedScale);

        float SteerInput()
        {
            if (!Owner.ControlsEnabled || Owner.Effects.ControlsLocked) return 0f;
            var s = Mathf.Clamp(Owner.CurrentInput.steer, -1f, 1f);
            return Owner.Effects.SteeringInverted ? -s : s;
        }

        List<Vector3> CaptureArea() =>
            tunnel.CaptureArea(digDistance - travelled + surfaceClearance, mound != null ? mound.CaptureReach : digDistance,
                turnRate, TargetSpeed(), Mathf.Max(1, captureRays));

        void Dig(float dt)
        {
            if (!MovesHere(Owner))
            {
                FollowRemoteOwner(dt);
                return;
            }
            var target = TargetSpeed();
            var accel = Mathf.Max(MinTime, target - entrySpeed) / Mathf.Max(MinTime, accelerationTime);
            speed = Mathf.MoveTowards(speed, target, accel * dt);
            yawRate = Mathf.MoveTowards(yawRate, SteerInput() * turnRate, turnRate / Mathf.Max(MinTime, turnResponse) * dt);
            tunnel.Turn(yawRate * dt);

            var advance = Mathf.Min(speed * dt, Mathf.Max(0f, digDistance - travelled));
            var reach = advance + surfaceClearance;
            var clear = tunnel.Probe(reach);
            var move = clear >= reach - 1e-4f ? advance : Mathf.Clamp(clear - surfaceClearance, 0f, advance);
            var pose = tunnel.Advance(move);
            travelled += move;
            var sweep = new ItemSweep(tunnel.Ground, pose.position);
            if (sweep.Gate != null)
            {
                do
                {
                    var gate = sweep.Gate;
                    gate.Transport(Owner);
                    pose.rotation = gate.PortalRotation * pose.rotation;
                    sweep.Next();
                } while (sweep.Gate != null);
                pose.position = sweep.To;
                RestartTunnel(pose);
            }
            else tunnel.SetHead(pose);
            DriveBodyTo(pose, dt);

            if (mound != null)
            {
                if (mound.NeedsCapture(tunnel.Ground)) mound.Capture(CaptureArea(), tunnel.Heading);
                mound.MoveHead(tunnel.Ground, tunnel.Normal, tunnel.Forward);
            }
            dirt.Dig(tunnel.Ground, tunnel.Normal, tunnel.Forward, speed, dt);
            if (phaseTime > LaunchGrace) LaunchKartsAtHead();

            var ended = travelled >= digDistance - 1e-3f || move < advance - 1e-4f;
            if (ended && phaseTime >= sinkTime) Surface(pose);
        }

        void RestartTunnel(Pose pose)
        {
            tunnel.Restart(pose);
            if (mound != null) mound.Begin(tunnel.Ground, tunnel.Normal, tunnel.Forward, CaptureArea(), tunnel.Heading);
            ClearTrails();
        }

        void FollowRemoteOwner(float dt)
        {
            var kt = Owner.transform;
            var pose = new Pose(kt.position - kt.up * rideHeight, kt.rotation);
            var local = pose.position;
            var gate = ItemSweep.Unfold(tunnel.Ground, ref local);
            var moved = local - tunnel.Ground;
            moved.y = 0f;
            travelled += moved.magnitude;
            if (gate != null) RestartTunnel(pose);
            else tunnel.SetHead(pose);
            if (mound != null)
            {
                if (mound.NeedsCapture(tunnel.Ground)) mound.Capture(CaptureArea(), tunnel.Heading);
                mound.MoveHead(tunnel.Ground, tunnel.Normal, tunnel.Forward);
            }
            dirt.Dig(tunnel.Ground, tunnel.Normal, tunnel.Forward, Mathf.Max(0f, Owner.Physics.ForwardSpeed), dt);
            if (phaseTime > LaunchGrace) LaunchKartsAtHead();
            var surfaced = tunnelEffect != null && phaseTime > RemoteSurfaceGrace && !Owner.Effects.Has(tunnelEffect);
            if ((travelled >= digDistance - 1e-3f || surfaced) && phaseTime >= sinkTime) Surface(pose);
        }

        void DriveBodyTo(Pose pose, float dt)
        {
            var body = Owner.Physics.Body;
            var targetPos = tunnel.Ground + tunnel.Normal * rideHeight;
            body.linearVelocity = (targetPos - body.position) / dt;
            body.angularVelocity = Vector3.zero;
            body.MoveRotation(Quaternion.Slerp(body.rotation, pose.rotation, Core.Smoothing.Factor(RotationSharpness, dt)));
        }

        void Surface(Pose head)
        {
            var pose = tunnel.SurfacePose(head, Owner.Physics.Chassis, rideHeight);
            if (MovesHere(Owner)) PlaceOwnerAt(pose);
            RestoreOwner();
            tunnel.SetHead(pose);
            if (mound != null)
            {
                mound.MoveHead(tunnel.Ground, tunnel.Normal, tunnel.Forward);
                mound.Release();
            }
            dirt.Burst(tunnel.Ground, tunnel.Normal, tunnel.Forward);
            PlaySfx(popSound, tunnel.Ground);
            dirt.Spray(false);
            phase = Phase.Surfacing;
            phaseTime = 0f;
            LaunchKartsAtHead();
        }

        void PlaceOwnerAt(Pose pose)
        {
            var body = Owner.Physics.Body;
            var up = pose.rotation * Vector3.up;
            var pos = pose.position + up * (rideHeight + SurfaceLift);
            body.position = pos;
            body.rotation = pose.rotation;
            Owner.transform.SetPositionAndRotation(pos, pose.rotation);
            body.linearVelocity = pose.rotation * Vector3.forward * (Owner.NormalTopSpeed * exitSpeedShare) + up * popHop;
            body.angularVelocity = Vector3.zero;
        }

        void RestoreOwner()
        {
            digging.Remove(this);
            Effects.EffectLoopSound.Stop(ref loop);
            if (Owner == null) return;
            if (MovesHere(Owner))
            {
                Owner.Physics.Suspended = false;
                Owner.Physics.Body.detectCollisions = true;
            }
            if (tunnelEffect != null) Owner.Effects.Remove(tunnelEffect);
            Hide(false);
        }

        void EndDig()
        {
            digging.Remove(this);
            if (phase == Phase.Digging && mound != null) mound.Release();
            phase = Phase.Done;
            phaseTime = 0f;
            visualOffset = 0f;
            ApplyVisualOffset();
            dirt?.Spray(false);
        }

        void Hide(bool hide)
        {
            if (hide == hidden) return;
            hidden = hide;
            if (!hide)
            {
                foreach (var r in hiddenRenderers)
                    if (r != null) r.enabled = true;
                hiddenRenderers.Clear();
                return;
            }
            hiddenRenderers.Clear();
            if (visualRoot == null) return;
            visualRoot.GetComponentsInChildren(hiddenRenderers);
            hiddenRenderers.RemoveAll(r => !r.enabled);
            foreach (var r in hiddenRenderers) r.enabled = false;
        }

        void LaunchKartsAtHead()
        {
            var karts = Kart.All;
            var ground = tunnel.Ground;
            var normal = tunnel.Normal;
            var right = Vector3.Cross(normal, tunnel.Forward).normalized;
            for (var i = karts.Count - 1; i >= 0; i--)
            {
                var k = karts[i];
                if (k == Owner || !IsTangible(k) || launched.Contains(k)) continue;
                var d = k.transform.position - ground;
                var h = Vector3.Dot(d, normal);
                if (h < -LaunchBelow || h > hitHeight) continue;
                var flat = d - normal * h;
                var dist = flat.magnitude;
                if (dist > hitRadius) continue;
                launched.Add(k);
                if (hitEffect != null && !KartReactions.Apply(k, hitEffect, Owner, -1f, Usage)) continue;
                Launch(k, flat, dist, right);
            }
        }

        void Launch(Kart k, Vector3 flat, float dist, Vector3 right)
        {
            var normal = tunnel.Normal;
            var forward = tunnel.Forward;
            var side = Vector3.Dot(flat, right);
            var sideways = dist > CentreDistance ? Mathf.Clamp01(Mathf.Abs(side) / Mathf.Max(MinSideDistance, dist)) * Mathf.Clamp01(dist / (hitRadius * 0.5f)) : 0f;
            var sign = side >= 0f ? 1f : -1f;
            var v = normal * (launchUp * (1f - UpLossBeside * sideways)) + right * (sign * launchSide * sideways) + forward * launchForward;
            if (MovesHere(k))
            {
                var rb = k.Physics.Body;
                rb.linearVelocity = new Vector3(rb.linearVelocity.x, Mathf.Max(0f, rb.linearVelocity.y), rb.linearVelocity.z) + v;
                rb.angularVelocity += forward * (-sign * TumbleRoll * sideways);
            }
            PlaySfx(hitSound, k.transform);
            dirt.Burst(tunnel.Ground, normal, forward, SideBurstShare);
        }
    }
}
