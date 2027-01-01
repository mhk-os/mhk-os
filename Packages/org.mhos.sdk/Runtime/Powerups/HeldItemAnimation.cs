using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Animates the model of a held item. Put it on the root of the model, for a <see cref="HammerSwingPowerup"/> or
    /// <see cref="HeldItemDropPowerup"/> to play.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Held Item Animation")]
    public class HeldItemAnimation : MonoBehaviour
    {
        /// <summary>A looping legacy clip wraps to its first frame at its exact end, so the end is sampled this many seconds early.</summary>
        const float EndMargin = 0.0001f;

        [Tooltip("Animation of the item. It must be a legacy clip, because other clips don't play in a built mod.")]
        [SerializeField] AnimationClip clip;
        [Tooltip("Time in seconds in the clip that shows the item as it is held.")]
        [SerializeField] float idleTime;

        public float Length => clip != null ? clip.length : 0f;

        void OnEnable() => Sample(idleTime);

        /// <summary>Poses the model at once. Times past the end show the last frame.</summary>
        public void Sample(float time)
        {
            if (clip == null) return;
            var end = Mathf.Max(0f, clip.length - EndMargin);
            clip.SampleAnimation(gameObject, Mathf.Clamp(time, 0f, end));
        }
    }
}
