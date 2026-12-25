using System;
using UnityEngine;

namespace MHK.Audio
{
    /// <summary>A looping 3D sound of a powerup.</summary>
    [Serializable]
    public class LoopSound
    {
        [Tooltip("Clip to loop. Use a mono clip so it can be heard in 3D. Leave empty for no sound.")]
        public AudioClip clip;
        [Tooltip("Volume of the loop, before the player's volume settings.")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Distance in metres up to which the loop plays at full volume.")]
        [Min(0f)] public float minDistance = 1f;
        [Tooltip("Distance in metres at which the loop has faded to silence.")]
        [Min(0f)] public float maxDistance = 30f;
    }
}
