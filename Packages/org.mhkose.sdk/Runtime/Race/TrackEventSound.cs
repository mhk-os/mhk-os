using MHK.Audio;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>Plays a sound at the same point of a repeating cycle. It follows the race clock, so it stays in step with Prop Animators.</summary>
    [AddComponentMenu("MHK/Track/Track Event Sound")]
    public class TrackEventSound : MonoBehaviour
    {
        [Tooltip("Sound to play.")]
        public AudioClip clip;
        [Tooltip("Track event that the cycle starts with. Put this component on an object the event switches on. If empty, the cycle starts with the race.")]
        public TrackEvent startEvent;
        [Tooltip("Length of the cycle in seconds.")]
        [Min(0.01f)] public float period = 1f;
        [Tooltip("Seconds into the cycle at which the sound plays.")]
        public float windowStart;
        [Tooltip("Seconds into the cycle after which the sound no longer starts. Must be greater than Window Start.")]
        public float windowEnd = 0.1f;
        [Tooltip("Volume of the sound.")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("How far the sound carries.")]
        public SoundRange range = new();

        bool inside;

        void OnEnable() => inside = true;

        void Update()
        {
            var seconds = RaceClock.RenderSeconds;
            if (startEvent != null) seconds -= startEvent.StartSeconds;
            var phase = RaceClock.Cycle(seconds, period, false);
            var now = phase > windowStart && phase < windowEnd;
            if (now && !inside) AudioManager.PlaySfx(clip, transform.position, volume, 1f, range);
            inside = now;
        }
    }
}
