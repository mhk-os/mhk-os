using System;
using System.Collections.Generic;
using MHK.Audio;
using MHK.Core;
using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>
    /// Kart sounds following the MHK2 Car update rules. The engine pitch follows the rpm, loops play while the kart skids
    /// or drives on loose ground, and one-shots mark crashes and landings. Wind rushes past a kart in another one's
    /// slipstream (<see cref="KartSlipstream"/>). Respawns and falls sound like the kart's game, squashes like the
    /// driver's. The horn plays a voice line of the character.
    /// </summary>
    [RequireComponent(typeof(Kart))]
    public class KartAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip defaultEngineLoop;
        [SerializeField] private AudioClip skidLoop;
        [SerializeField] private AudioClip offroadLoop;
        [SerializeField] private AudioClip crashSound;
        [SerializeField] private AudioClip scratchSound;
        [SerializeField] private AudioClip landSound;
        [Tooltip("Wind loop of a kart that follows in another one's slipstream.")]
        [SerializeField] private AudioClip slipstreamLoop;
        [Tooltip("Whoosh of the burst a full slipstream gives.")]
        [SerializeField] private AudioClip slipstreamBurst;
        [Tooltip("Played when the kart is put back on the track. Empty = the respawn sound of the kart's game, then the driver's (ContentPack.respawnSound).")]
        [SerializeField] private AudioClip respawnSound;
        [Tooltip("Played when a fall effect starts, in place of its own sound. Empty = the fall sound of the kart's game, then the driver's (ContentPack.fallSound).")]
        [SerializeField] private AudioClip fallSound;
        [Tooltip("Played when a squashing effect starts, in place of its own sound. Empty = the squash sound of the driver's game, then the kart's (ContentPack.squashSound).")]
        [SerializeField] private AudioClip squashSound;
        [Tooltip("Engine loop volume at full throttle.")]
        [SerializeField] private float engineVolume = 0.5f;
        [Tooltip("Skid loop volume at full skid intensity.")]
        [SerializeField] private float skidVolume = 0.5f;
        [Tooltip("Surface loop volume at full speed (× the surface's own sound volume).")]
        [SerializeField] private float surfaceVolume = 1f;
        [Tooltip("Slipstream wind volume during the burst.")]
        [SerializeField] private float slipstreamVolume = 0.8f;
        [Tooltip("Slipstream wind pitch, from the first breath of the charge (x) to the burst (y).")]
        [SerializeField] private Vector2 slipstreamPitch = new(0.8f, 1.25f);
        [Tooltip("How fast the slipstream wind swells and dies down (1/s).")]
        [SerializeField] private float slipstreamFadeRate = 3f;
        [Tooltip("Slipstream wind: silent beyond this distance (m).")]
        [SerializeField] private float slipstreamMaxDistance = 20f;
        [Tooltip("Speed (original m/s) at which the surface loop reaches full volume (MHK2: 30).")]
        [SerializeField] private float surfaceFullSpeed = 30f;
        [Tooltip("Engine loop: full volume within this distance (m).")]
        [SerializeField] private float engineMinDistance = 3f;
        [Tooltip("Engine loop: silent beyond this distance (m).")]
        [SerializeField] private float engineMaxDistance = 60f;
        [Tooltip("Skid and surface loops: silent beyond this distance (m).")]
        [SerializeField] private float loopMaxDistance = 40f;
        [Tooltip("Contacts whose normal points up more than this are landings, not crashes (normal y).")]
        [SerializeField] private float landingNormalY = 0.7f;
        [Tooltip("Engine pitch peaks at the profile's change-up rpm × this.")]
        [SerializeField] private float pitchRpmHeadroom = 1.3f;
        [Tooltip("Rpm of the pitch peak for karts without a physics profile.")]
        [SerializeField] private float fallbackPitchRpm = 5000f;
        [Tooltip("Pitch added at full throttle.")]
        [SerializeField] private float throttlePitch = 0.1f;
        [Tooltip("How fast the pitch follows the rpm (1/s).")]
        [SerializeField] private float pitchFollowRate = 8f;
        [Tooltip("Share of the engine volume at zero throttle.")]
        [SerializeField] private float engineIdleVolumeShare = 0.6f;
        [Tooltip("Share of the engine volume added at full throttle.")]
        [SerializeField] private float engineThrottleVolumeShare = 0.4f;
        [Tooltip("Volume of the landing sound.")]
        [SerializeField] private float landVolume = 0.7f;
        [Tooltip("Seconds between two horn voice lines.")]
        [SerializeField] private float hornCooldownSeconds = 1.2f;
        [Tooltip("Loops stop below this intensity.")]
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
            // The kart's own game sets its sounds, so a Thunder kart sounds like Thunder on any track. A driver racing
            // without a kart (a TINcan robot on the No kart) is its own vehicle, and the character's game stands in for the kart's.
            var kartOwner = kart.KartDef != null && !kart.KartDef.IsNoKart ? kart.KartDef.OwnerPack : characterOwner;
            defaultEngineLoop = Fallback(defaultEngineLoop, packs, p => p.engineLoop, kartOwner);
            skidLoop = Fallback(skidLoop, packs, p => p.skidLoop, kartOwner);
            offroadLoop = Fallback(offroadLoop, packs, p => p.offroadLoop, kartOwner);
            crashSound = Fallback(crashSound, packs, p => p.crashSound, kartOwner);
            scratchSound = Fallback(scratchSound, packs, p => p.scratchSound, kartOwner);
            landSound = Fallback(landSound, packs, p => p.landSound, kartOwner);
            // Respawns and falls are the kart's too, so a driver on an MHK Extra kart respawns with the MHK Extra sound.
            // A squash flattens the driver, so there the character's game comes first.
            respawnSound = GameFallback(respawnSound, packs, p => p.respawnSound, kartOwner, characterOwner);
            fallSound = GameFallback(fallSound, packs, p => p.fallSound, kartOwner, characterOwner);
            squashSound = GameFallback(squashSound, packs, p => p.squashSound, characterOwner, kartOwner);
        }

        static AudioClip Fallback(AudioClip own, IReadOnlyList<ContentPack> packs, Func<ContentPack, AudioClip> pick, ContentPack owner) =>
            own != null ? own : ContentPack.Find(packs, pick, owner);

        // The clip of the first game that has one, else the default of the loaded packs (ContentPack.Find).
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

        /// <summary>
        /// Plays the fall sound of the kart's game on the kart (a fall effect started, <see cref="StatusEffectDefinition.IsFall"/>).
        /// False when there is none, then the effect plays its own sound.
        /// </summary>
        public bool PlayFall()
        {
            if (fallSound == null) return false;
            AudioManager.PlaySfx(fallSound, transform);
            return true;
        }

        /// <summary>
        /// Every squash of this kart (<see cref="StatusEffectDefinition.Squashes"/>: crushers, stompers, trains, weights,
        /// hammers) sounds through here. It plays the squash sound of the driver's game, or the effect's own sound when
        /// the effect keeps it (<see cref="StatusEffectDefinition.ownSquashSound"/>, the MHK Extra wooden hammer). Returns
        /// the clip that played, or null when there is none and the effect is silent.
        /// </summary>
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

        /// <summary>Plays one of the character's voice samples, following the kart (no-op when the character has none).</summary>
        public void Voice(CharacterVoice voice)
        {
            if (kart.Character == null) return;
            var clip = kart.Character.GetVoice(voice);
            if (clip != null) AudioManager.PlaySfx(clip, transform);
        }

        /// <summary>Plays the character's win or lose voice line.</summary>
        public void PlayWin(bool won) => Voice(won ? CharacterVoice.Win : CharacterVoice.Lose);

        void Update()
        {
            var phys = kart.Physics;
            var dt = Time.deltaTime;
            // Own levels only: the effects setting and mix gain apply through AudioListener.volume (AudioManager).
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
            // Skid loop at the skid intensity (marks rule), surface loop on the ground under the kart, louder with speed.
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
