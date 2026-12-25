using System;
using UnityEngine;

namespace MHK.Ghosts
{
    /// <summary>Describes a ghost's driver, track, kart, result and the versions it was recorded with.</summary>
    [Serializable]
    public sealed class GhostHeader
    {
        /// <summary>Unique id of this run, 32 hex characters.</summary>
        public string id;
        /// <summary>Commit of the recording game. Only a label, older ghosts have a version or build number here.</summary>
        public string gameBuild;
        public int rulesVersion;
        public string playerName;
        /// <summary>The recording player's <see cref="Core.UserSettings.playerId"/>.</summary>
        public string playerId;
        public long dateUtcTicks;
        public string trackId;
        public string trackPackId;
        /// <summary>Commit of the track's pack. Only a label, older ghosts have a version here.</summary>
        public string trackPackVersion;
        /// <summary>Content version of the track variant.</summary>
        public int trackVersion;
        /// <summary>Key of the track variant, empty for the track's default.</summary>
        public string variant = "";
        public string kartId;
        /// <summary>Content version of the kart.</summary>
        public int kartVersion;
        public string characterId;
        /// <summary>The engine class as a <see cref="Core.Difficulty"/> value.</summary>
        public int engineClass;
        public string engineClassLabel;
        public int laps;
        /// <summary>Length of a physics tick in seconds.</summary>
        public float tickSeconds;
        /// <summary>The kart's speed scale. Dividing the forward speed by it gives the original game's speed units.</summary>
        public float speedScale = 1f;
        /// <summary>Race time at the finish line in seconds.</summary>
        public float finishTime;
        /// <summary>Lap times in seconds.</summary>
        public float[] lapTimes = Array.Empty<float>();
        /// <summary>Number of recorded ticks, set when the ghost is written or read.</summary>
        public int frameCount;
        /// <summary>What the driver wore. Cosmetics whose pack is not loaded are not shown.</summary>
        public System.Collections.Generic.List<Cosmetics.CosmeticChoice> cosmetics = new();

        public DateTime Date => new(dateUtcTicks, DateTimeKind.Utc);

        public float BestLap
        {
            get
            {
                var best = -1f;
                foreach (var t in lapTimes)
                    if (best < 0f || t < best) best = t;
                return best;
            }
        }

        /// <summary>
        /// Race time in seconds at the end of a lap, counted from 1. It counts back from the finish because the first lap
        /// time leaves out the drive from the grid to the line.
        /// </summary>
        public float LapEndTime(int lap)
        {
            if (lapTimes.Length == 0) return finishTime;
            var t = finishTime;
            for (var i = lapTimes.Length - 1; i >= lap; i--) t -= lapTimes[i];
            return t;
        }
    }
}
