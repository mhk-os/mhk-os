using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using MHK.Race;
using Unity.Profiling;
using UnityEngine;

namespace MHK.Ghosts
{
    /// <summary>Shows a recorded ghost on the track. It has no physics or sound, and items, AI and rankings ignore it.</summary>
    public class GhostPlayer : MonoBehaviour, IKartView
    {
        const float HiddenOpacity = 0.01f;
        const float ContactOpacity = 0.05f, ContactDistance = 2f, FullDistance = 8f;

        static readonly ProfilerMarker UpdateMarker = new("Ghost.Update");

        RaceManager race;
        KartVisual visual;
        GhostFrame state;
        int nextEvent;
        float baseOpacity = 1f, fadeDelay;
        bool fadingOut;
        float topSpeed = 1f;
        readonly List<(StatusEffectDefinition def, GameObject vfx)> effects = new();
        readonly List<StatusEffectDefinition> restoreScratch = new();

        public GhostData Data { get; private set; }
        /// <summary>The ghost's entry in the store, null for a run that was never saved.</summary>
        public GhostEntry Entry { get; private set; }
        /// <summary>Whether this ghost is watched in a replay.</summary>
        public bool Spectated { get; private set; }
        /// <summary>Race time in seconds that the ghost shows now.</summary>
        public float ShownTime { get; private set; }
        public bool Finished => ShownTime >= Data.header.finishTime;
        /// <summary>The uploader's account name for a downloaded ghost, otherwise the recorded player name.</summary>
        public string DisplayName { get; private set; }
        /// <summary>Whether the ghost shows animations and effect visuals. With many ghosts only the nearest ones do.</summary>
        public bool Detailed { get; private set; } = true;

        /// <summary>The current lap, counted from 1.</summary>
        public int Lap
        {
            get
            {
                var h = Data.header;
                var lap = 1;
                for (var i = 1; i < h.lapTimes.Length; i++)
                    if (ShownTime >= h.LapEndTime(i)) lap = i + 1;
                return Mathf.Clamp(lap, 1, Mathf.Max(1, h.laps));
            }
        }

        /// <summary>Number of problems the ghost validation has found in this run so far.</summary>
        public int FlagCount { get; private set; }
        /// <summary>Text of the latest problem, null if there is none.</summary>
        public string LastFlag { get; private set; }
        /// <summary><see cref="Time.unscaledTime"/> of the latest problem.</summary>
        public float LastFlagTime { get; private set; } = float.NegativeInfinity;
        public event System.Action<GhostPlayer> Flagged;

        /// <summary>Marks a problem the validation found at the current time. The player sees the message.</summary>
        public void Flag(string message)
        {
            FlagCount++;
            LastFlag = message;
            LastFlagTime = Time.unscaledTime;
            Flagged?.Invoke(this);
        }

        /// <summary>Creates a ghost at its first tick. If its character is not installed, it uses the first one that is.</summary>
        public static GhostPlayer Spawn(GhostData data, GhostEntry entry, Transform parent, RaceManager race, bool spectated)
        {
            var root = GameRoot.Instance;
            var cfg = root.Config;
            var go = new GameObject("Ghost");
            go.transform.SetParent(parent, false);
            var ghost = go.AddComponent<GhostPlayer>();
            ghost.race = race;
            ghost.Data = data;
            ghost.DisplayName = NameOf(data.header);
            go.name = $"Ghost ({ghost.DisplayName}, {UI.UiText.Clock(data.header.finishTime)})";
            ghost.Entry = entry;
            ghost.Spectated = spectated;
            ghost.baseOpacity = spectated ? 1f : cfg.ghostOpacity;
            ghost.fadeDelay = cfg.ghostFadeDelaySeconds;
            var character = ResolveCharacter(root.Content, data.header.characterId);
            var kart = root.Content.ResolveKart(data.header.kartId, character);
            ghost.topSpeed = FlatTopSpeed(cfg, kart, data.header);
            data.Sample(0f, out ghost.state);
            go.transform.SetPositionAndRotation(ghost.state.position, ghost.state.rotation);
            ghost.visual = KartVisual.BuildReplay(ghost, character, kart, data.header.cosmetics);
            StripPhysics(go);
            AddMinimapBlip(go, spectated, cfg);
            return ghost;
        }

        static CharacterDefinition ResolveCharacter(ContentRegistry content, string id)
        {
            var character = content.Get<CharacterDefinition>(id);
            if (character != null) return character;
            var all = content.All<CharacterDefinition>();
            return all.Count > 0 ? all[0] : null;
        }

        static float FlatTopSpeed(GameConfig cfg, KartDefinition kart, GhostHeader h)
        {
            var profile = kart != null && kart.physics != null ? kart.physics : cfg.defaultPhysics;
            var engineClass = cfg.GetDifficulty((Difficulty)h.engineClass);
            return Mathf.Max(1f, KartPhysics.FlatTopSpeed(profile, engineClass.engineClassFactor, h.speedScale, cfg.driveTorqueScale));
        }

