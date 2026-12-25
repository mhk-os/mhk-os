using MHK.Audio;
using UnityEngine;

namespace MHK.Effects
{
    /// <summary>Plays a looping 3D sound while this component is enabled.</summary>
    [AddComponentMenu("MHK/Effects/Effect Loop Sound")]
    public class EffectLoopSound : MonoBehaviour
    {
        [Tooltip("Clip to loop. Use a mono clip so it can be heard in 3D.")]
        [SerializeField] AudioClip clip;
        [Tooltip("Volume of the loop, before the player's volume settings.")]
        [Range(0f, 1f)] [SerializeField] float volume = 1f;
        [Tooltip("Distance in metres up to which the loop plays at full volume.")]
        [SerializeField] float minDistance = 1f;
        [Tooltip("Distance in metres at which the loop has faded to silence.")]
        [SerializeField] float maxDistance = 20f;

        AudioSource source;

        public void Configure(AudioClip loopClip, float loopVolume, float fullVolumeDistance, float silentDistance)
        {
            clip = loopClip;
            volume = loopVolume;
            minDistance = fullVolumeDistance;
            maxDistance = silentDistance;
        }

        /// <summary>Adds a loop to the host object. Returns null when the sound has no clip.</summary>
        public static EffectLoopSound Play(GameObject host, LoopSound sound)
        {
            if (host == null || sound == null || sound.clip == null) return null;
            var loop = host.AddComponent<EffectLoopSound>();
            loop.enabled = false;
            loop.Configure(sound.clip, sound.volume, sound.minDistance, sound.maxDistance);
            loop.enabled = true;
            return loop;
        }

        /// <summary>Removes the loop and sets the reference to null.</summary>
        public static void Stop(ref EffectLoopSound loop)
        {
            if (loop != null) Destroy(loop);
            loop = null;
        }

        void Init()
        {
            if (source != null || clip == null) return;
            source = AudioSources.Create3D(gameObject, true, minDistance, Mathf.Max(minDistance + 0.01f, maxDistance));
            source.clip = MHK.Assets.GameAssets.Audio(clip);
            source.dopplerLevel = 0f;
        }

        void OnEnable()
        {
            Init();
            if (source == null) return;
            source.volume = volume;
            source.Play();
        }

        void OnDisable()
        {
            if (source != null) source.Stop();
        }

        void OnDestroy()
        {
            if (source != null) Destroy(source);
        }

        void OnValidate()
        {
            if (source != null) source.volume = volume;
        }
    }
}
