using System;
using System.Collections.Generic;

namespace MHK.Online
{
    /// <summary>Order of the players list.</summary>
    public enum PlayerSort : byte
    {
        /// <summary>The latest registration comes first.</summary>
        Newest = 0,
        Name = 1,
    }

    /// <summary>
    /// An account as it appears in player lists. Its playtime is sent separately at the end of the message, because older
    /// servers leave it out.
    /// </summary>
    public sealed class PlayerSummary
    {
        public const int MaxList = 100;
        internal const int MinBytes = 8 + 1 + 1 + 1 + 8 + 8 + 1 + 4 + 4;

        public long accountId;
        public string username = "";
        /// <summary>ISO 3166-1 alpha-2 code, empty if unknown.</summary>
        public string country = "";
        public AccountRole role;
        /// <summary>Registration date in UTC.</summary>
        public DateTime created;
        /// <summary>When the account was last online in UTC, or the default date if never.</summary>
        public DateTime lastActive;
        public bool online;
        /// <summary>Points from all online races.</summary>
        public int score;
        /// <summary>Rank by score from 1, or 0 for an account that is disabled or has no points.</summary>
        public int rank;
        /// <summary>Seconds played on all devices, or -1 if the server did not send it.</summary>
        public long playtime = -1;

        public bool IsModerator => role == AccountRole.Moderator;

        public void Write(WireWriter w)
        {
            w.I64(accountId);
            w.String(username, Account.MaxUsername);
            w.String(country, Account.MaxCountry);
            w.U8((byte)role);
            TimeTrialWire.Time(w, created);
            TimeTrialWire.Time(w, lastActive);
            w.Bool(online);
            TimeTrialWire.U32(w, score);
            TimeTrialWire.U32(w, rank);
        }

        public static PlayerSummary Read(WireReader r) => new()
        {
            accountId = r.I64(), username = r.String(Account.MaxUsername), country = r.String(Account.MaxCountry), role = (AccountRole)r.U8(),
            created = TimeTrialWire.Time(r), lastActive = TimeTrialWire.Time(r), online = r.Bool(), score = TimeTrialWire.U32(r),
            rank = TimeTrialWire.U32(r),
        };

        internal static void WriteList(WireWriter w, List<PlayerSummary> players)
        {
            var count = players?.Count ?? 0;
            w.ListCount(count, MaxList);
            for (var i = 0; i < count; i++) players[i].Write(w);
        }

        internal static List<PlayerSummary> ReadList(WireReader r)
        {
            var count = r.ListCount(MaxList, MinBytes);
            var list = new List<PlayerSummary>(count);
            for (var i = 0; i < count; i++) list.Add(Read(r));
            return list;
        }

        /// <summary>Reads the summaries and their playtimes.</summary>
        internal static List<PlayerSummary> ReadSummaries(WireReader r)
        {
            var list = ReadList(r);
            ReadPlaytimes(r, list, null);
            return list;
        }

        /// <summary>Writes the playtimes of the players and then of <paramref name="mine"/>, unless that is null. This has to come last in a message.</summary>
        internal static void WritePlaytimes(WireWriter w, List<PlayerSummary> players, PlayerSummary mine)
        {
            var count = players?.Count ?? 0;
            w.ListCount(count + (mine != null ? 1 : 0), MaxList + 1);
            for (var i = 0; i < count; i++) w.U64((ulong)Math.Max(0L, players[i].playtime));
            if (mine != null) w.U64((ulong)Math.Max(0L, mine.playtime));
        }

        /// <summary>Leaves every playtime at -1 if the message has none.</summary>
        internal static void ReadPlaytimes(WireReader r, List<PlayerSummary> players, PlayerSummary mine)
        {
            if (r.Remaining == 0) return;
            var count = players?.Count ?? 0;
            var expected = count + (mine != null ? 1 : 0);
            var got = r.ListCount(expected, 8);
            if (got != expected) throw new WireFormatException($"{got} playtimes for {expected} players.");
            for (var i = 0; i < count; i++) players[i].playtime = Seconds(r.U64());
            if (mine != null) mine.playtime = Seconds(r.U64());
        }

        static long Seconds(ulong v) => v > long.MaxValue ? long.MaxValue : (long)v;
    }

    /// <summary>An account's profile. Only moderators get the fields about disabling, hidden runs and flagged runs.</summary>
    public sealed class PlayerProfile
    {
        public PlayerSummary player = new();
        /// <summary>Whether the account appears in the players list.</summary>
        public bool listed;
        public int races;
        public int wins;
        public int podiums;
        /// <summary>Number of visible time trial runs.</summary>
        public int ttRuns;
        /// <summary>Number of leaderboards with a visible run.</summary>
        public int ttBoards;
        /// <summary>Best rank on any leaderboard, 0 if there is none.</summary>
        public int ttBestRank;
        public bool disabled;
        public string disabledReason = "";
        public int hiddenRuns;
        public int flaggedRuns;

