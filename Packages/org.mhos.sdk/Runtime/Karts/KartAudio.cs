using System;
using System.Collections.Generic;
using MHK.Audio;
using MHK.Core;
using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Plays the sounds of a kart, such as engine, skids, crashes, respawns and horn.</summary>
    [RequireComponent(typeof(Kart))]
    public class KartAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip defaultEngineLoop;
        [SerializeField] private AudioClip skidLoop;
        [SerializeField] private AudioClip offroadLoop;
        [SerializeField] private AudioClip crashSound;
        [SerializeField] private AudioClip scratchSound;
        [SerializeField] private AudioClip landSound;
        [Tooltip("Wind heard while the kart follows in another kart's slipstream.")]
        [SerializeField] private AudioClip slipstreamLoop;
        [Tooltip("Sound of the burst at the end of a full slipstream.")]
        [SerializeField] private AudioClip slipstreamBurst;
        [Tooltip("Played when the kart is put back on the track. Leave empty to use the sound of the kart's or driver's game.")]
        [SerializeField] private AudioClip respawnSound;
        [Tooltip("Played when the kart falls. Leave empty to use the sound of the kart's or driver's game.")]
        [SerializeField] private AudioClip fallSound;
        [Tooltip("Played when the kart is squashed. Leave empty to use the sound of the driver's or kart's game.")]
        [SerializeField] private AudioClip squashSound;
        [Tooltip("Engine volume at full throttle.")]
        [SerializeField] private float engineVolume = 0.5f;
        [Tooltip("Skid volume at full strength.")]
        [SerializeField] private float skidVolume = 0.5f;
        [Tooltip("Volume of the ground sound at full speed. The surface's own volume is applied on top.")]
        [SerializeField] private float surfaceVolume = 1f;
        [Tooltip("Wind volume during the slipstream burst.")]
        [SerializeField] private float slipstreamVolume = 0.8f;
        [Tooltip("Pitch of the wind at the start of the slipstream and during the burst.")]
        [SerializeField] private Vector2 slipstreamPitch = new(0.8f, 1.25f);
        [Tooltip("How quickly the wind gets louder and quieter. Higher values are faster.")]
        [SerializeField] private float slipstreamFadeRate = 3f;
        [Tooltip("Distance in metres at which the wind is silent.")]
        [SerializeField] private float slipstreamMaxDistance = 20f;
        [Tooltip("Speed in metres per second at which the ground sound reaches full volume, before the speed scale of the engine class.")]
        [SerializeField] private float surfaceFullSpeed = 30f;
        [Tooltip("Distance in metres up to which the engine plays at full volume.")]
        [SerializeField] private float engineMinDistance = 3f;
        [Tooltip("Distance in metres at which the engine is silent.")]
        [SerializeField] private float engineMaxDistance = 60f;
        [Tooltip("Distance in metres at which skid and ground sounds are silent.")]
        [SerializeField] private float loopMaxDistance = 40f;
        [Tooltip("How much a contact has to face up to count as a landing. 1 is flat ground and 0 is a vertical wall.")]
        [SerializeField] private float landingNormalY = 0.7f;
        [Tooltip("Engine speed at which the pitch peaks, as a multiple of the kart's Change Up Rpm.")]
        [SerializeField] private float pitchRpmHeadroom = 1.3f;
        [Tooltip("Engine speed in rpm at which the pitch peaks for karts without a physics profile.")]
        [SerializeField] private float fallbackPitchRpm = 5000f;
        [Tooltip("Pitch added at full throttle.")]
        [SerializeField] private float throttlePitch = 0.1f;
        [Tooltip("How quickly the pitch follows the engine speed. Higher values are faster.")]
        [SerializeField] private float pitchFollowRate = 8f;
        [Tooltip("Share of the engine volume heard without throttle.")]
        [SerializeField] private float engineIdleVolumeShare = 0.6f;
        [Tooltip("Share of the engine volume added at full throttle.")]
        [SerializeField] private float engineThrottleVolumeShare = 0.4f;
        [Tooltip("Volume of the landing sound.")]
        [SerializeField] private float landVolume = 0.7f;
        [Tooltip("Seconds between two horn sounds.")]
        [SerializeField] private float hornCooldownSeconds = 1.2f;
        [Tooltip("Loops stop below this strength.")]
        [SerializeField] private float loopMinIntensity = 0.05f;

        const float LoopMinDistance = 1f;
        const float DefaultPitchLow = 0.6f, DefaultPitchHigh = 1.6f;
        const float MinFullSpeed = 0.1f;

        Kart kart;
        AudioSource engine, skid, surfaceLoop, slipstream;
        float hornCooldown, collisionCooldown, wind;
        KartWheelFx fx;

        void Awake()
        {
            kart = GetComponent<Kart>();
            fx = GetComponent<KartWheelFx>();
            engine = AudioSources.Create3D(gameObject, true, engineMinDistance, engineMaxDistance);
            skid = AudioSources.Create3D(gameObject, true, LoopMinDistance, loopMaxDistance);
            surfaceLoop = AudioSources.Create3D(gameObject, true, LoopMinDistance, loopMaxDistance);
            slipstream = AudioSources.Create3D(gameObject, true, LoopMinDistance, slipstreamMaxDistance);
        }

        void Start()
        {
            ResolveFallbackClips();
            var clip = kart.KartDef != null && kart.KartDef.engineLoop != null ? kart.KartDef.engineLoop : defaultEngineLoop;
            engine.clip = MHK.Assets.GameAssets.Audio(clip);
            if (clip != null) engine.Play();
            kart.Collided += OnCollided;
            kart.Respawned += OnRespawned;
            kart.Effects.Started += OnEffectStarted;
        }

        void ResolveFallbackClips()
        {
            var packs = GameRoot.Instance.Content.Packs;
            var characterOwner = kart.Character != null ? kart.Character.OwnerPack : null;
            var kartOwner = kart.KartDef != null && !kart.KartDef.IsNoKart ? kart.KartDef.OwnerPack : characterOwner;
            defaultEngineLoop = Fallback(defaultEngineLoop, packs, p => p.engineLoop, kartOwner);
            skidLoop = Fallback(skidLoop, packs, p => p.skidLoop, kartOwner);
            offroadLoop = Fallback(offroadLoop, packs, p => p.offroadLoop, kartOwner);
            crashSound = Fallback(crashSound, packs, p => p.crashSound, kartOwner);
            scratchSound = Fallback(scratchSound, packs, p => p.scratchSound, kartOwner);
            landSound = Fallback(landSound, packs, p => p.landSound, kartOwner);
            respawnSound = GameFallback(respawnSound, packs, p => p.respawnSound, kartOwner, characterOwner);
            fallSound = GameFallback(fallSound, packs, p => p.fallSound, kartOwner, characterOwner);
            squashSound = GameFallback(squashSound, packs, p => p.squashSound, characterOwner, kartOwner);
        }

        static AudioClip Fallback(AudioClip own, IReadOnlyList<ContentPack> packs, Func<ContentPack, AudioClip> pick, ContentPack owner) =>
            own != null ? own : ContentPack.Find(packs, pick, owner);

        static AudioClip GameFallback(AudioClip own, IReadOnlyList<ContentPack> packs, Func<ContentPack, AudioClip> pick,
            ContentPack first, ContentPack second)
        {
            if (own != null) return own;
            var clip = first != null ? pick(first) : null;
            if (clip == null && second != null) clip = pick(second);
            return clip != null ? clip : ContentPack.Find(packs, pick);
        }

        void OnDestroy()
        {
            if (kart == null) return;
            kart.Collided -= OnCollided;
            kart.Respawned -= OnRespawned;
            if (kart.Effects != null) kart.Effects.Started -= OnEffectStarted;
        }

        void OnEffectStarted(StatusEffectDefinition def, Kart source)
        {
            if (def.hostile) Voice(CharacterVoice.Hit);
            if (def.Id == KartSlipstream.EffectId) AudioManager.PlaySfx(slipstreamBurst, transform);
        }

        void OnRespawned(Kart k) => AudioManager.PlaySfx(respawnSound, transform);

        /// <summary>Returns false when no game has a fall sound. The effect then plays its own.</summary>
        public bool PlayFall()
        {
            if (fallSound == null) return false;
            AudioManager.PlaySfx(fallSound, transform);
            return true;
        }

        /// <summary>Returns the clip that was played, or null without one.</summary>
        public AudioClip PlaySquash(StatusEffectDefinition def)
        {
            var clip = def.ownSquashSound || squashSound == null ? def.applySound : squashSound;
            AudioManager.PlaySfx(clip, transform);
            return clip;
        }

        void OnCollided(Kart k, Collision c)
        {
            if (collisionCooldown > 0f || !KartImpact.TryClassify(kart, c, out var impact)) return;
            if (impact.contact.normal.y > landingNormalY) return;
            collisionCooldown = KartImpact.CooldownSeconds;
            AudioManager.PlaySfx(impact.IsScratch && scratchSound != null ? scratchSound : crashSound, impact.contact.point);
        }

        /// <summary>Does nothing when the character has no such voice line.</summary>
        public void Voice(CharacterVoice voice)
        {
            if (kart.Character == null) return;
            var clip = kart.Character.GetVoice(voice);
            if (clip != null) AudioManager.PlaySfx(clip, transform);
        }

        public void PlayWin(bool won) => Voice(won ? CharacterVoice.Win : CharacterVoice.Lose);

        void Update()
        {
            var phys = kart.Physics;
            var dt = Time.deltaTime;
            if (engine.clip != null) UpdateEngine(phys, dt);
            UpdateGroundLoops(phys);
            wind = Mathf.MoveTowards(wind, kart.Slipstream.WindStrength, slipstreamFadeRate * dt);
            slipstream.pitch = Mathf.Lerp(slipstreamPitch.x, slipstreamPitch.y, wind);
            UpdateLoop(slipstream, slipstreamLoop, wind, slipstreamVolume);
            collisionCooldown -= dt;

            if (phys.JustLanded) AudioManager.PlaySfx(landSound, transform, landVolume);

            hornCooldown -= dt;
            if (kart.CurrentInput.horn && hornCooldown <= 0f)
            {
                hornCooldown = hornCooldownSeconds;
                Voice(CharacterVoice.Horn);
            }
        }

        void UpdateEngine(KartPhysics phys, float dt)
        {
            var def = kart.KartDef;
            var low = def != null ? def.enginePitchRange.x : DefaultPitchLow;
            var high = def != null ? def.enginePitchRange.y : DefaultPitchHigh;
            var max = phys.Profile != null ? phys.Profile.changeUpRpm * pitchRpmHeadroom : fallbackPitchRpm;
            var t = Mathf.Clamp01(phys.Rpm / max);
            engine.pitch = Mathf.Lerp(engine.pitch, Mathf.Lerp(low, high, t) + phys.Throttle * throttlePitch, Smoothing.Factor(pitchFollowRate, dt));
            engine.volume = engineVolume * (engineIdleVolumeShare + engineThrottleVolumeShare * phys.Throttle);
        }

        void UpdateGroundLoops(KartPhysics phys)
        {
            var grounded = phys.IsGrounded && fx != null;
            UpdateLoop(skid, skidLoop, grounded ? fx.SkidIntensity : 0f, skidVolume);
            var surface = grounded ? fx.SoundSurface : null;
            var surfaceClip = surface == null ? null : surface.surfaceSound != null ? surface.surfaceSound : surface.offroad ? offroadLoop : null;
            var clipVolume = surface != null && surface.surfaceSound != null ? surface.surfaceSoundVolume : 1f;
            var speedLevel = Mathf.Abs(phys.ForwardSpeedOriginal) / Mathf.Max(MinFullSpeed, surfaceFullSpeed);
            UpdateLoop(surfaceLoop, surfaceClip, speedLevel, surfaceVolume * clipVolume);
        }

        void UpdateLoop(AudioSource source, AudioClip clip, float intensity, float volume)
        {
            var on = clip != null && intensity > loopMinIntensity;
            if (!on)
            {
                if (source.isPlaying) source.Stop();
                return;
            }
            var play = MHK.Assets.GameAssets.Audio(clip);
            if (source.clip != play)
            {
                source.clip = play;
                source.Play();
            }
            else if (!source.isPlaying) source.Play();
            source.volume = Mathf.Clamp01(intensity) * volume;
        }
    }
}
