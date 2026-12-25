using System;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Clock and random values for track objects. Objects that follow it do the same thing at the same race time in every
    /// run and replay.
    /// </summary>
    public static class RaceClock
    {
        const uint FnvOffset = 2166136261u;
        const uint FnvPrime = 16777619u;
        const uint IndexPrime = 0x9E3779B9u;
        const float UnitScale = 1f / 16777216f;

        /// <summary>Physics steps since GO, including the current one. Read it in FixedUpdate. It is 0 before GO and without a race.</summary>
        public static int Ticks
        {
            get
            {
                var race = RaceManager.Current;
                return race != null && race.ClockRunning ? race.RaceTicks : 0;
            }
        }

        /// <summary>True from GO on.</summary>
        public static bool Running
        {
            get
            {
                var race = RaceManager.Current;
                return race != null && race.ClockRunning;
            }
        }

        /// <summary>Length of one tick in seconds.</summary>
        public static float Step => Time.fixedDeltaTime;

        /// <summary>
        /// Race time in seconds at the end of the current physics step. It is negative before GO, and without a race it is
        /// the scene time.
        /// </summary>
        public static double Seconds
        {
            get
            {
                var race = RaceManager.Current;
                if (race == null) return Time.timeAsDouble;
                return race.ClockRunning ? race.RaceTicks * (double)Time.fixedDeltaTime : -race.SecondsToGo;
            }
        }

        /// <summary>Race time in seconds of the current frame. Use it for visuals.</summary>
        public static double RenderSeconds
        {
            get
            {
                var race = RaceManager.Current;
                if (race == null) return Time.timeAsDouble;
                return race.ClockRunning ? race.RenderSeconds : -race.SecondsToGo;
            }
        }

        public static double SecondsAt(int ticks) => ticks * (double)Time.fixedDeltaTime;

        /// <summary>
        /// Seed made from the track and the object's place in the hierarchy, so it is the same in every run. It allocates,
        /// so call it once when the object starts.
        /// </summary>
        public static uint Seed(Component c, uint salt = 0)
        {
            var race = RaceManager.Current;
            var trackId = race != null && race.Track != null ? race.Track.Id : c.gameObject.scene.name;
            var h = Mix(FnvOffset, trackId);
            for (var t = c.transform; t != null; t = t.parent)
            {
                h = Mix(h, t.name);
                h = (h ^ (uint)t.GetSiblingIndex()) * FnvPrime;
            }
            return Finalise((h ^ salt) * FnvPrime);
        }

        /// <summary>Random value from 0 up to 1. The same seed and index always give the same value.</summary>
        public static float Value01(uint seed, int index) => (Finalise(seed ^ unchecked((uint)index * IndexPrime)) >> 8) * UnitScale;

        static uint Mix(uint h, string s)
        {
            if (s == null) return h;
            foreach (var ch in s) h = (h ^ ch) * FnvPrime;
            return (h ^ 0xFFu) * FnvPrime;
        }

        static uint Finalise(uint h)
        {
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return h;
        }

        /// <summary>Time within a clip that loops, or that plays forwards and then backwards with ping-pong.</summary>
        public static float Cycle(double t, float length, bool pingPong)
        {
            if (length <= 0f) return 0f;
            double period = pingPong ? 2.0 * length : length;
            var r = t - Math.Floor(t / period) * period;
            if (pingPong) r = length - Math.Abs(r - length);
            return (float)r;
        }
    }
}
