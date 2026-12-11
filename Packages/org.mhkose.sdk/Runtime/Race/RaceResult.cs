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
        /// <summary>Whole laps the racer was behind the winner when it finished at the line (online, end at the line), 0 otherwise.</summary>
        public int lapsDown;
        public float bestLap;
        public int pointsGained;
        public int totalPoints;
        /// <summary>Knockout modes (battle, Last Man Standing): still in the game when the race ended.</summary>
        public bool survived;
        /// <summary>Online: how the race ended for the racer by the server's result, null for local racers (AI, offline).</summary>
        public Online.RaceOutcome? outcome;
        /// <summary>Online: the result came from the server (points are set points, no records).</summary>
        public bool online;
        /// <summary>Online: the racer's device (<c>RaceSlot.platform</c>), 0 unknown and for computer drivers.</summary>
        public int platform;
        /// <summary>Online: a computer driver of the race (its name is its character's).</summary>
        public bool ai;

        internal RacerSetup racer;
        internal float totalTimeBefore;
        internal int lastPositionBefore;

        /// <summary>Takes this race's points, time and place back from the racer (the race is restarted).</summary>
        internal void Rollback()
        {
            if (racer == null) return;
            racer.points -= pointsGained;
            racer.totalTime = totalTimeBefore;
            racer.lastPosition = lastPositionBefore;
        }
    }
}
