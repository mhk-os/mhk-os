using System;
using MHK.Modding;
using UnityEngine;
using Random = UnityEngine.Random;

namespace MHK.Karts
{
    /// <summary>
    /// Chooses what the driver does while driving, such as leaning into bends, idling, looking around and shouting.
    /// </summary>
    public sealed class KartDriverAnimation
    {
        const CharacterAnimRole NoRole = (CharacterAnimRole)(-1);
        const float TurnPoseOn = 0.12f, TurnPoseOff = 0.06f;
        const float TeleportYawRate = 1500f;
        const float DriveMinSpeed = 3f, ReverseMaxSpeed = -5f, AccelerateMaxSpeed = 5f, BrakeMinSpeed = 20f;
        const float PedalThreshold = 0.5f;
        const float LandingCooldownSeconds = 0.5f;
        const float IdleDelay = 4f, IdleExtraWaitMax = 6f;
        const float GlanceWaitMin = 1f, GlanceWaitRange = 2f;
        const float ShoutWaitMin = 2f, ShoutWaitRange = 2f;
        const float ShoutReachAlong = 2f, ShoutReachSide = 6f;
        const float DriveRateMin = 0.2f, DriveRateRange = 2f, DriveRatePerSpeed = 0.02f;
        const float DriveRateScale = 0.25f;

        enum TurnSide { Left = -1, None, Right }

        /// <summary>How driver and kart lean into bends.</summary>
        [Serializable]
        public class TurnPoseSettings
        {
            [Tooltip("How far driver and kart lean at full steering. 1 is the full animation.")]
            [Range(0f, 1f)] public float intensity = 0.7f;
            [Tooltip("How much the lean follows the turning of the kart. At 0 it follows only the steering and at 1 only the turning.")]
            [Range(0f, 1f)] public float followTurning = 0.5f;
            [Tooltip("Turning speed in degrees per second that gives the full lean.")]
            [Min(1f)] public float fullTurnRate = 100f;
            [Tooltip("Seconds to get about two thirds of the way into a lean.")]
            [Min(0.01f)] public float leanInSeconds = 0.15f;
            [Tooltip("Seconds to get about two thirds of the way back up.")]
            [Min(0.01f)] public float leanOutSeconds = 0.3f;
        }

        readonly KartVisual owner;
        readonly IKartView view;
        readonly Kart kart;
        readonly CharacterAnimator driver, kartModel;
        readonly KartAudio audio;
        readonly TurnPoseSettings poseSettings;

        CharacterAnimRole lastWant = CharacterAnimRole.Idle;
        TurnSide turnSide;
        float pose, lastYaw;
        bool yawTracked;
        float idleTimer, glanceTimer = 2f, shoutTimer = 3f;
        float landingCooldown, collisionCooldown;

        /// <summary>The kart is null for a replayed ghost.</summary>
        public KartDriverAnimation(KartVisual owner, IKartView view, Kart kart, CharacterAnimator driver, CharacterAnimator kartModel,
            TurnPoseSettings poseSettings)
        {
            this.owner = owner;
            this.view = view;
            this.kart = kart;
            this.driver = driver;
            this.kartModel = kartModel;
            this.poseSettings = poseSettings ?? new TurnPoseSettings();
            if (kart != null) audio = kart.GetComponent<KartAudio>();
        }

        /// <summary>The driver's animator, or the kart model's without a driver. Null when neither exists.</summary>
        public CharacterAnimator Lead => driver != null ? driver : kartModel;

        public bool CollisionCoolingDown => collisionCooldown > 0f;

        public void StartCollisionCooldown() => collisionCooldown = KartImpact.CooldownSeconds;

        /// <summary>
        /// Takes the steering shown this frame, from -1 to 1. Ghosts skip landings, glances and shouts because their
        /// recording has them.
        /// </summary>
        public void Update(float dt, float steerShown)
        {
            var lead = Lead;
            if (lead == null) return;
            UpdatePose(dt, steerShown);
            var input = view.CurrentInput;
            TriggerLanding(dt);
            var v = view.ForwardSpeedOriginal;
            var restart = false;
            var want = ChooseLocomotion(lead, input, v, dt, ref restart);
            if (want == NoRole) want = lastWant;
            lastWant = want;
            ApplyLocomotion(want, v, restart);
        }

        void TriggerLanding(float dt)
        {
            landingCooldown -= dt;
            collisionCooldown -= dt;
            if (kart == null || !view.JustLanded || landingCooldown > 0f) return;
            landingCooldown = LandingCooldownSeconds;
            owner.PlayAction(CharacterAnimRole.JumpLanding);
        }

        CharacterAnimRole ChooseLocomotion(CharacterAnimator lead, in KartInput input, float v, float dt, ref bool restart)
        {
            var want = NoRole;
            var finished = view.RaceOver;
            if (!view.ControlsEnabled && !finished)
            {
                if (view.IsHuman) return CharacterAnimRole.Start;
                IdleTimer(dt, ref want, ref restart);
                return want;
            }
            if (input.lookBack && !finished) return CharacterAnimRole.Backward;
            var playing = lead.LocomotionRole;
            want = DrivingRole(input, v);
            if (want == NoRole) IdleTimer(dt, ref want, ref restart);
            if (kart != null && !lead.ActionActive && want == playing) TryFidget(want, dt);
            return want;
        }

