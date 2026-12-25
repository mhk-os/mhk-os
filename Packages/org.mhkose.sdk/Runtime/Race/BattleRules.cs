using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Powerups;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Rules of a battle. Karts without health are out, and the round ends when one kart is left or all humans are out.
    /// Online each player's game decides when its own kart is out.
    /// </summary>
    public class BattleRules : MonoBehaviour, IComparer<Kart>
    {
        RaceManager race;
        float roundEndTimer = -1f;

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
        public bool RoundOver { get; private set; }

        public event Action<Kart> KartEliminated;

        public void Begin(RaceManager raceManager) => race = raceManager;

        void FixedUpdate()
        {
            if (race == null || race.Phase != RacePhase.Racing || RoundOver) return;
            var karts = race.Karts;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (k.Eliminated || k.Health >= 1 || k.IsRemote || OnlineItems.IsMirror(k)) continue;
                Eliminate(k);
                OnlineItems.SendEliminatedSelf(k);
            }

            int alive = 0, humans = 0, humansOut = 0;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (!k.Eliminated) alive++;
                if (!k.IsHuman) continue;
                humans++;
                if (k.Eliminated) humansOut++;
            }
            RoundOver = alive <= 1 || (humans > 0 && humansOut == humans);
        }

        void Eliminate(Kart k)
        {
            k.Eliminate();
            if (race.IsOnline) k.IsGhost = true;
            k.Progress.ForceFinish(k.Progress.RaceClock);
            KartEliminated?.Invoke(k);
        }

        /// <summary>Eliminates a kart because the server said so.</summary>
        public void EliminateShared(Kart k)
        {
            if (k != null && !k.Eliminated) Eliminate(k);
        }

        /// <summary>
        /// Counts down the pause after the round is over. Returns true once it has ended and the survivors have been finished.
        /// </summary>
        public bool TickRoundEnd(float dt)
        {
            if (!RoundOver) return false;
            if (roundEndTimer < 0f) roundEndTimer = GameRoot.Instance.Config.eliminationGraceSeconds;
            roundEndTimer -= dt;
            if (roundEndTimer > 0f) return false;
            FinishRound();
            return true;
        }

        void FinishRound()
        {
            foreach (var k in race.Karts)
                if (!k.Eliminated) k.Progress.ForceFinish(k.Progress.RaceClock + 1f);
        }

        /// <summary>Survivors come first, by health. Behind them come the eliminated karts, the last one out first.</summary>
        public int Compare(Kart a, Kart b)
        {
            if (a.Eliminated != b.Eliminated) return a.Eliminated ? 1 : -1;
            if (!a.Eliminated)
            {
                var byHealth = b.Health.CompareTo(a.Health);
                return byHealth != 0 ? byHealth : b.Progress.RaceDistance.CompareTo(a.Progress.RaceDistance);
            }
            return b.Progress.FinishTime.CompareTo(a.Progress.FinishTime);
        }
    }
}
