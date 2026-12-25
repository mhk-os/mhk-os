using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Gives a status effect to chosen opponents, such as the race leader or everyone ahead. It can drop a model onto them.</summary>
    [AddComponentMenu("MHK/Powerups/Target Effect Powerup")]
    public class TargetEffectPowerup : PowerupBehaviour
    {
        const float VisualLinger = 1.5f;
        const float SelfDestroyDelay = 2f;
        const float MinDelay = 0.01f;

        [Tooltip("Which karts the item goes for.")]
        public TargetSelection targets = TargetSelection.Leader;
        [Tooltip("Status effect given to each target.")]
        [SerializeField] StatusEffectDefinition effect;
        [Tooltip("Seconds between using the item and the effect hitting.")]
        [SerializeField] float delay = 0.6f;
        [Tooltip("Prefab spawned at each target when the effect hits. With a Drop Height it falls onto the target during the Delay.")]
        [SerializeField] GameObject targetVfx;
        [Tooltip("Played at each target the effect hits.")]
        [SerializeField] AudioClip hitSound;
        [Tooltip("Played as soon as the item is used, at the first target. Without a target it plays at the user.")]
        [SerializeField] AudioClip activationSound;
        [Tooltip("Played at a target that refuses the effect, or at the user when there was no target.")]
        [SerializeField] AudioClip failSound;
        [Tooltip("How far the Hit Sound and Fail Sound at a target can be heard.")]
        [SerializeField] Audio.SoundRange landSoundRange = new();
        [Tooltip("Height in metres above the target from which the Target Vfx falls. With 0 it does not fall.")]
        [SerializeField] float dropHeight;
        [Tooltip("Seconds of the Delay during which the model hangs in the air before it falls.")]
        [SerializeField] float hangTime;
        [Tooltip("Height in metres by which the model bobs up and down while it hangs. 0 means no bobbing.")]
        [SerializeField] float bobAmplitude;
        [Tooltip("Seconds for one bob up and down.")]
        [SerializeField] float bobPeriod = 1f;
        [Tooltip("Height in metres at which the model stops above a target that refuses the effect.")]
        [SerializeField] float hoverHeight = 3f;
        [Tooltip("Seconds the model stays above a target that refused the effect before it goes back up.")]
        [SerializeField] float failHoverTime = 0.4f;
        [Tooltip("Seconds the model takes to go back up after it failed.")]
        [SerializeField] float riseTime = 0.8f;
        [Tooltip("Largest distance in metres to a target. 0 means no limit.")]
        public float maxDistance;

        List<Kart> victims;
        List<GameObject> visuals;
        Vector3[] below;
        float[] heights;
        bool[] failed;
        bool[] shieldedAtLaunch;
        float t, hang, sinceApplied;
        bool applied;

        protected override void OnLaunch()
        {
            victims = SelectVictims();
            ChosenTarget = victims.Count > 0 ? victims[0] : null;
            visuals = SpawnDropVisuals(victims);
            below = new Vector3[victims.Count];
            heights = new float[victims.Count];
            failed = new bool[victims.Count];
            shieldedAtLaunch = new bool[victims.Count];
            for (var i = 0; i < victims.Count; i++) shieldedAtLaunch[i] = victims[i].Effects.Shielded;
            PlaySfx(activationSound, victims.Count > 0 ? victims[0].transform : Owner.transform);
            hang = Mathf.Clamp(hangTime, 0f, delay);
        }

        protected override void Step(float dt)
        {
            if (applied) return;
            t += dt;
            if (t < delay) return;
            applied = true;
            MoveDropVisuals(1f, 0f);
            ApplyToVictims();
            if (victims.Count == 0 && Owner != null) PlaySfx(failSound, Owner.transform);
            Destroy(gameObject, Mathf.Max(SelfDestroyDelay, failHoverTime + riseTime));
        }

        void Update()
        {
            if (visuals == null) return;
            if (applied)
            {
                sinceApplied += Time.deltaTime;
                RiseFailed();
                return;
            }
            var shown = Mathf.Min(t + PoseInterpolation.StepShare * Time.fixedDeltaTime, delay);
            MoveDropVisuals(Mathf.Clamp01((shown - hang) / Mathf.Max(delay - hang, MinDelay)), BobOffset(shown, hang));
        }

        void OnDestroy()
        {
            if (visuals == null) return;
            foreach (var v in visuals)
                if (v != null) Destroy(v);
        }

        List<Kart> SelectVictims()
        {
            var victims = new List<Kart>();
            if (Context.targetGiven && SingleTarget(targets))
            {
                if (Context.target != null && !Context.target.Effects.Ghost) victims.Add(Context.target);
                return victims;
            }
            PowerupTargeting.Select(Owner, targets, maxDistance > 0f ? maxDistance : float.PositiveInfinity, victims);
            if (maxDistance > 0f)
                victims.RemoveAll(v => Vector3.Distance(v.transform.position, Owner.transform.position) > maxDistance);
            return victims;
        }

        static bool SingleTarget(TargetSelection s) => s != TargetSelection.AllAhead && s != TargetSelection.AllOthers;

        List<GameObject> SpawnDropVisuals(List<Kart> victims)
        {
            var visuals = new List<GameObject>(victims.Count);
            foreach (var v in victims)
                visuals.Add(targetVfx != null && dropHeight > 0
                    ? PowerupFx.Instantiate(targetVfx, v.transform.position + Vector3.up * dropHeight, Quaternion.identity)
                    : null);
            return visuals;
        }

        void MoveDropVisuals(float k, float bob)
        {
            var height = dropHeight * (1f - k * k) + bob;
            for (var i = 0; i < victims.Count; i++)
            {
                if (visuals[i] == null || victims[i] == null) continue;
                below[i] = victims[i].transform.position;
                heights[i] = victims[i].Effects.Refuses(effect) ? Mathf.Max(height, hoverHeight) : height;
                visuals[i].transform.position = below[i] + Vector3.up * heights[i];
            }
        }

        void RiseFailed()
        {
            var u = Mathf.Clamp01((sinceApplied - failHoverTime) / Mathf.Max(riseTime, MinDelay));
            for (var i = 0; i < victims.Count; i++)
            {
                var visual = visuals[i];
                if (!failed[i] || visual == null) continue;
                if (u >= 1f)
                {
                    Effects.FadeOut.Begin(visual, keepSize: true);
                    visuals[i] = null;
                    continue;
                }
                if (victims[i] != null) below[i] = victims[i].transform.position;
                visual.transform.position = below[i] + Vector3.up * Mathf.Lerp(heights[i], Mathf.Max(dropHeight, heights[i]), u * u);
            }
        }

        float BobOffset(float t, float hang)
        {
            if (t >= hang || bobAmplitude <= 0f || bobPeriod <= 0f) return 0f;
            var u = t / hang;
            return bobAmplitude * (1f - u * u) * Mathf.Sin(2f * Mathf.PI * t / bobPeriod);
        }

        void ApplyToVictims()
        {
            for (var i = 0; i < victims.Count; i++)
            {
                var v = victims[i];
                if (v == null) continue;
                var landed = KartReactions.Apply(v, effect, Owner, -1f, Usage);
                if (!landed && !shieldedAtLaunch[i] && v.Effects.Shielded) Achievements.RaceAchievements.LateShield(v, Context.definition);
                var visual = visuals[i];
                var sound = landed ? hitSound : failSound;
                if (visual == null)
                {
                    var fx = PowerupFx.Spawn(targetVfx, v.transform.position, sound, soundVolume, landSoundRange);
                    if (landed) ImpactQuake.Strike(fx);
                    continue;
                }
                PowerupFx.Spawn(null, v.transform.position, sound, soundVolume, landSoundRange);
                if (!landed)
                {
                    failed[i] = true;
                    continue;
                }
                ImpactQuake.Strike(visual);
                Effects.FadeOut.Begin(visual, Effects.FadeOut.DefaultSeconds, VisualLinger - Effects.FadeOut.DefaultSeconds, true);
                visuals[i] = null;
            }
        }
    }
}
