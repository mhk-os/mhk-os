using System;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Makes the kart body bob while a status effect runs. It only changes how the kart looks.</summary>
    [Serializable]
    public class BodyBob
    {
        [Tooltip("How high the kart body and driver rise with each bob, in metres. 0 turns it off.")]
        [Min(0f)] public float height;
        [Tooltip("Lifts the kart body and driver by this many metres the whole time.")]
        [Min(0f)] public float raise;
        [Tooltip("Bobs per second. The kart's speed doesn't change it.")]
        [Min(0f)] public float frequency = 6f;
        [Tooltip("Shape of one bob over time 0 to 1, as a share of Height. Start and end at 0 so the bobs join up. Leave it " +
                 "empty for one smooth hop.")]
        public AnimationCurve shape = new();
        [Tooltip("How far the body sways to each side, in metres.")]
        [Min(0f)] public float sway;
        [Tooltip("How far the nose tips up and down, in degrees.")]
        [Min(0f)] public float pitch;
        [Tooltip("How far the body leans to each side, in degrees.")]
        [Min(0f)] public float roll;
        [Tooltip("Seconds until the bob reaches full strength.")]
        [Min(0f)] public float fadeIn = 0.1f;
        [Tooltip("Seconds the bob takes to die down when the effect ends, the kart stops or another hit moves the kart.")]
        [Min(0f)] public float fadeOut = 0.3f;

        public bool Moves => frequency > 0f && (height > 0f || raise > 0f || sway > 0f || pitch > 0f || roll > 0f);

        /// <summary>Returns the one that lifts the body higher. Either may be null.</summary>
        public static BodyBob Stronger(BodyBob a, BodyBob b)
        {
            if (b == null || !b.Moves) return a;
            return a == null || b.raise + b.height > a.raise + a.height ? b : a;
        }

        /// <summary>Lift as a share of <see cref="height"/>, for a <paramref name="cycle"/> from 0 to 1.</summary>
        public float Lift(float cycle) =>
            shape != null && shape.length > 0 ? shape.Evaluate(cycle) : 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * cycle);
    }
}
