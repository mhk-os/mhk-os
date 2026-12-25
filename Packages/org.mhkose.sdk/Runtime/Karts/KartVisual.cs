using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Shows a kart and its driver, live or as a ghost.</summary>
    public class KartVisual : MonoBehaviour
    {
        const float SteerSmoothingSeconds = 0.15f;
        const float DropLevelRate = 5f;
        const float ScaleFollowRate = 8f;
        const float MinWheelRadius = 0.05f;
        const float FlattenTolerance = 0.01f;

        IKartView view;
        Kart kart;
        KartModel model;
        CharacterAnimator animator;
        CharacterAnimator kartAnimator;
        Renderer[] driverRenderers;
        readonly List<Renderer> visibleScratch = new();
        Quaternion[] frontRest, rearRest, pivotRest;
        KartSeeThrough seeThrough;
        KartWheelVisibility wheelVisibility;
        KartDriverAnimation driverAnimation;
        KartHeadlights headlights;
        readonly KartBodyBob bodyBob = new();
        Transform body;
        KartEngine engine;
        KartGlitch glitch;
        Effects.DizzyStars stars;
        int dazedEffects;
        float wheelRoll;
        float shownWheelAngleDeg, shownSteer;
        float dropTime;
        int animationPauses;

        /// <summary>Null without a kart model.</summary>
        public KartModel Model => model;
        /// <summary>Null without a driver.</summary>
        public CharacterAnimator DriverAnimator => animator;
        /// <summary>Null when the kart model has no animations.</summary>
        public CharacterAnimator KartAnimator => kartAnimator;

        /// <summary>
        /// Holds the kart model, driver and attached effects, and moves with the body bob. Gameplay reads mount
        /// points from this visual itself.
        /// </summary>
        public Transform Body => body;

        /// <summary>Raised with the role and whether the action is held.</summary>
        public event Action<CharacterAnimRole, bool> ActionPlayed;
        public event Action<CharacterAnimRole> ActionReleased;
        /// <summary>Raised when driver and kart cut to their rest pose after a respawn.</summary>
        public event Action PoseSnapped;

        public float ShownOpacity => seeThrough != null ? seeThrough.ShownOpacity : 1f;

        /// <summary>Top of the driver's head in the space of the body. Returns false without a visible driver.</summary>
        public bool TryGetDriverTop(out Vector3 localTop)
        {
            localTop = default;
            if (animator == null) return false;
            driverRenderers ??= animator.GetComponentsInChildren<Renderer>(true);
            var found = false;
            var bounds = default(Bounds);
            foreach (var r in driverRenderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (found) bounds.Encapsulate(r.bounds);
                else bounds = r.bounds;
                found = true;
            }
            if (found) localTop = body.InverseTransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
            return found;
        }

        public void SetRenderersVisible(bool visible)
        {
            GetComponentsInChildren(false, visibleScratch);
            foreach (var r in visibleScratch) r.enabled = visible;
            visibleScratch.Clear();
        }

        public void SetHeadlights(bool on) => headlights.SetOn(on);

        public static KartVisual Build(Kart kart, CharacterDefinition character, KartDefinition kartDef) =>
            Create(kart, kart, character, kartDef, kart.Setup?.cosmetics);

        /// <summary>Builds a ghost. It plays no actions by itself, they come from its recording.</summary>
        public static KartVisual BuildReplay(IKartView view, CharacterDefinition character, KartDefinition kartDef,
            IReadOnlyList<Cosmetics.CosmeticChoice> cosmetics) =>
            Create(view, null, character, kartDef, cosmetics);

        static KartVisual Create(IKartView view, Kart kart, CharacterDefinition character, KartDefinition kartDef,
            IReadOnlyList<Cosmetics.CosmeticChoice> cosmetics)
        {
            var existing = view.transform.Find("Visual");
            if (existing != null) Destroy(existing.gameObject);
            var root = new GameObject("Visual");
            root.transform.SetParent(view.transform, false);
            var visual = root.AddComponent<KartVisual>();
            visual.view = view;
            visual.kart = kart;
            visual.Assemble(character, kartDef, cosmetics);
            return visual;
        }

        /// <summary>
        /// Glitch and headlights measure the model, so they have to be created before anything else joins the body.
        /// </summary>
        void Assemble(CharacterDefinition character, KartDefinition kartDef, IReadOnlyList<Cosmetics.CosmeticChoice> cosmetics)
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            var session = GameRoot.Instance.Session;
            var rig = KartRigBuilder.Spawn(body, character, kartDef, session != null ? session.difficulty : Difficulty.Medium,
                cosmetics is { Count: > 0 } ? cosmetics : null);
            model = rig.model;
            animator = rig.driver;
            kartAnimator = rig.kart;
            engine = rig.engine;
            glitch = new KartGlitch(body, model, animator != null ? animator.transform : null);
            var profile = kartDef != null && kartDef.physics != null ? kartDef.physics : GameRoot.Instance.Config.defaultPhysics;
            headlights = KartHeadlights.Build(this, view, body, model, animator != null ? animator.transform : null, profile);
            if (kart != null && Validation.UnknownContentGuard.IsPlaceholder(kart.Setup)) AddUnknownMarker();

            seeThrough = new KartSeeThrough(transform, view, GetComponentsInChildren<Renderer>());
            wheelVisibility = new KartWheelVisibility(model);
            driverAnimation = new KartDriverAnimation(this, view, kart, animator, kartAnimator, GameRoot.Instance.Config.kartTurnPose);
            if (model != null)
            {
                frontRest = KartRigBuilder.Rests(model.frontWheels);
                rearRest = KartRigBuilder.Rests(model.rearWheels);
                pivotRest = KartRigBuilder.Rests(model.steeringPivots);
            }
            if (kart == null) return;
            headlights.SetOn(kart.Headlights);
            kart.Effects.Started += OnEffectApplied;
            kart.Effects.Ended += OnEffectEnded;
            kart.Respawned += OnRespawned;
            kart.Collided += OnCollided;
        }

        void AddUnknownMarker()
        {
            var prefab = GameRoot.Instance.Config.unknownContentMarker;
            if (prefab != null) Instantiate(prefab, body, false).name = "Unknown content";
        }

        internal bool PlayAction(CharacterAnimRole role, bool hold = false)
        {
            var a = animator != null && animator.PlayAction(role, hold);
            var b = kartAnimator != null && kartAnimator.PlayAction(role, hold);
            ActionPlayed?.Invoke(role, hold);
            return a || b;
        }

        void Release(CharacterAnimRole role)
        {
            if (animator != null) animator.ReleaseAction(role);
            if (kartAnimator != null) kartAnimator.ReleaseAction(role);
            ActionReleased?.Invoke(role);
        }

        void SnapPose()
        {
            if (animator != null) animator.Snap();
            if (kartAnimator != null) kartAnimator.Snap();
            dropTime = 0f;
            bodyBob.Reset();
            PoseSnapped?.Invoke();
        }

        public void PlayRecordedAction(CharacterAnimRole role, bool hold) => PlayAction(role, hold);

        public void ReleaseRecordedAction(CharacterAnimRole role) => Release(role);

        public void SnapRecordedPose() => SnapPose();

        /// <summary>Length in seconds of the longer clip of driver and kart model, 0 when neither has one.</summary>
        public float ActionDuration(CharacterAnimRole role) =>
            Mathf.Max(animator != null ? animator.ActionDuration(role) : 0f, kartAnimator != null ? kartAnimator.ActionDuration(role) : 0f);

        /// <summary>Holds the pose until it is released.</summary>
        public void PlayWin(bool won) => PlayAction(won ? CharacterAnimRole.Win : CharacterAnimRole.Lose, true);

        public void ReleaseWin()
        {
            Release(CharacterAnimRole.Win);
            Release(CharacterAnimRole.Lose);
        }

        /// <summary>Pauses are counted, so each effect has to end its own.</summary>
        internal void SetAnimationPaused(bool paused)
        {
            var wasPaused = animationPauses > 0;
            animationPauses += paused ? 1 : -1;
            var isPaused = animationPauses > 0;
            if (wasPaused == isPaused) return;
            if (animator != null) animator.SetPaused(isPaused);
            if (kartAnimator != null) kartAnimator.SetPaused(isPaused);
        }

        /// <summary>Freezes the animations of a ghost too far away to watch. Wheels and opacity keep updating.</summary>
        public void SetAnimated(bool animated)
        {
            if (animator != null) animator.SetDormant(!animated);
            if (kartAnimator != null) kartAnimator.SetDormant(!animated);
        }

        void OnDestroy()
        {
            if (seeThrough != null) seeThrough.ReleaseFadedMaterials();
            if (kart == null) return;
            kart.Effects.Started -= OnEffectApplied;
            kart.Effects.Ended -= OnEffectEnded;
            kart.Respawned -= OnRespawned;
            kart.Collided -= OnCollided;
        }

        void OnEffectApplied(StatusEffectDefinition def, Kart source)
        {
            var stageFlatten = source == null && def.runOver && def.verticalScale < 1f;
            if (def.useCharacterAnimation && !stageFlatten) PlayAction(def.characterAnimation, def.HoldsKart || def.lockControls);
            if (Dazes(def) && dazedEffects++ == 0) ShowStars(true);
        }

        void OnEffectEnded(StatusEffectDefinition def)
        {
            if (def.useCharacterAnimation) Release(def.characterAnimation);
            if (Dazes(def) && dazedEffects > 0 && --dazedEffects == 0) ShowStars(false);
        }

        static bool Dazes(StatusEffectDefinition def) => def.useCharacterAnimation && def.characterAnimation == CharacterAnimRole.Dizzy;

        void ShowStars(bool show)
        {
            if (stars == null)
            {
                var prefab = GameRoot.Instance.Config.dizzyStars;
                if (!show || prefab == null) return;
                stars = Instantiate(prefab, body, false).GetComponent<Effects.DizzyStars>();
                if (stars == null) return;
                stars.name = "Dizzy stars";
                foreach (var t in stars.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = body.gameObject.layer;
            }
            stars.Show(show);
        }

        void OnRespawned(Kart k)
        {
            SnapPose();
            PlayAction(CharacterAnimRole.Respawn);
        }

        void OnCollided(Kart k, Collision c)
        {
            if (driverAnimation.CollisionCoolingDown || !kart.ControlsEnabled) return;
            if (!KartImpact.TryClassify(kart, c, out var impact)) return;
            driverAnimation.StartCollisionCooldown();
            PlayAction(impact.IsScratch ? CharacterAnimRole.Shake : impact.side);
        }

        void LateUpdate()
        {
            if (view == null) return;
            var dt = Time.deltaTime;
            UpdateBodyRotation(animationPauses == 0 ? dt : 0f);
            if (animationPauses == 0)
            {
                UpdateShownSteering(dt);
                UpdateBodyPose(dt);
                PoseWheels(dt);
            }
            seeThrough.UpdateTint(view.Burned, view.ModelTint, kart != null && kart.Effects.Starred && !view.Hidden, dt);
            seeThrough.UpdateFade(view.Opacity, dt);
            seeThrough.UpdateHidden(view.Hidden);
            wheelVisibility.Update(view.WheelsHidden && !view.RaceOver);
            if (animationPauses == 0) driverAnimation.Update(dt, shownSteer);
            if (engine != null) engine.Revs = Mathf.Max(view.CurrentInput.throttle, Mathf.Abs(view.SpeedFraction));
            if (kart != null)
            {
                glitch.Update(kart.Effects.Glitched && !view.Hidden, dt);
                glitch.FaceCamera(Camera.main);
            }
        }

        void UpdateBodyRotation(float dt)
        {
            var visualRotation = Quaternion.Euler(0f, view.SpinAngle, 0f);
            var lead = driverAnimation.Lead;
            if (lead != null && lead.ActionRole == CharacterAnimRole.Drop)
            {
                dropTime += dt;
                var level = Quaternion.FromToRotation(Vector3.up, view.transform.InverseTransformDirection(Vector3.up));
                visualRotation = Quaternion.Slerp(Quaternion.identity, level, Mathf.Clamp01(DropLevelRate * dropTime)) * visualRotation;
            }
            else dropTime = 0f;
            transform.localRotation = visualRotation;
        }

        void UpdateBodyPose(float dt)
        {
            var targetScale = Vector3.one * view.ScaleMultiplier;
            targetScale.y *= view.VerticalScale;
            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Smoothing.Factor(ScaleFollowRate, dt));
            bodyBob.Update(dt, view.BodyBob, view.ForwardSpeed, HitAnimating());
            body.SetLocalPositionAndRotation(bodyBob.Offset, bodyBob.Rotation);
        }

        bool HitAnimating() =>
            view.SpinAngle != 0f || Mathf.Abs(view.VerticalScale - 1f) > FlattenTolerance || PlaysHit(animator) || PlaysHit(kartAnimator);

        static bool PlaysHit(CharacterAnimator a) =>
            a != null && a.ActionActive
                      && a.ActionRole is (CharacterAnimRole.ShotDown or CharacterAnimRole.Drop or CharacterAnimRole.Respawn or CharacterAnimRole.Burning
                          or CharacterAnimRole.Crushed or CharacterAnimRole.PowerFail or CharacterAnimRole.Win or CharacterAnimRole.Lose);

        void UpdateShownSteering(float dt)
        {
            var follow = view.IsHuman ? 1f : 1f - Mathf.Exp(-dt / SteerSmoothingSeconds);
            shownWheelAngleDeg = Mathf.Lerp(shownWheelAngleDeg, view.SteerAngle, follow);
            shownSteer = Mathf.Lerp(shownSteer, view.SteerCommand01, follow);
        }

        void PoseWheels(float dt)
        {
            if (model == null) return;
            var radius = Mathf.Max(MinWheelRadius, model.wheelRadius);
            wheelRoll += view.ForwardSpeed / radius * Mathf.Rad2Deg * dt;
            var spin = Quaternion.AngleAxis(wheelRoll, model.wheelSpinAxis);
            var steer = Quaternion.AngleAxis(shownWheelAngleDeg, Vector3.up);
            for (var i = 0; i < model.frontWheels.Length; i++)
                if (model.frontWheels[i] != null) model.frontWheels[i].localRotation = frontRest[i] * steer * spin;
            for (var i = 0; i < model.rearWheels.Length; i++)
                if (model.rearWheels[i] != null) model.rearWheels[i].localRotation = rearRest[i] * spin;
            var pivot = Quaternion.AngleAxis(shownWheelAngleDeg * model.steeringPivotScale, Vector3.up);
            for (var i = 0; i < model.steeringPivots.Length; i++)
                if (model.steeringPivots[i] != null) model.steeringPivots[i].localRotation = pivotRest[i] * pivot;
        }
    }
}
