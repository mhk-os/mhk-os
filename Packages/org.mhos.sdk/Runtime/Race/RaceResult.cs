using MHK.Core;

namespace MHK.Race
{
    public enum RacePhase { Loading, Intro, Countdown, Racing, Finished, Results }

    /// <summary>One row of the race results.</summary>
    public class RaceResult
    {
        public int position;
        public string name;
        public string characterId;
        public string kartId;
        public bool isHuman;
        public float time;
        /// <summary>Laps behind the winner. Only used in online races where all racers finish at the line once someone has won.</summary>
        public int lapsDown;
        public float bestLap;
        public int pointsGained;
        public int totalPoints;
        /// <summary>True for racers still in at the end of a battle or Last Man Standing race.</summary>
        public bool survived;
        /// <summary>How the race ended for this racer according to the server. It is null offline.</summary>
        public Online.RaceOutcome? outcome;
        /// <summary>The result came from the server.</summary>
        public bool online;
        /// <summary>Device of an online racer. It is 0 when unknown and for computer drivers.</summary>
        public int platform;
        /// <summary>A computer driver in an online race. Never set offline.</summary>
        public bool ai;

        internal RacerSetup racer;
        internal float totalTimeBefore;
        internal int lastPositionBefore;

        /// <summary>Takes this race's points, time and place back from the racer when the race is restarted.</summary>
        internal void Rollback()
        {
            if (racer == null) return;
            racer.points -= pointsGained;
            racer.totalTime = totalTimeBefore;
            racer.lastPosition = lastPositionBefore;
        }
    }
}
