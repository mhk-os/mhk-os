using MHK.Assets;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Audio;

namespace MHK.Audio
{
    /// <summary>Plays sound effects and UI sounds and applies the volume settings.</summary>
    public partial class AudioManager : MonoBehaviour
    {
        const int PoolSize = 24;
        const float SfxMinDistance = 4f;
        const float SfxMaxDistance = 120f;

        [AutoStaticsCleanup] static AudioManager instance;
        [AutoStaticsCleanup] static bool worldMuted;
        AudioSource ui;
        AudioSource[] pool;
        Transform[] follow;
        int next;

        static AudioManager Instance
        {
            get
            {
                if (instance == null)
                {
                    var root = GameRoot.Instance;
                    instance = root.GetComponent<AudioManager>();
                    if (instance == null) instance = root.gameObject.AddComponent<AudioManager>();
                }
                return instance;
            }
        }

        void Awake()
        {
            instance = this;
            ui = AudioSources.Create2D(gameObject, false);
            ui.ignoreListenerVolume = true;
            CreateSfxPool();
        }

        void CreateSfxPool()
        {
            pool = new AudioSource[PoolSize];
            follow = new Transform[PoolSize];
            for (var i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(transform);
                pool[i] = AudioSources.Create3D(go, false, SfxMinDistance, SfxMaxDistance);
            }
        }

        /// <summary>Plays a sound once at a place. Without a range it uses the default distances.</summary>
        public static void PlaySfx(AudioResource sound, Vector3 position, float volume = 1f, float pitch = 1f, SoundRange range = null)
        {
            if (sound == null) return;
            Instance.Play(sound, position, null, volume, pitch, range);
        }

        /// <summary>Plays a sound once that follows the target and stops when the target is destroyed.</summary>
        public static void PlaySfx(AudioResource sound, Transform target, float volume = 1f, float pitch = 1f, SoundRange range = null)
        {
            if (sound == null || target == null) return;
            Instance.Play(sound, target.position, target, volume, pitch, range);
        }

        void Play(AudioResource sound, Vector3 position, Transform target, float volume, float pitch, SoundRange range)
        {
            var s = pool[next];
            follow[next] = target;
            next = (next + 1) % PoolSize;
            s.transform.position = position;
            s.pitch = pitch;
            s.volume = volume;
            if (range != null) range.ApplyTo(s);
            else
            {
                s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = SfxMinDistance;
                s.maxDistance = SfxMaxDistance;
            }
            s.resource = sound is AudioClip clip ? GameAssets.Audio(clip) : sound;
            s.Play();
        }

        void LateUpdate()
        {
            for (var i = 0; i < PoolSize; i++)
            {
                var target = follow[i];
                if (ReferenceEquals(target, null)) continue;
                var s = pool[i];
                if (target == null)
                {
                    s.Stop();
                    follow[i] = null;
                }
                else if (!s.isPlaying && !AudioListener.pause) follow[i] = null;
                else s.transform.position = target.position;
            }
        }

        public static void PlayUi(AudioClip clip, float volume = 1f)
        {
            if (clip == null) return;
            Instance.ui.PlayOneShot(GameAssets.Audio(clip), volume);
        }

        /// <summary>Silences everything except music and UI. Turning it off also stops sounds that started while muted.</summary>
        public static bool WorldMuted
        {
            get => worldMuted;
            set
            {
                if (worldMuted == value) return;
                worldMuted = value;
                if (!value) Instance.StopPool();
                RefreshVolumes();
            }
        }

        /// <summary>
        /// Applies changed volume settings. Sound effects follow the listener volume, while UI sounds and music have
        /// their own.
        /// </summary>
        public static void RefreshVolumes()
        {
            var root = GameRoot.Instance;
            var sfx = Mathf.Clamp01(root.Settings.masterVolume * root.Config.sfxMixGain * root.Settings.sfxVolume);
            AudioListener.volume = worldMuted ? 0f : sfx;
            var inst = Instance;
            inst.ui.volume = sfx;
            MusicPlayer.RefreshVolume();
        }

        void StopPool()
        {
            foreach (var s in pool) s.Stop();
            System.Array.Clear(follow, 0, PoolSize);
        }
    }
}