        static void AddMinimapBlip(GameObject go, bool spectated, GameConfig cfg)
        {
            var blip = go.AddComponent<MinimapBlip>();
            blip.ring = !spectated;
            blip.color = spectated ? cfg.ghostSpectatedMinimapColor : cfg.ghostMinimapColor;
            blip.size = spectated ? 1f : cfg.ghostMinimapSize;
        }

        static string NameOf(GhostHeader h) =>
            OnlineGhostCache.TryGet(h.id, out var info) && !string.IsNullOrEmpty(info.username) ? info.username : h.playerName;

        /// <summary>Changes <see cref="Detailed"/>. Turning it on restores the effect visuals and the action of the current time.</summary>
        public void SetDetailed(bool detailed)
        {
            if (detailed == Detailed) return;
            Detailed = detailed;
            if (visual != null) visual.SetAnimated(detailed);
            if (!detailed)
            {
                for (var i = 0; i < effects.Count; i++)
                {
                    if (effects[i].vfx == null) continue;
                    Destroy(effects[i].vfx);
                    effects[i] = (effects[i].def, null);
                }
                return;
            }
            for (var i = 0; i < effects.Count; i++)
                if (effects[i].vfx == null) effects[i] = (effects[i].def, SpawnEffectVisual(effects[i].def));
            if (visual == null) return;
            visual.SnapRecordedPose();
            RestoreAction(visual.DriverAnimator);
            RestoreAction(visual.KartAnimator);
        }

        static void StripPhysics(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var b in go.GetComponentsInChildren<Rigidbody>(true)) Destroy(b);
        }

        void Update()
        {
            using (UpdateMarker.Auto())
            {
                var seconds = race != null ? race.RenderSeconds : 0.0;
                ShownTime = (float)seconds;
                Data.Sample(seconds, out state);
                transform.SetPositionAndRotation(state.position, state.rotation);
                if (visual != null) visual.SetHeadlights(Headlights);
                if (race != null && race.ClockRunning) PlayEvents();
                if (!Spectated && ShownTime > Data.Duration + fadeDelay) FadeOut();
            }
        }

        void FadeOut()
        {
            fadingOut = true;
            if (visual != null && visual.ShownOpacity <= HiddenOpacity) gameObject.SetActive(false);
        }

        void PlayEvents()
        {
            var events = Data.events;
            while (nextEvent < events.Count && events[nextEvent].time <= ShownTime) Play(events[nextEvent++]);
        }

        void Play(in GhostEvent e)
        {
            switch (e.kind)
            {
                case GhostEventKind.Action:
                    if (Detailed) visual.PlayRecordedAction(e.role, e.hold);
                    break;
                case GhostEventKind.Release:
                    if (Detailed) visual.ReleaseRecordedAction(e.role);
                    break;
                case GhostEventKind.Snap:
                    if (Detailed) visual.SnapRecordedPose();
                    break;
                case GhostEventKind.EffectApplied:
                    ApplyEffect(GhostEffectLookup.Find(e.effectId));
                    break;
                case GhostEventKind.EffectEnded:
                    EndEffect(GhostEffectLookup.Find(e.effectId));
                    break;
            }
        }

        void ApplyEffect(StatusEffectDefinition def)
        {
            if (def == null) return;
            if (def.refreshOnReapply)
                foreach (var e in effects)
                    if (e.def == def) return;
            effects.Add((def, Detailed ? SpawnEffectVisual(def) : null));
        }

