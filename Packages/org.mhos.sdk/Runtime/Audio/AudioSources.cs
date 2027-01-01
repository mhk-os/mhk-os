using UnityEngine;

namespace MHK.Audio
{
    /// <summary>Creates every audio source made in code.</summary>
    public static class AudioSources
    {
        /// <summary>Fades from full volume at the first distance to silence at the second, in metres.</summary>
        public static AudioSource Create3D(GameObject host, bool loop, float minDistance, float maxDistance)
        {
            var s = host.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = minDistance;
            s.maxDistance = maxDistance;
            return s;
        }

        public static AudioSource Create2D(GameObject host, bool loop)
        {
            var s = host.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            return s;
        }
    }
}
