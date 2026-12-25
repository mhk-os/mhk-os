using System;
using MHK.Audio;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Switches objects on or off once enough racers have started a certain lap. Put it on an object that it does not
    /// switch itself.
    /// </summary>
    /// <remarks>Must run after the race clock and before the prop animators.</remarks>
    [DefaultExecutionOrder(-50)]
    [AddComponentMenu("MHK/Track/Track Event")]
    public sealed class TrackEvent : MonoBehaviour
    {
        /// <summary>One object that the event switches.</summary>
        [Serializable]
        public struct Change
        {
            [Tooltip("Object to switch.")]
            public GameObject target;
            [Tooltip("Seconds from the start of the event until the object is switched.")]
            [Min(0)] public float delay;
            [Tooltip("On to show the object from then on, off to hide it. Before that it is the other way round.")]
            public bool active;
        }

        [Tooltip("Lap that racers must have started.")]
        [Min(2)] public int lap = 2;
        [Tooltip("Share of the racers who must have started the lap, from 0 to 1. At least one is always needed.")]
        [Range(0, 1)] public float fraction = 0.5f;
        [Tooltip("Objects that the event switches on or off.")]
        public Change[] changes = Array.Empty<Change>();
        [Tooltip("Sound played once when the event starts. Can be empty.")]
        public AudioClip cue;
        [Tooltip("Volume of the sound.")]
        [Range(0, 1)] public float volume = 0.85f;

        public bool Started { get; private set; }
        public double StartSeconds { get; private set; }
        double previous = double.NegativeInfinity;
        float lastDelay;

        void Awake()
        {
            foreach (var change in changes)
                lastDelay = Mathf.Max(lastDelay, change.delay);
            SetTime(double.NegativeInfinity, true);
        }

        public bool Reached(int entered, int fieldSize) => entered >= Mathf.Max(1, Mathf.CeilToInt(fieldSize * fraction));

        void FixedUpdate()
        {
            var race = RaceManager.Current;
            if (race == null || !race.ClockRunning || race.IsBattle || race.Laps < lap) return;
            if (race.Session.IsReplay)
            {
                SampleReplay(race);
                return;
            }
            if (!Started)
            {
                var entered = 0;
                var racers = race.Karts;
                for (var i = 0; i < racers.Count; i++)
                {
                    var progress = racers[i].Progress;
                    if (progress.Lap >= lap || (!progress.Remote && !progress.Mirror && progress.LapTimes.Count >= lap - 1))
                        entered++;
                }
                if (!Reached(entered, racers.Count)) return;
                StartSeconds = RaceClock.Seconds;
                if (cue != null && race.RaceCamera != null)
                    AudioManager.PlaySfx(cue, race.RaceCamera.transform, volume);
            }
            else if (previous >= lastDelay) return;
            SetTime(RaceClock.Seconds - StartSeconds);
        }

        void Update()
        {
            var race = RaceManager.Current;
            if (race != null && race.ClockRunning && race.Session.IsReplay) SampleReplay(race);
        }

        void SampleReplay(RaceManager race)
        {
            var replay = race.TimeTrial?.Spectated;
            if (replay == null || replay.Data.header.lapTimes.Length < lap) return;
            StartSeconds = replay.Data.header.LapEndTime(lap - 1);
            SetTime(RaceClock.Seconds - StartSeconds);
        }

        void SetTime(double elapsed, bool initialise = false)
        {
            Started = elapsed >= 0;
            foreach (var change in changes)
            {
                var due = elapsed >= change.delay;
                if (!initialise && due == (previous >= change.delay)) continue;
                if (change.target != null) change.target.SetActive(due == change.active);
            }
            previous = elapsed;
        }
    }
}
