using System;
using MHK.Audio;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// A single timeline for the whole field. Starts when the requested share of racers has entered a lap,
    /// not when the camera or local player passes the line. Leave the event outside the objects it switches.
    /// Author objects in their pre-event state, so the static course also works without the timeline.
    /// </summary>
    [DefaultExecutionOrder(-50)] // RaceManager advances the clock at -100, PropAnimator samples at 0.
    public sealed class TrackEvent : MonoBehaviour
    {
        [Serializable]
        public struct Change
        {
            public GameObject target;
            [Min(0)] public float delay;
            public bool active;
        }

        [Min(2)] public int lap = 2;
        [Range(0, 1)] public float fraction = 0.5f;
        public Change[] changes = Array.Empty<Change>();
        [Tooltip("One shot at the race camera when the event begins.")]
        public AudioClip cue;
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

        /// <summary>First whole number of drivers meeting the threshold. An empty field cannot trigger.</summary>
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
                    // A completed lap survives a reverse crossing. Remote lap times are only sent at the finish.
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

        // Seeking a paused replay doesn't run FixedUpdate. The first lap includes the run-up from the grid.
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
