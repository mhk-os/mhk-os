using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.SceneManagement;

namespace MHK.Powerups
{
    /// <summary>Spawns powerup objects and their effects.</summary>
    public static partial class PowerupFx
    {
        public const string RootName = "Powerups";
        const float FxLifetime = 4f;

        [AutoStaticsCleanup] static Transform root;

        /// <summary>Parent of every spawned powerup object. It is created on first use and destroyed with the track scene.</summary>
        public static Transform Root
        {
            get
            {
                if (root == null || root.gameObject.scene != SceneManager.GetActiveScene())
                    root = new GameObject(RootName).transform;
                return root;
            }
        }

        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation) =>
            Object.Instantiate(prefab, position, rotation, Root);

        /// <summary>Spawns a use prefab and launches its components in order. Null when the shot has already ended online.</summary>
        public static GameObject SpawnAndLaunch(GameObject prefab, Vector3 position, Quaternion rotation, in PowerupContext ctx)
        {
            var go = Instantiate(prefab, position, rotation);
            using (ListPool<PowerupBehaviour>.Get(out var behaviours))
            {
                go.GetComponents(behaviours);
                if (!OnlineItems.Track(behaviours, ctx))
                {
                    go.SetActive(false);
                    Object.Destroy(go);
                    return null;
                }
                foreach (var b in behaviours) b.Launch(ctx);
            }
            return go;
        }

        /// <summary>
        /// Spawns an effect that fades out after a few seconds and plays a sound. The prefab and the sound are both
        /// optional. Returns null without a prefab.
        /// </summary>
        public static GameObject Spawn(GameObject prefab, Vector3 position, AudioClip sound = null, float volume = 1f, Audio.SoundRange range = null)
        {
            var fx = prefab != null ? Instantiate(prefab, position, Quaternion.identity) : null;
            if (fx != null) Effects.FadeOut.Begin(fx, Effects.FadeOut.DefaultSeconds, FxLifetime - Effects.FadeOut.DefaultSeconds, true);
            Audio.AudioManager.PlaySfx(sound, position, volume, 1f, range);
            return fx;
        }

        /// <summary>Detaches the particle systems and lets their last particles die away. Call it before removing the owner.</summary>
        public static void LetParticlesFinish(GameObject owner)
        {
            using (ListPool<ParticleSystem>.Get(out var systems))
            {
                owner.GetComponentsInChildren(systems);
                foreach (var ps in systems)
                {
                    var parent = ps.transform.parent;
                    if (parent != null && parent.GetComponentInParent<ParticleSystem>() != null && parent.IsChildOf(owner.transform)) continue;
                    ps.transform.SetParent(Root, true);
                    var main = ps.main;
                    main.stopAction = ParticleSystemStopAction.Destroy;
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }
    }
}
