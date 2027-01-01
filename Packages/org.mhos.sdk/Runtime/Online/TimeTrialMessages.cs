using System;
using System.Collections.Generic;

namespace MHK.Online
{
    /// <summary>What the ghost validation found in a reported run. The values have to match the server.</summary>
    public enum FlagReason : byte
    {
        /// <summary>The kart was faster than it can be.</summary>
        Speed = 1,
        Acceleration = 2,
        /// <summary>The kart jumped without a respawn.</summary>
        Teleport = 3,
        /// <summary>The kart was inside a wall.</summary>
        WallClip = 4,
        /// <summary>The kart was in the air without a reason.</summary>
        Flying = 5,
        /// <summary>A lap missed checkpoints or the finish is wrong.</summary>
        Checkpoints = 6,
        /// <summary>The lap times don't match the recorded frames.</summary>
        LapTimes = 7,
        /// <summary>Simulating the recorded inputs again gives another result.</summary>
        Divergence = 8,
        /// <summary>The recorded data contradicts itself.</summary>
        Data = 9,
        Other = 255,
    }

    /// <summary>Encodings shared by the time trial messages and some others.</summary>
    static class TimeTrialWire
    {
        /// <summary>Writes the default date as 0, which means none.</summary>
        public static void Time(WireWriter w, DateTime v) =>
            w.I64(v == default ? 0 : new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)).ToUnixTimeMilliseconds());

        public static DateTime Time(WireReader r)
        {
            var t = r.Time();
            return t.ToUnixTimeMilliseconds() == 0 ? default : t.UtcDateTime;
        }

        public static void U32(WireWriter w, int v)
        {
            if (v < 0) throw new ArgumentOutOfRangeException(nameof(v), "Negative u32.");
            w.U32((uint)v);
        }

        public static int U32(WireReader r)
        {
            var v = r.U32();
            if (v > int.MaxValue) throw new WireFormatException("u32 over 2^31-1.");
            return (int)v;
        }

        public static void U8(WireWriter w, int v)
        {
            if (v < 0 || v > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(v), "Not a u8.");
            w.U8((byte)v);
        }

        public static List<RunEntry> Runs(WireReader r, int max)
        {
            var count = r.ListCount(max, RunEntry.MinBytes);
            var list = new List<RunEntry>(count);
            for (var i = 0; i < count; i++) list.Add(RunEntry.Read(r));
            return list;
        }
    }

    /// <summary>A leaderboard. There is one for every combination of track, variant, engine class, lap count and versions.</summary>
    public sealed class BoardInfo
    {
        public const int MaxTrackId = 96, MaxVariant = 128, MaxList = 200;
        /// <summary>Matches every variant in a <see cref="ListBoardsRequest"/>.</summary>
        public const string AnyVariant = "*";
        internal const int MinBytes = 8 + 1 + 4 + 1 + 1 + 1 + 4 + 4 + 4 + 8;

        public long boardId;
        public string trackId = "";
        /// <summary>Content version of the track variant.</summary>
        public int trackVersion;
        /// <summary>Variant key, empty for the track's default.</summary>
        public string variant = "";
        public int engineClass;
        public int laps;
        public int rulesVersion;
        /// <summary>Number of accounts with a visible run.</summary>
        public int players;
        /// <summary>Fastest visible time in milliseconds, 0 if there is none.</summary>
        public int bestMs;
        /// <summary>Date in UTC, or the default date if there is none.</summary>
        public DateTime lastUpload;

        public void Write(WireWriter w)
        {
            w.I64(boardId);
            w.String(trackId, MaxTrackId);
            w.I32(trackVersion);
            w.String(variant, MaxVariant);
            TimeTrialWire.U8(w, engineClass);
            TimeTrialWire.U8(w, laps);
            w.I32(rulesVersion);
            TimeTrialWire.U32(w, players);
            w.I32(bestMs);
            TimeTrialWire.Time(w, lastUpload);
        }

        public static BoardInfo Read(WireReader r) => new()
        {
            boardId = r.I64(), trackId = r.String(MaxTrackId), trackVersion = r.I32(), variant = r.String(MaxVariant), engineClass = r.U8(),
            laps = r.U8(), rulesVersion = r.I32(), players = TimeTrialWire.U32(r), bestMs = r.I32(), lastUpload = TimeTrialWire.Time(r),
        };
    }

    /// <summary>An uploaded time trial run, with the details of the leaderboard it is on.</summary>
    public sealed class RunEntry
    {
        public const int MaxUsername = 20, MaxCountry = 2, MaxId = 96, MaxGhostId = 32, MaxLaps = 100;
        /// <summary>Username on the runs of deleted accounts. The server does not let players use it.</summary>
        public const string AnonymousName = "Anonymous";
        internal const int MinBytes = 8 + 4 + 8 + 1 + 1 + 4 + 4 + 1 + 1 + 4 + 1 + 1 + 8 + 8 + 4 + 1 + 4 + 8 + 1 + 1 + 4 + 1 + 1 + 4;

        public long runId;
        /// <summary>Rank in the requested list or on the board, 0 if it has none.</summary>
        public int rank;
        public long accountId;
        public string username = "";
        public string country = "";
        public int finishMs;
        public int bestLapMs;
        public int[] lapMs = Array.Empty<int>();
        public string kartId = "";
        public int kartVersion;
        public string characterId = "";
        /// <summary>The id from the ghost file's header.</summary>
        public string ghostId = "";
        /// <summary>Date from the ghost file's header in UTC.</summary>
        public DateTime recorded;
        public DateTime uploaded;
        /// <summary>Number of accounts that reported the run.</summary>
        public int flags;
        /// <summary>Whether the run is hidden. Only moderators and the owner get hidden runs.</summary>
        public bool hidden;
        /// <summary>Size of the ghost file in bytes.</summary>
        public int fileSize;
        public long boardId;
        public string trackId = "";
        public int engineClass;
        public int trackVersion;
        public string variant = "";
        public int laps;
        public int rulesVersion;

        /// <summary>Whether the player deleted their account. There is no profile to show then.</summary>
        public bool Anonymous => username == AnonymousName;

        public void Write(WireWriter w)
        {
            w.I64(runId);
            TimeTrialWire.U32(w, rank);
            w.I64(accountId);
            w.String(username, MaxUsername);
            w.String(country, MaxCountry);
            w.I32(finishMs);
            w.I32(bestLapMs);
            var lapTimes = lapMs ?? Array.Empty<int>();
            w.ListCount(lapTimes.Length, MaxLaps);
            foreach (var l in lapTimes) w.I32(l);
            w.String(kartId, MaxId);
            w.I32(kartVersion);
            w.String(characterId, MaxId);
            w.String(ghostId, MaxGhostId);
            TimeTrialWire.Time(w, recorded);
            TimeTrialWire.Time(w, uploaded);
            TimeTrialWire.U32(w, flags);
            w.Bool(hidden);
            TimeTrialWire.U32(w, fileSize);
            w.I64(boardId);
            w.String(trackId, MaxId);
            TimeTrialWire.U8(w, engineClass);
            w.I32(trackVersion);
            w.String(variant, BoardInfo.MaxVariant);
            TimeTrialWire.U8(w, laps);
            w.I32(rulesVersion);
        }

        public static RunEntry Read(WireReader r)
        {
            var e = new RunEntry
            {
                runId = r.I64(), rank = TimeTrialWire.U32(r), accountId = r.I64(), username = r.String(MaxUsername),
                country = r.String(MaxCountry), finishMs = r.I32(), bestLapMs = r.I32(),
            };
            var laps = new int[r.ListCount(MaxLaps, 4)];
            for (var i = 0; i < laps.Length; i++) laps[i] = r.I32();
            e.lapMs = laps;
            e.kartId = r.String(MaxId);
            e.kartVersion = r.I32();
            e.characterId = r.String(MaxId);
            e.ghostId = r.String(MaxGhostId);
            e.recorded = TimeTrialWire.Time(r);
            e.uploaded = TimeTrialWire.Time(r);
            e.flags = TimeTrialWire.U32(r);
            e.hidden = r.Bool();
            e.fileSize = TimeTrialWire.U32(r);
            e.boardId = r.I64();
            e.trackId = r.String(MaxId);
            e.engineClass = r.U8();
            e.trackVersion = r.I32();
            e.variant = r.String(BoardInfo.MaxVariant);
            e.laps = r.U8();
            e.rulesVersion = r.I32();
            return e;
        }
    }

    /// <summary>Which runs of a leaderboard to list. Empty strings match everything.</summary>
    public sealed class LeaderboardFilter
    {
        public const int MaxContinent = 2;

        /// <summary>Part of the username in any case.</summary>
        public string username = "";
        /// <summary>ISO 3166-1 alpha-2 code.</summary>
        public string country = "";
        /// <summary>Continent code as returned by <see cref="Countries.Continent"/>.</summary>
        public string continent = "";
        public string kartId = "";
        public string characterId = "";
        /// <summary>Also lists hidden runs. The server ignores it unless the player is a moderator.</summary>
        public bool includeHidden;
        /// <summary>Also lists runs that are slower than the player's best one.</summary>
        public bool allRuns;

        public void Write(WireWriter w)
        {
            w.String(username, RunEntry.MaxUsername);
            w.String(country, RunEntry.MaxCountry);
            w.String(continent, MaxContinent);
            w.String(kartId, RunEntry.MaxId);
            w.String(characterId, RunEntry.MaxId);
            w.Bool(includeHidden);
            if (allRuns) w.Bool(true);
        }

        public static LeaderboardFilter Read(WireReader r) => new()
        {
            username = r.String(RunEntry.MaxUsername), country = r.String(RunEntry.MaxCountry), continent = r.String(MaxContinent),
            kartId = r.String(RunEntry.MaxId), characterId = r.String(RunEntry.MaxId), includeHidden = r.Bool(),
            allRuns = r.Remaining > 0 && r.Bool(),
        };
    }

    /// <summary>One page of a leaderboard.</summary>
    public sealed class LeaderboardPage
    {
        public const int MaxLimit = 100;

        /// <summary>Number of runs that match the filter, over all pages.</summary>
        public int total;
        public List<RunEntry> entries = new();
        /// <summary>The logged-in account's best run that matches the filter, null if there is none.</summary>
        public RunEntry mine;

        public static LeaderboardPage Read(WireReader r)
        {
            var p = new LeaderboardPage { total = TimeTrialWire.U32(r), entries = TimeTrialWire.Runs(r, MaxLimit) };
            if (r.Bool()) p.mine = RunEntry.Read(r);
            return p;
        }
    }

    /// <summary>Answer to an upload.</summary>
    public sealed class UploadResult
    {
        /// <summary>The uploaded run. Its rank is 0 if it is not the account's best.</summary>
        public RunEntry run = new();
        public bool personalBest;
        /// <summary>Whether the account had already uploaded this file. The run is then the existing one.</summary>
        public bool duplicate;

        public static UploadResult Read(WireReader r) => new() { run = RunEntry.Read(r), personalBest = r.Bool(), duplicate = r.Bool() };
    }

    /// <summary>One player's report about a run.</summary>
    public sealed class RunReport
    {
        public const int MaxDetail = 512, MaxList = 500;

        public string reporter = "";
        public FlagReason reason;
        /// <summary>Race time of the problem in seconds.</summary>
        public float atSeconds;
        public string detail = "";
        public DateTime created;
        /// <summary>False if the server ignores reports from this player.</summary>
        public bool counted;

        public static RunReport Read(WireReader r) => new()
        {
            reporter = r.String(RunEntry.MaxUsername), reason = (FlagReason)r.U8(), atSeconds = r.F32(), detail = r.String(MaxDetail),
            created = TimeTrialWire.Time(r), counted = r.Bool(),
        };
    }

    /// <summary>An account as moderators see it.</summary>
    public sealed class ModAccountInfo
    {
        public const int MaxReason = 256;

        public Account account = new();
        public bool disabled;
        public string disabledReason = "";
        public int runs;
        public int hiddenRuns;
        public DateTime created;
        public DateTime lastLogin;

        public static ModAccountInfo Read(WireReader r) => new()
        {
            account = Account.Read(r), disabled = r.Bool(), disabledReason = r.String(MaxReason), runs = TimeTrialWire.U32(r),
            hiddenRuns = TimeTrialWire.U32(r), created = TimeTrialWire.Time(r),
            lastLogin = TimeTrialWire.Time(r),
        };
    }

    /// <summary>Why a run is hidden and who hid it.</summary>
    public sealed class RunHiddenInfo
    {
        /// <summary>The default date if the run is not hidden.</summary>
        public DateTime hiddenAt;
        /// <summary>Username of the moderator who hid the run, empty if it was hidden another way.</summary>
        public string moderator = "";
        public string reason = "";
        /// <summary>Whether the player hid the run while deleting the account.</summary>
        public bool deletedByOwner;
        /// <summary>Whether the run is hidden because its account is disabled. The reason is then the account's.</summary>
        public bool accountDisabled;

        public bool Hidden => hiddenAt != default;

        public void Write(WireWriter w)
        {
            TimeTrialWire.Time(w, hiddenAt);
            w.String(moderator, RunEntry.MaxUsername);
            w.String(reason, ModAccountInfo.MaxReason);
            w.Bool(deletedByOwner);
            w.Bool(accountDisabled);
        }

        public static RunHiddenInfo Read(WireReader r) => new()
        {
            hiddenAt = TimeTrialWire.Time(r), moderator = r.String(RunEntry.MaxUsername), reason = r.String(ModAccountInfo.MaxReason),
            deletedByOwner = r.Bool(), accountDisabled = r.Bool(),
        };
    }

    /// <summary>Asks for the leaderboards of a track.</summary>
    public sealed class ListBoardsRequest
    {
        /// <summary>Matches every engine class.</summary>
        public const byte AnyEngineClass = 255;

        public string trackId = "";
        public byte engineClass = AnyEngineClass;
        /// <summary>0 matches every version.</summary>
        public int rulesVersion;
        /// <summary>Variant key, or <see cref="BoardInfo.AnyVariant"/>.</summary>
        public string variant = BoardInfo.AnyVariant;

        public void Write(WireWriter w)
        {
            w.String(trackId, BoardInfo.MaxTrackId);
            w.U8(engineClass);
            w.I32(rulesVersion);
            w.String(variant, BoardInfo.MaxVariant);
        }

        public static ListBoardsRequest Read(WireReader r) => new()
        {
            trackId = r.String(BoardInfo.MaxTrackId), engineClass = r.U8(), rulesVersion = r.I32(), variant = r.String(BoardInfo.MaxVariant),
        };

        public static List<BoardInfo> ReadAnswer(WireReader r)
        {
            var count = r.ListCount(BoardInfo.MaxList, BoardInfo.MinBytes);
            var list = new List<BoardInfo>(count);
            for (var i = 0; i < count; i++) list.Add(BoardInfo.Read(r));
            return list;
        }
    }

    /// <summary>Asks for a page of a leaderboard.</summary>
    public sealed class GetLeaderboardRequest
    {
        public long boardId;
        public int offset;
        /// <summary>From 1 to <see cref="LeaderboardPage.MaxLimit"/>.</summary>
        public ushort limit;
        public LeaderboardFilter filter = new();

        public void Write(WireWriter w)
        {
            w.I64(boardId);
            TimeTrialWire.U32(w, offset);
            w.U16(limit);
            (filter ?? new LeaderboardFilter()).Write(w);
        }

        public static GetLeaderboardRequest Read(WireReader r) => new()
        {
            boardId = r.I64(), offset = TimeTrialWire.U32(r), limit = r.U16(), filter = LeaderboardFilter.Read(r),
        };
    }

    /// <summary>Uploads a complete <c>.mhkghost</c> file.</summary>
    public sealed class UploadRunRequest
    {
        public const int MaxFile = 8 * 1024 * 1024;

        public byte[] file = Array.Empty<byte>();

        public void Write(WireWriter w) => w.Bytes(file, MaxFile);
    }

    /// <summary>A downloaded run and its ghost file.</summary>
    public sealed class DownloadRunResponse
    {
        public RunEntry run = new();
        public byte[] file = Array.Empty<byte>();

        public static DownloadRunResponse Read(WireReader r) => new() { run = RunEntry.Read(r), file = r.Bytes(UploadRunRequest.MaxFile) };
    }

    /// <summary>Reports a suspicious run.</summary>
    public sealed class ReportRunRequest
    {
        public long runId;
        public FlagReason reason;
        public float atSeconds;
        public string detail = "";

        public void Write(WireWriter w)
        {
            w.I64(runId);
            w.U8((byte)reason);
            w.F32(atSeconds);
            w.String(detail, RunReport.MaxDetail);
        }
    }

    /// <summary>Body of the requests that only need the id of a run or account and sometimes a reason.</summary>
    public sealed class IdRequest
    {
        public long id;
        /// <summary>Has to be null for requests without a reason, which leaves the field out.</summary>
        public string reason;

        public void Write(WireWriter w)
        {
            w.I64(id);
            if (reason != null) w.String(reason, ModAccountInfo.MaxReason);
        }
    }

    /// <summary>Asks for a page of the runs that players reported.</summary>
    public sealed class ModListFlaggedRequest
    {
        public int offset;
        public ushort limit;
        public bool includeHidden;

        public void Write(WireWriter w)
        {
            TimeTrialWire.U32(w, offset);
            w.U16(limit);
            w.Bool(includeHidden);
        }

        public static (int total, List<RunEntry> runs) ReadAnswer(WireReader r) => (TimeTrialWire.U32(r), TimeTrialWire.Runs(r, LeaderboardPage.MaxLimit));
    }

    /// <summary>Reads the answers that are plain lists of runs or reports.</summary>
    public static class ListAnswers
    {
        public const int MaxMyRuns = 500;

        public static List<RunEntry> ReadRuns(WireReader r) => TimeTrialWire.Runs(r, MaxMyRuns);

        public static List<RunReport> ReadReports(WireReader r)
        {
            var count = r.ListCount(RunReport.MaxList, 1 + 1 + 4 + 1 + 8 + 1);
            var list = new List<RunReport>(count);
            for (var i = 0; i < count; i++) list.Add(RunReport.Read(r));
            return list;
        }
    }
}