        GameObject SpawnEffectVisual(StatusEffectDefinition def)
        {
            if (def.attachedVfxPrefab == null) return null;
            var vfx = Instantiate(def.attachedVfxPrefab, def.attachToVisual && visual != null ? visual.Body : transform);
            StripPhysics(vfx);
            foreach (var a in vfx.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
            return vfx;
        }

        void EndEffect(StatusEffectDefinition def)
        {
            for (var i = 0; i < effects.Count; i++)
            {
                if (effects[i].def != def) continue;
                if (effects[i].vfx != null) Effects.FadeOut.Begin(effects[i].vfx);
                effects.RemoveAt(i);
                return;
            }
        }

        /// <summary>Jumps to a race time and restores the pose, effects and action of that moment.</summary>
        public void Resync(double seconds)
        {
            ShownTime = (float)seconds;
            Data.Sample(seconds, out state);
            transform.SetPositionAndRotation(state.position, state.rotation);
            foreach (var e in effects)
                if (e.vfx != null) Destroy(e.vfx);
            effects.Clear();
            if (visual != null) visual.SnapRecordedPose();
            var events = Data.events;
            nextEvent = 0;
            while (nextEvent < events.Count && events[nextEvent].time <= ShownTime) nextEvent++;
            RestoreEffects();
            if (visual == null) return;
            RestoreAction(visual.DriverAnimator);
            RestoreAction(visual.KartAnimator);
        }

        void RestoreEffects()
        {
            var events = Data.events;
            restoreScratch.Clear();
            for (var i = 0; i < nextEvent; i++)
            {
                var e = events[i];
                if (e.kind is not (GhostEventKind.EffectApplied or GhostEventKind.EffectEnded)) continue;
                var def = GhostEffectLookup.Find(e.effectId);
                if (def == null) continue;
                if (e.kind == GhostEventKind.EffectEnded) restoreScratch.Remove(def);
                else if (!def.refreshOnReapply || !restoreScratch.Contains(def)) restoreScratch.Add(def);
            }
            foreach (var def in restoreScratch) ApplyEffect(def);
            restoreScratch.Clear();
        }

        void RestoreAction(CharacterAnimator animator)
        {
            if (animator == null) return;
            var events = Data.events;
            var found = false;
            var active = default(GhostEvent);
            var releasedAt = float.NaN;
            for (var i = 0; i < nextEvent; i++)
            {
                var e = events[i];
                if (found && ActionOver(animator, active, releasedAt, e.time)) found = false;
                if (e.kind == GhostEventKind.Snap) found = false;
                else if (e.kind == GhostEventKind.Release && found && active.role == e.role && float.IsNaN(releasedAt)) releasedAt = e.time;
                else if (e.kind == GhostEventKind.Action && animator.ActionDuration(e.role) > 0f
                         && (!found || CharacterAnimator.CanInterrupt(e.role, active.role)))
                {
                    found = true;
                    active = e;
                    releasedAt = float.NaN;
                }
            }
            if (!found || ActionOver(animator, active, releasedAt, ShownTime)) return;
            animator.PlayAction(active.role, active.hold && float.IsNaN(releasedAt));
            animator.SkipAction(ShownTime - active.time);
        }

        static bool ActionOver(CharacterAnimator animator, in GhostEvent action, float releasedAt, float time)
        {
            if (action.hold && float.IsNaN(releasedAt)) return false;
            var end = action.time + animator.ActionDuration(action.role);
            if (action.hold) end = Mathf.Max(end, releasedAt);
            return time >= end;
        }

        public KartVisual Visual => visual;
        public bool IsHuman => true;
        /// <summary>False until the race clock runs, so the ghost waits on the grid in its start pose.</summary>
        public bool ControlsEnabled => race != null && race.ClockRunning && state.Has(GhostFrameFlags.ControlsEnabled);
        public bool RaceOver => state.Has(GhostFrameFlags.RaceOver);
        public KartInput CurrentInput => new()
        {
            steer = state.inputSteer,
            throttle = state.inputThrottle,
            brake = state.inputBrake,
            lookBack = state.Has(GhostFrameFlags.LookBack),
        };
        public float SteerAngle => state.steerAngle;
        public float SteerCommand01 => state.steerCommand;
        public float ForwardSpeed => state.forwardSpeed;
        public float ForwardSpeedOriginal => state.forwardSpeed / Mathf.Max(KartPhysics.MinSpeedScale, Data.header.speedScale);
        public float SpeedFraction => state.forwardSpeed / topSpeed;
        /// <summary>Always false because landings are replayed as recorded actions.</summary>
        public bool JustLanded => false;
        public int GroundContacts => state.contacts;
        public float SpinAngle => state.spinAngle;
        public float ScaleMultiplier => state.scale;
        public float VerticalScale => state.verticalScale;
        public float Opacity
        {
            get
            {
                if (fadingOut) return 0f;
                var opacity = Mathf.Min(state.opacity, baseOpacity);
                if (Spectated || race == null || race.LocalPlayer == null || opacity <= ContactOpacity) return opacity;
                var distanceSq = (race.LocalPlayer.transform.position - state.position).sqrMagnitude;
                if (distanceSq >= FullDistance * FullDistance) return opacity;
                if (distanceSq <= ContactDistance * ContactDistance) return ContactOpacity;
                var t = Mathf.InverseLerp(ContactDistance, FullDistance, Mathf.Sqrt(distanceSq));
                return Mathf.Lerp(ContactOpacity, opacity, t);
            }
        }
        public bool Burned => state.Has(GhostFrameFlags.Burned);
        public bool Headlights => state.Has(GhostFrameFlags.Headlights);
        /// <summary>The strongest tint among the active effects.</summary>
        public Color ModelTint
        {
            get
            {
                var strongest = new Color(1, 1, 1, 0);
                foreach (var e in effects)
                    if (e.def.modelTint.a > strongest.a) strongest = e.def.modelTint;
                return strongest;
            }
        }
        public bool Hidden => false;
        public bool WheelsHidden
        {
            get
            {
                foreach (var e in effects)
                    if (e.def.hideWheels) return true;
                return false;
            }
        }
        /// <summary>The strongest body bob among the active effects, null if there is none.</summary>
        public BodyBob BodyBob
        {
            get
            {
                BodyBob strongest = null;
                foreach (var e in effects) strongest = BodyBob.Stronger(strongest, e.def.bodyBob);
                return strongest;
            }
        }
        public float CameraFovBoost => state.fovBoost;
        public Vector3 QuakeOffset => Vector3.zero;

        public bool IsEffectAttachment(Transform t)
        {
            foreach (var e in effects)
                if (e.vfx != null && t.IsChildOf(e.vfx.transform)) return true;
            return false;
        }
    }
}
