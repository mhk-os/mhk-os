using System;
using UnityEngine;

namespace MHK.Audio
{
    /// <summary>How far a sound can be heard and how it fades with distance.</summary>
    [Serializable]
    public class SoundRange
    {
        const int RolloffSamples = 16;

        [Tooltip("Distance in metres up to which the sound plays at full volume.")]
        [Min(0f)] public float fullVolumeDistance = 4f;
        [Tooltip("Distance in metres at which the sound has faded to Min Volume.")]
        [Min(0f)] public float fadeDistance = 120f;
        [Tooltip("Volume beyond Fade Distance, as a share of the sound's volume. Above 0 the sound is heard everywhere.")]
        [Range(0f, 1f)] public float minVolume;
        [Tooltip("Shape of the fade from Full Volume Distance at 0 to Fade Distance at 1. A value of 1 is full volume and 0 is Min Volume. Leave empty for a straight fade.")]
        public AnimationCurve fade = new();

        [NonSerialized] AnimationCurve rolloff;

        /// <summary>Share of the sound's volume heard at this distance in metres.</summary>
        public float Gain(float distance)
        {
            if (distance <= fullVolumeDistance) return 1f;
            var span = fadeDistance - fullVolumeDistance;
            var x = span > 0f ? Mathf.Clamp01((distance - fullVolumeDistance) / span) : 1f;
            var shape = fade != null && fade.length > 0 ? Mathf.Clamp01(fade.Evaluate(x)) : 1f - x;
            return Mathf.Lerp(minVolume, 1f, shape);
        }

        public void ApplyTo(AudioSource source)
        {
            var max = Mathf.Max(fadeDistance, fullVolumeDistance, 0.01f);
            source.rolloffMode = AudioRolloffMode.Custom;
            source.minDistance = Mathf.Min(fullVolumeDistance, max);
            source.maxDistance = max;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff(max));
        }

        /// <summary>Built once and kept, so later changes to the fields have no effect.</summary>
        AnimationCurve Rolloff(float max)
        {
            if (rolloff != null) return rolloff;
            var values = new float[RolloffSamples + 1];
            for (var i = 0; i <= RolloffSamples; i++) values[i] = Gain(max * i / RolloffSamples);
            var keys = new Keyframe[RolloffSamples + 1];
            for (var i = 0; i <= RolloffSamples; i++)
            {
                var slopeIn = i > 0 ? (values[i] - values[i - 1]) * RolloffSamples : 0f;
                var slopeOut = i < RolloffSamples ? (values[i + 1] - values[i]) * RolloffSamples : 0f;
                keys[i] = new Keyframe((float)i / RolloffSamples, values[i], slopeIn, slopeOut);
            }
            rolloff = new AnimationCurve(keys);
            return rolloff;
        }
    }
}
