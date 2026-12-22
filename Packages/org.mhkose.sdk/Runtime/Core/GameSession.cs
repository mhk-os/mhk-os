using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Modding;

namespace MHK.Core
{
    /// <summary>
    /// Race kinds. Last Man Standing is a race of one lap less than there are karts in which the last kart of every lap
    /// is knocked out (<see cref="Race.LastManStandingRules"/>). Keep the numeric values when adding or renaming one.
    /// </summary>
    public enum GameMode { SingleRace = 0, Championship = 1, TimeTrial = 2, Battle = 3, LastManStanding = 4 }

    public enum RacerCollisionMode : byte { On = 0, Off = 1, PowerupStops = 2 }

    /// <summary>
    /// Engine class (50cc, 100cc, 150cc, 200cc, 250cc) and computer driver skill. The values are wire bytes and part of
    /// ghost file names, so keep them when adding or renaming one.
    /// </summary>
    public enum Difficulty { Easy = 0, Medium = 1, Hard = 2, VeryHard = 3, Extreme = 4 }

    /// <summary>One racer of a session: driver, kart, human or computer, and championship standing.</summary>
    [Serializable]
    public class RacerSetup
    {
        public string characterId;
        public string kartId;
        public bool isHuman;
        public int playerIndex = -1;
        public string displayName;

        /// <summary>Championship points (persist across races of a cup).</summary>
        public int points;
        public float totalTime;
        /// <summary>
        /// Place in the session's previous race (1 = won), 0 before its first race. The next race of the session starts
        /// in this order (<see cref="Race.RaceManager"/>), the winner in front.
        /// </summary>
        public int lastPosition;

        /// <summary>Online races: the racer's grid slot (<c>RaceSlot.slot</c>), -1 offline and for local AI.</summary>
        public int onlineSlot = -1;
        /// <summary>Online races: the racer's country (ISO 3166-1 alpha-2, "" unknown) for its name tag.</summary>
        public string country = "";
        /// <summary>Online races: the racer's device (<c>RaceSlot.platform</c>), 0 unknown.</summary>
        public int platform;
        /// <summary>
        /// Cosmetics the driver wears with their colours, purely visual. The player's own from the settings, online
        /// racers' from the race setup. Ids this game does not have are skipped.
        /// </summary>
        public List<Cosmetics.CosmeticChoice> cosmetics = new();
    }

    /// <summary>Everything the Race scene needs to know about the next race(s). Created by the menus, kept by <see cref="GameRoot"/>.</summary>
    [Serializable]
    public class GameSession
    {
        public const int DefaultOpponents = 5;
        /// <summary>Races of a custom championship (a championship without <see cref="cupId"/>) at most.</summary>
        public const int MaxCustomTracks = 35;

        public GameMode mode = GameMode.SingleRace;
        public Difficulty difficulty = Difficulty.Medium;
        public int laps = 3;
        public bool lapsFromTrack = true;
        public bool slipstream;
        public RacerCollisionMode racerCollisions;
        public List<RacerSetup> racers = new();
        public List<string> trackIds = new();
        /// <summary>
        /// Variant key of each race (<see cref="Modding.TrackVariant.Key"/>), parallel to <see cref="trackIds"/>: "" or a
        /// missing entry is the track's default variant. Offline championships pick them when the session is built.
        /// </summary>
        public List<string> variants = new();
        /// <summary>
        /// Laps of each race of a custom championship, parallel to <see cref="trackIds"/>: 0 or a missing entry races the
        /// usual laps (<see cref="MHK.Race.RaceManager.LapsFor"/>).
        /// </summary>
        public List<int> raceLaps = new();
        /// <summary>Championship: the cup raced, empty for a custom championship (the player's own <see cref="trackIds"/>, duplicates allowed).</summary>
        public string cupId;
        public int raceIndex;
        /// <summary>No pickups in time trials or races without any eligible items.</summary>
        public bool powerupsEnabled = true;
        /// <summary>Item eligibility by ID. An empty list uses the whole pool at its normal position weights.</summary>
        public List<PowerupOdds> powerupOdds = new();
        /// <summary>
        /// Ghost karts (<see cref="Karts.Kart.IsGhost"/>, eliminated online racers that drive on) take light powerups
        /// (<see cref="GameConfig.ghostPowerupIds"/>) from item boxes. When false they drive through the boxes and leave
        /// them in place. Online races copy it from the race setup.
        /// </summary>
        public bool ghostItems = true;
        /// <summary>Time trial: race the personal best of the track and engine class (looked up when the race loads).</summary>
        public bool raceOwnBest = true;
        /// <summary>Time trial: ids of further ghosts to race (<see cref="Ghosts.IGhostStore"/>), in the order picked.</summary>
        public List<string> ghostIds = new();
        /// <summary>Time trial replay: id of the ghost to watch, no kart races (<see cref="IsReplay"/>).</summary>
        public string replayGhostId;
        /// <summary>
        /// An online race (<see cref="Online.OnlineRace"/> holds its setup): the grid is <see cref="racers"/> in order,
        /// the server gives GO, finishes and results.
        /// </summary>
        public bool online;

        /// <summary>A time-trial replay: the race shows a recorded ghost instead of racing.</summary>
        public bool IsReplay => mode == GameMode.TimeTrial && !string.IsNullOrEmpty(replayGhostId);

        public string CurrentTrackId => raceIndex >= 0 && raceIndex < trackIds.Count ? trackIds[raceIndex] : null;
        /// <summary>Variant key of the current race, "" for the track's default variant.</summary>
        public string CurrentVariantKey => raceIndex >= 0 && raceIndex < variants.Count ? variants[raceIndex] ?? "" : "";
        /// <summary>Laps set for the current race (<see cref="raceLaps"/>), 0 for the usual laps.</summary>
        public int CurrentRaceLaps => raceIndex >= 0 && raceIndex < raceLaps.Count ? raceLaps[raceIndex] : 0;
        public bool HasNextRace => raceIndex + 1 < trackIds.Count;

        /// <summary>Championship standings: the racers by points, a tie in grid order. The first is the champion.</summary>
        public IEnumerable<RacerSetup> Standings() => racers.OrderByDescending(r => r.points);

        public void ResetStandings()
        {
            foreach (var r in racers) { r.points = 0; r.totalTime = 0; r.lastPosition = 0; }
            raceIndex = 0;
        }

        /// <summary>Builds a default session (first character vs. AI on the first track) for direct play-mode testing.</summary>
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