        public void Write(WireWriter w)
        {
            player.Write(w);
            w.Bool(listed);
            TimeTrialWire.U32(w, races);
            TimeTrialWire.U32(w, wins);
            TimeTrialWire.U32(w, podiums);
            TimeTrialWire.U32(w, ttRuns);
            TimeTrialWire.U32(w, ttBoards);
            TimeTrialWire.U32(w, ttBestRank);
            w.Bool(disabled);
            w.String(disabledReason, ModAccountInfo.MaxReason);
            TimeTrialWire.U32(w, hiddenRuns);
            TimeTrialWire.U32(w, flaggedRuns);
            PlayerSummary.WritePlaytimes(w, null, player);
        }

        public static PlayerProfile Read(WireReader r)
        {
            var p = new PlayerProfile
            {
                player = PlayerSummary.Read(r), listed = r.Bool(), races = TimeTrialWire.U32(r), wins = TimeTrialWire.U32(r),
                podiums = TimeTrialWire.U32(r), ttRuns = TimeTrialWire.U32(r), ttBoards = TimeTrialWire.U32(r), ttBestRank = TimeTrialWire.U32(r),
                disabled = r.Bool(), disabledReason = r.String(ModAccountInfo.MaxReason),
                hiddenRuns = TimeTrialWire.U32(r), flaggedRuns = TimeTrialWire.U32(r),
            };
            PlayerSummary.ReadPlaytimes(r, null, p.player);
            return p;
        }
    }

    /// <summary>One page of the players list or the score ranking.</summary>
    public sealed class PlayerPage
    {
        /// <summary>Number of players that match the search, over all pages.</summary>
        public int total;
        public List<PlayerSummary> players = new();
        /// <summary>The logged-in account in the score ranking, null if it has no rank.</summary>
        public PlayerSummary mine;

        /// <summary>Reads an answer to ListPlayers.</summary>
        public static PlayerPage Read(WireReader r)
        {
            var p = new PlayerPage { total = TimeTrialWire.U32(r), players = PlayerSummary.ReadList(r) };
            PlayerSummary.ReadPlaytimes(r, p.players, null);
            return p;
        }

        /// <summary>Reads an answer to ScoreLeaderboard, which also has the player's own row.</summary>
        public static PlayerPage ReadRanked(WireReader r)
        {
            var p = new PlayerPage { total = TimeTrialWire.U32(r), players = PlayerSummary.ReadList(r) };
            if (r.Bool()) p.mine = PlayerSummary.Read(r);
            PlayerSummary.ReadPlaytimes(r, p.players, p.mine);
            return p;
        }

        public void Write(WireWriter w, bool ranked)
        {
            TimeTrialWire.U32(w, total);
            PlayerSummary.WriteList(w, players);
            if (ranked)
            {
                w.Bool(mine != null);
                mine?.Write(w);
            }
            PlayerSummary.WritePlaytimes(w, players, ranked ? mine : null);
        }
    }

    /// <summary>Asks for a page of the players list or the score ranking.</summary>
    public sealed class PlayerListRequest
    {
        public int offset;
        /// <summary>From 1 to <see cref="PlayerSummary.MaxList"/>.</summary>
        public ushort limit;
        /// <summary>Part of the username in any case, empty for all players.</summary>
        public string search = "";
        /// <summary>Has to be null for ScoreLeaderboard and set for ListPlayers.</summary>
        public PlayerSort? sort;

        public void Write(WireWriter w)
        {
            TimeTrialWire.U32(w, offset);
            w.U16(limit);
            w.String(search, Account.MaxUsername);
            if (sort.HasValue) w.U8((byte)sort.Value);
        }
    }

    /// <summary>Asks for the summaries of these accounts. The answer leaves out unknown ids and can have any order.</summary>
    public sealed class GetProfilesRequest
    {
        public List<long> ids = new();

        public void Write(WireWriter w)
        {
            w.ListCount(ids.Count, PlayerSummary.MaxList);
            foreach (var id in ids) w.I64(id);
        }
    }

    /// <summary>Asks for a page of an account's runs or of a board's hidden runs.</summary>
    public sealed class IdPageRequest
    {
        public long id;
        public int offset;
        /// <summary>From 1 to <see cref="LeaderboardPage.MaxLimit"/>.</summary>
        public ushort limit;

        public void Write(WireWriter w)
        {
            w.I64(id);
            TimeTrialWire.U32(w, offset);
            w.U16(limit);
        }
    }
}
