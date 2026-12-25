namespace MHK.Achievements
{
    /// <summary>The player's stats that achievements can use. They are saved on the device and synced to the account.</summary>
    public static class AchievementStats
    {
        /// <summary>Counts finished races. Time trials and battles don't count.</summary>
        public const string RacesFinished = "races.finished";
        /// <summary>Counts races finished in the top 3 with at least 4 racers.</summary>
        public const string RacesTop3 = "races.top3";
        /// <summary>Counts races won against at least one opponent.</summary>
        public const string RacesWon = "races.won";
        /// <summary>Counts races and time trials finished in under 2 minutes.</summary>
        public const string RacesUnder2Min = "races.under2min";
        /// <summary>Counts the metres driven.</summary>
        public const string DistanceMetres = "distance.m";
        /// <summary>Counts how often players hit their own hazards.</summary>
        public const string OwnTraps = "traps.own";
        /// <summary>Counts championships with every race won.</summary>
        public const string PerfectChampionships = "championships.perfect";
        /// <summary>Counts battles won against at least one opponent.</summary>
        public const string BattlesWon = "battles.won";
        /// <summary>Counts online races won against other players.</summary>
        public const string OnlineRacesWon = "races.online.won";
        /// <summary>Counts uploaded time trial runs.</summary>
        public const string TimeTrialsUploaded = "timetrials.uploaded";
        /// <summary>Counts the seconds the game was in the foreground, including menus.</summary>
        public const string PlaytimeSeconds = "playtime.s";
        /// <summary>Counts Last Man Standing races won.</summary>
        public const string LastManStandingWon = "lms.won";
        /// <summary>Counts races won without using a powerup.</summary>
        public const string RacesWonUnarmed = "races.won.unarmed";
        /// <summary>Counts races won by less than a quarter of a second.</summary>
        public const string PhotoFinishes = "races.photo";
        /// <summary>Counts races finished last with at least 4 racers.</summary>
        public const string RacesLast = "races.last";
        /// <summary>Highest speed in km/h on the ground.</summary>
        public const string TopSpeedKmh = "speed.kmh";
        /// <summary>Most hits taken in a row, each within 3 seconds of the one before.</summary>
        public const string HitsTakenInARow = "hits.taken.row";
        /// <summary>Most item hits in a row on the same kart within 10 seconds.</summary>
        public const string HitsDealtInARow = "hits.dealt.row";
        /// <summary>Counts hits on an opponent with the powerup it last used on the player.</summary>
        public const string Paybacks = "hits.payback";
        /// <summary>Becomes 1 once the player has worn the cape and the top hat in white.</summary>
        public const string MoorhuhnJackson = "outfit.jackson";
        /// <summary>Set of the tracks and arenas the player has finished.</summary>
        public const string TracksFinished = "tracks.finished";
        /// <summary>Set of the championships with every race won.</summary>
        public const string PerfectCups = "cups.perfect";

        internal const int MaxStatLength = 64;
        internal const int MaxItemLength = 96;

        /// <summary>Most karts hit by a single use of a powerup.</summary>
        public static string PowerupHits(string powerupId) => "use." + powerupId + ".hits";

        /// <summary>Counts the metres flown while a powerup's status effect was active.</summary>
        public static string FlightMetres(string effectId) => "flight." + effectId + ".m";

        /// <summary>Counts attacks with a powerup that failed because the player raised a shield in time.</summary>
        public static string LateShields(string powerupId) => "use." + powerupId + ".shielded";

        public static void Add(string stat, long delta = 1)
        {
            if (delta > 0 && Valid(stat, MaxStatLength)) Achievements.AddCounter(stat, delta);
        }

        /// <summary>Only changes the stat when the value is higher.</summary>
        public static void Max(string stat, long value)
        {
            if (value > 0 && Valid(stat, MaxStatLength)) Achievements.RaiseMaximum(stat, value);
        }

        /// <summary>Adds a content id to a set.</summary>
        public static void Collect(string stat, string item)
        {
            if (Valid(stat, MaxStatLength) && Valid(item, MaxItemLength)) Achievements.CollectItem(stat, item);
        }

        /// <summary>Ids can hold ASCII letters and digits as well as _ . and -</summary>
        internal static bool IsValidId(string id, int max)
        {
            if (string.IsNullOrEmpty(id) || id.Length > max) return false;
            foreach (var c in id)
                if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '.' or '-')) return false;
            return true;
        }

        static bool Valid(string id, int max)
        {
            if (IsValidId(id, max)) return true;
            UnityEngine.Debug.LogWarning($"[Achievements] Ignored the invalid stat or item id '{id}' (1-{max} characters of A-Z, a-z, 0-9, '_', '.', '-').");
            return false;
        }
    }
}
