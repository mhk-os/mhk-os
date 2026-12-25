using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Modding;

namespace MHK.Core
{
    /// <summary>Kinds of races. Keep the numbers when you add or rename one.</summary>
    public enum GameMode { SingleRace = 0, Championship = 1, TimeTrial = 2, Battle = 3, LastManStanding = 4 }

    public enum RacerCollisionMode : byte { On = 0, Off = 1, PowerupStops = 2 }

    /// <summary>
    /// Engine class from 50cc to 250cc. The numbers are sent over the network and used in ghost file names, so keep
    /// them.
    /// </summary>
    public enum Difficulty { Easy = 0, Medium = 1, Hard = 2, VeryHard = 3, Extreme = 4 }

    /// <summary>One racer of a session with its championship score.</summary>
    [Serializable]
    public class RacerSetup
    {
        public string characterId;
        public string kartId;
        public bool isHuman;
        public int playerIndex = -1;
        public string displayName;

        /// <summary>Championship points, kept from race to race.</summary>
        public int points;
        public float totalTime;
        /// <summary>Place in the previous race, 0 before the first one. The next race starts in this order.</summary>
        public int lastPosition;

        /// <summary>Grid slot in an online race, otherwise -1.</summary>
        public int onlineSlot = -1;
        /// <summary>Two-letter country code for the name tag in online races, empty when unknown.</summary>
        public string country = "";
        /// <summary>Device of an online racer, 0 when unknown.</summary>
        public int platform;
        /// <summary>Cosmetics the driver wears. Ids that aren't installed are skipped.</summary>
        public List<Cosmetics.CosmeticChoice> cosmetics = new();
    }

    /// <summary>Everything the Race scene needs to know about the coming races.</summary>
    [Serializable]
    public class GameSession
    {
        public const int DefaultOpponents = 5;
        /// <summary>Most races a custom championship can have.</summary>
        public const int MaxCustomTracks = 35;

        public GameMode mode = GameMode.SingleRace;
        public Difficulty difficulty = Difficulty.Medium;
        public int laps = 3;
        public bool lapsFromTrack = true;
        public bool slipstream;
        public RacerCollisionMode racerCollisions;
        public List<RacerSetup> racers = new();
        public List<string> trackIds = new();
        /// <summary>Variant key of each race in <see cref="trackIds"/>. Empty or missing means the default variant.</summary>
        public List<string> variants = new();
        /// <summary>Laps of each race of a custom championship. 0 or missing means the usual laps.</summary>
        public List<int> raceLaps = new();
        /// <summary>Empty for a custom championship.</summary>
        public string cupId;
        public int raceIndex;
        /// <summary>False in time trials and in races without any allowed items.</summary>
        public bool powerupsEnabled = true;
        /// <summary>Items switched on or off. An empty list allows all of them.</summary>
        public List<PowerupOdds> powerupOdds = new();
        /// <summary>
        /// Eliminated online racers can pick up the items in <see cref="GameConfig.ghostPowerupIds"/>. When false they
        /// drive through item boxes.
        /// </summary>
        public bool ghostItems = true;
        /// <summary>Adds the player's best ghost to a time trial.</summary>
        public bool raceOwnBest = true;
        /// <summary>More ghosts to race in a time trial.</summary>
        public List<string> ghostIds = new();
        /// <summary>Ghost to watch in a replay. Empty when the player races.</summary>
        public string replayGhostId;
        /// <summary>The server decides the start and the results. <see cref="Online.OnlineRace"/> holds the setup.</summary>
        public bool online;

        /// <summary>The race shows a recorded ghost and nobody drives.</summary>
        public bool IsReplay => mode == GameMode.TimeTrial && !string.IsNullOrEmpty(replayGhostId);

        public string CurrentTrackId => raceIndex >= 0 && raceIndex < trackIds.Count ? trackIds[raceIndex] : null;
        /// <summary>Empty for the default variant.</summary>
        public string CurrentVariantKey => raceIndex >= 0 && raceIndex < variants.Count ? variants[raceIndex] ?? "" : "";
        /// <summary>0 for the usual laps.</summary>
        public int CurrentRaceLaps => raceIndex >= 0 && raceIndex < raceLaps.Count ? raceLaps[raceIndex] : 0;
        public bool HasNextRace => raceIndex + 1 < trackIds.Count;

        /// <summary>Racers sorted by points. Ties keep the grid order.</summary>
        public IEnumerable<RacerSetup> Standings() => racers.OrderByDescending(r => r.points);

        public void ResetStandings()
        {
            foreach (var r in racers) { r.points = 0; r.totalTime = 0; r.lastPosition = 0; }
            raceIndex = 0;
        }

        /// <summary>Creates a race on the first track with the first character, for testing.</summary>
        public static GameSession CreateQuickRace(ContentRegistry registry, string trackId = null, int opponents = DefaultOpponents)
        {
            var s = new GameSession();
            var chars = registry.All<CharacterDefinition>();
            var tracks = registry.All<TrackDefinition>();
            if (chars.Count == 0 || tracks.Count == 0) return s;
            s.trackIds.Add(trackId ?? tracks[0].Id);
            for (var i = 0; i <= opponents; i++)
            {
                var c = chars[i % chars.Count];
                s.racers.Add(new RacerSetup
                {
                    characterId = c.Id,
                    kartId = registry.DefaultKart(c)?.Id,
                    isHuman = i == 0,
                    playerIndex = i == 0 ? 0 : -1,
                    displayName = c.DisplayName,
                });
            }
            s.ResetStandings();
            return s;
        }
    }
}
