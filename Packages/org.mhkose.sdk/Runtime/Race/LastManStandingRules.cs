using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Rules of Last Man Standing, where the last kart is knocked out every lap. Online the server decides who is out, and
    /// those karts drive on as ghosts.
    /// </summary>
    public class LastManStandingRules : MonoBehaviour, IComparer<Kart>
    {
        const float OutFadeDelaySeconds = 1.5f;
        const float OutFadeSeconds = 0.5f;

        RaceManager race;
        float endTimer = -1f;
        readonly Dictionary<Kart, int> outLaps = new();
        readonly List<(Kart kart, float left)> fading = new();

        /// <summary>One lap for each knockout, and at least one.</summary>
        public static int LapsFor(int karts) => Mathf.Max(1, karts - 1);

        public int AliveCount
        {
            get
            {
                var n = 0;
                if (race != null)
                    for (var i = 0; i < race.Karts.Count; i++)
                        if (!race.Karts[i].Eliminated) n++;
                return n;
            }
        }

        /// <summary>True when one kart is left or, offline, every human is out.</summary>
        public bool Decided { get; private set; }

        /// <summary>Raised right after the kart's finish is reported.</summary>
        public event Action<Kart> KartEliminated;

        public void Begin(RaceManager raceManager) => race = raceManager;

        bool Shared => race != null && race.IsOnline;

        /// <summary>Lap in which a kart was knocked out, starting at 1. It is 0 while the kart is still in.</summary>
        public int OutLap(Kart k) => outLaps.TryGetValue(k, out var lap) ? lap : 0;

        void FixedUpdate()
        {
            if (race == null || race.Phase != RacePhase.Racing || Decided) return;
            if (Shared)
            {
                Decided = AliveCount <= 1;
                return;
            }
            while (KnockOutNext()) { }
            Decided = AliveCount <= 1 || AllHumansOut();
        }

        bool KnockOutNext()
        {
            var karts = race.Karts;
            var lap = outLaps.Count + 1;
            int alive = 0, done = 0;
            Kart last = null;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (k.Eliminated) continue;
                alive++;
                if (k.Progress.LapTimes.Count >= lap) done++;
                if (last == null || Behind(k, last)) last = k;
            }
            if (alive < 2 || done < alive - 1) return false;
            KnockOut(last, lap);
            return true;
        }

        static bool Behind(Kart a, Kart b)
        {
            var pa = a.Progress;
            var pb = b.Progress;
            if (pa.RaceDistance != pb.RaceDistance) return pa.RaceDistance < pb.RaceDistance;
            return pa.Finished && pb.Finished && pa.FinishTime > pb.FinishTime;
        }

        /// <summary>Knocks out a kart because the server said so.</summary>
        public void EliminateShared(Kart k)
        {
            if (k != null && !k.Eliminated) KnockOut(k, outLaps.Count + 1);
        }

        void KnockOut(Kart k, int lap)
        {
            outLaps[k] = lap;
            k.Eliminate();
            if (Shared) k.IsGhost = true;
            k.Progress.ForceFinish(k.Progress.RaceClock);
            KartEliminated?.Invoke(k);
            if (k != race.LocalPlayer && !Shared) fading.Add((k, OutFadeDelaySeconds + OutFadeSeconds));
        }

        bool AllHumansOut()
        {
            var humans = 0;
            var karts = race.Karts;
            for (var i = 0; i < karts.Count; i++)
            {
                if (!karts[i].IsHuman) continue;
                if (!karts[i].Eliminated) return false;
                humans++;
            }
            return humans > 0;
        }

        void Update()
        {
            for (var i = fading.Count - 1; i >= 0; i--)
            {
                var (k, left) = fading[i];
                left -= Time.deltaTime;
                if (k == null)
                {
                    fading.RemoveAt(i);
                    continue;
                }
                if (left <= OutFadeSeconds) k.LeaveFade = 0f;
                if (left > 0f)
                {
                    fading[i] = (k, left);
                    continue;
                }
                k.gameObject.SetActive(false);
                fading.RemoveAt(i);
            }
        }

        /// <summary>
        /// Counts down the pause after the race is decided. Returns true once it is over and all remaining karts have been
        /// finished.
        /// </summary>
        public bool TickRaceEnd(float dt)
        {
            if (!Decided) return false;
            if (endTimer < 0f) endTimer = GameRoot.Instance.Config.eliminationGraceSeconds;
            endTimer -= dt;
            if (endTimer > 0f) return false;
            var karts = race.Karts;
            for (var i = 0; i < karts.Count; i++)
                if (!karts[i].Eliminated) karts[i].Progress.ForceFinish(karts[i].Progress.RaceClock);
            return true;
        }

        /// <summary>Karts still in come first, by distance. Behind them come the knocked-out karts, the last one out first.</summary>
        public int Compare(Kart a, Kart b)
        {
            if (a.Eliminated != b.Eliminated) return a.Eliminated ? 1 : -1;
            if (a.Eliminated) return OutLap(b).CompareTo(OutLap(a));
            var pa = a.Progress;
            var pb = b.Progress;
            var byDistance = pb.RaceDistance.CompareTo(pa.RaceDistance);
            if (byDistance != 0 || !(pa.Finished && pb.Finished)) return byDistance;
            return pa.FinishTime.CompareTo(pb.FinishTime);
        }
    }
}