        CharacterAnimRole DrivingRole(in KartInput input, float v)
        {
            var want = NoRole;
            if (v > DriveMinSpeed) want = TurnRole(CharacterAnimRole.TurnLeft, CharacterAnimRole.TurnRight, CharacterAnimRole.Drive);
            if (v < ReverseMaxSpeed)
            {
                want = CharacterAnimRole.Backward;
                if (lastWant is CharacterAnimRole.Backward or CharacterAnimRole.BackwardTurnLeft or CharacterAnimRole.BackwardTurnRight)
                    want = TurnRole(CharacterAnimRole.BackwardTurnLeft, CharacterAnimRole.BackwardTurnRight, want);
            }
            if (v < AccelerateMaxSpeed && input.throttle > PedalThreshold) want = CharacterAnimRole.Accelerate;
            if (v > BrakeMinSpeed && input.brake > PedalThreshold) want = CharacterAnimRole.Brake;
            return want;
        }

        void TryFidget(CharacterAnimRole want, float dt)
        {
            if (want == CharacterAnimRole.Drive && (glanceTimer -= dt) <= 0f)
            {
                glanceTimer = GlanceWaitMin + GlanceWaitRange * Random.value;
                owner.PlayAction(Random.value < 0.5f ? CharacterAnimRole.LookLeft : CharacterAnimRole.LookRight);
            }
            else if ((want is CharacterAnimRole.Drive or CharacterAnimRole.TurnLeft or CharacterAnimRole.TurnRight)
                     && (shoutTimer -= dt) <= 0f && TryShout())
                shoutTimer = ShoutWaitMin + ShoutWaitRange * Random.value;
        }

        void ApplyLocomotion(CharacterAnimRole want, float v, bool restart)
        {
            var lean = poseSettings.intensity;
            var scrub = want is CharacterAnimRole.TurnLeft or CharacterAnimRole.BackwardTurnLeft ? Mathf.Max(0f, -pose) * lean
                : want is CharacterAnimRole.TurnRight or CharacterAnimRole.BackwardTurnRight ? Mathf.Max(0f, pose) * lean : 0f;
            var rate = DriveRateScale * (DriveRateMin + DriveRateRange * Mathf.Min(Mathf.Abs(v) * DriveRatePerSpeed, 1f));
            if (driver != null) driver.SetLocomotion(want, scrub, rate, restart);
            if (kartModel != null) kartModel.SetLocomotion(want, scrub, rate, restart);
        }

        CharacterAnimRole TurnRole(CharacterAnimRole left, CharacterAnimRole right, CharacterAnimRole straight)
        {
            var side = pose > 0f ? TurnSide.Right : TurnSide.Left;
            var size = Mathf.Abs(pose);
            if (turnSide != TurnSide.None && (side != turnSide || size < TurnPoseOff)) turnSide = TurnSide.None;
            if (turnSide == TurnSide.None && size > TurnPoseOn) turnSide = side;
            return turnSide == TurnSide.Right ? right : turnSide == TurnSide.Left ? left : straight;
        }

        void UpdatePose(float dt, float steer)
        {
            var f = view.transform.forward;
            var yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            var rate = yawTracked && dt > 0f ? Mathf.DeltaAngle(lastYaw, yaw) / dt : 0f;
            lastYaw = yaw;
            yawTracked = true;
            if (Mathf.Abs(rate) > TeleportYawRate) rate = 0f;
            var s = poseSettings;
            var turning = view.ForwardSpeed < 0f ? steer : Mathf.Clamp(rate / s.fullTurnRate, -1f, 1f);
            var target = Mathf.Lerp(steer, turning, s.followTurning);
            var leaningIn = Mathf.Abs(target) > Mathf.Abs(pose) && target * pose >= 0f;
            pose = Mathf.Lerp(pose, target, 1f - Mathf.Exp(-dt / (leaningIn ? s.leanInSeconds : s.leanOutSeconds)));
        }

        void IdleTimer(float dt, ref CharacterAnimRole want, ref bool restart)
        {
            idleTimer += dt;
            if (idleTimer <= IdleDelay) return;
            idleTimer = -IdleExtraWaitMax * Random.value;
            want = CharacterAnimRole.Idle;
            restart = lastWant == CharacterAnimRole.Idle;
        }

        bool TryShout()
        {
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var other = karts[i];
                if (other == kart || other.Eliminated) continue;
                var local = kart.transform.InverseTransformPoint(other.transform.position);
                if (Mathf.Abs(local.z) >= ShoutReachAlong || Mathf.Abs(local.x) > ShoutReachSide) continue;
                if (owner.PlayAction(local.x > 0f ? CharacterAnimRole.ShoutRight : CharacterAnimRole.ShoutLeft) && audio != null)
                    audio.Voice(CharacterVoice.Shout);
                return true;
            }
            return false;
        }
    }
}
