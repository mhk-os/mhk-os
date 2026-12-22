using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;

namespace MHK.Online
{
    /// <summary>Request types of content agreement and lobbies (docs/protocol.md, multiplayer). All need a login.</summary>
    public static class LobbyMessageType
    {
        /// <summary><see cref="ContentHelloRequest"/> → <see cref="ContentHelloAnswer"/>.</summary>
        public const ushort ContentHello = 256;
        /// <summary>list of <see cref="PackManifest"/> → empty: the manifests ContentHello asked for.</summary>
        public const ushort ContentManifests = 257;
        /// <summary>Empty → list of <see cref="LobbySummary"/> (public instances of every category).</summary>
        public const ushort ListLobbies = 258;
        /// <summary>lobbyId u64, code string → <see cref="LobbyState"/>.</summary>
        public const ushort JoinLobby = 259;
        /// <summary>category u8 → <see cref="LobbyState"/>.</summary>
        public const ushort QuickJoin = 260;
        /// <summary><see cref="RoomSettings"/> → <see cref="LobbyState"/>.</summary>
        public const ushort CreateRoom = 261;
        /// <summary><see cref="RoomSettings"/> → empty (owner, Waiting only).</summary>
        public const ushort UpdateRoom = 262;
        public const ushort LeaveLobby = 263;
        /// <summary>characterId, kartId → empty.</summary>
        public const ushort SetLoadout = 264;
        public const ushort SetReady = 265;
        /// <summary>trackId ("" = Random), variant (<see cref="Modding.TrackVariant.Key"/>) → empty.</summary>
        public const ushort Vote = 266;
        /// <summary>trackId, variant (owner pick; the next track of a running set list or cup; else "") → empty.</summary>
        public const ushort StartRace = 267;
        public const ushort EndRaceEarly = 268;
        /// <summary>accountId u64, reason string → empty.</summary>
        public const ushort KickMember = 269;
        /// <summary>cupId, trackIds (the cup's tracks in race order) → empty: the owner of an owner-pick race room starts a cup as the next set.</summary>
        public const ushort StartCup = 270;
        public const ushort Spectate = 271;
    }

    /// <summary>Push types of lobbies and the race results (their own numbering, see <see cref="PushType"/>).</summary>
    public static class LobbyPushType
    {
        /// <summary><see cref="LobbyState"/> after every change.</summary>
        public const ushort LobbyState = 256;
        /// <summary><see cref="LobbyLeftPush"/>: no longer in the lobby.</summary>
        public const ushort LobbyLeft = 257;
        /// <summary>username: someone waits while this player races alone against AI.</summary>
        public const ushort SoloRaceJoinWaiting = 258;
        /// <summary><see cref="RaceResults"/>.</summary>
        public const ushort RaceResults = 523;
    }

    /// <summary>Kind of a pack manifest item (u8).</summary>
    public enum ContentKind : byte
    {
        /// <summary>A track with the circuit layout.</summary>
        RaceTrack = 1,
        Kart = 2,
        Character = 3,
        Powerup = 4,
        StatusEffect = 5,
        Cup = 6,
        /// <summary>A track with the arena layout.</summary>
        Arena = 7,
        /// <summary>A track with the arena layout that also hosts races (race track and arena at once).</summary>
        RaceableArena = 8,
        Overlay = 9,
        Option = 10,
        Modifier = 11,
    }

    /// <summary>RoomSettings.mode and LobbySummary.mode (u8).</summary>
    public enum RoomMode : byte
    {
        RaceSet = 0,
        BattleSet = 1,
        /// <summary>The races of one cup.</summary>
        Championship = 2,
        /// <summary>Last Man Standing races on race tracks, a kart knocked out every lap.</summary>
        LastManStandingSet = 3,
    }

    /// <summary>LobbySummary.phase (u8).</summary>
    public enum LobbyPhase : byte
    {
        Waiting = 0,
        Voting = 1,
        Loading = 2,
        Countdown = 3,
        Racing = 4,
        Results = 5,
        SetResults = 6,
    }

    /// <summary>How a racer's race ended (RaceResultRow.outcome, PlayerLeftRace.outcome; u8).</summary>
    public enum RaceOutcome : byte
    {
        Finished = 0,
        Dnf = 1,
        Left = 2,
        KickedModerator = 4,
        /// <summary>Content or race data differed from the other racers'.</summary>
        Desync = 5,
    }

    /// <summary>Why the player is no longer in a lobby (LobbyLeft.reason, u8).</summary>
    public enum LobbyLeftReason : byte
    {
        Left = 0,
        KickedByOwner = 1,
        KickedByModerator = 2,
        Closed = 3,
    }

    /// <summary>Limits of the lobby structures (bytes for strings, items for lists).</summary>
    public static class LobbyLimits
    {
        public const int PackId = 64, Commit = 40, ContentId = 96, AnnouncedPacks = 64, Variant = 128;
        public const int Release = 96, Issues = 256, Issue = 512;
        public const int ManifestItems = 4096, RoomName = 32, LobbyName = 64, RoomPacks = 32;
        public const int Lobbies = 500, Members = 50, Code = 8, RaceRows = 50, KickReason = 256, Message = 256;
        public const int ItemOdds = 64, Username = 20, Country = 2, Laps = 100, AiDrivers = 49, TrackIds = 35;
        public const int MinPlayers = 2, MaxPlayers = 50, MaxRacesPerSet = 16;
        /// <summary>Tracks of a cup the room owner starts (<see cref="LobbyMessageType.StartCup"/>, <see cref="LobbyState.cupTrackIds"/>): at most a set.</summary>
        public const int CupTracks = MaxRacesPerSet;
    }

    /// <summary>Encoding helpers of the lobby structures.</summary>
    static class LobbyWire
    {
        public static void RacerCollisions(WireWriter w, RacerCollisionMode mode)
        {
            if (mode == RacerCollisionMode.On) return;
            w.U8(10);
            w.U8((byte)mode);
        }

        public static RacerCollisionMode RacerCollisions(WireReader r)
        {
            if (r.Remaining == 0 || r.U8() != 10) return RacerCollisionMode.On;
            var mode = r.U8();
            if (mode > (byte)RacerCollisionMode.PowerupStops) throw new WireFormatException("Invalid racer collision mode.");
            return (RacerCollisionMode)mode;
        }

        /// <summary><paramref name="s"/> cut to at most <paramref name="maxBytes"/> UTF-8 bytes without splitting a character.</summary>
        public static string Clip(string s, int maxBytes)
        {
            s ??= "";
            var bytes = 0;
            for (var i = 0; i < s.Length; i++)
            {
                var pair = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]);
                var size = pair ? 4 : s[i] < 0x80 ? 1 : s[i] < 0x800 ? 2 : 3;
                if (bytes + size > maxBytes) return s.Substring(0, i);
                bytes += size;
                if (pair) i++;
            }
            return s;
        }

        public static void Strings(WireWriter w, IReadOnlyList<string> list, int maxCount, int maxBytes)
        {
            var count = list?.Count ?? 0;
            w.ListCount(count, maxCount);
            for (var i = 0; i < count; i++) w.String(list[i], maxBytes);
        }

        public static List<string> Strings(WireReader r, int maxCount, int maxBytes)
        {
            var count = r.ListCount(maxCount);
            var list = new List<string>(count);
            for (var i = 0; i < count; i++) list.Add(r.String(maxBytes));
            return list;
        }

        public static void Odds(WireWriter w, IReadOnlyList<PowerupOdds> odds)
        {
            var count = odds?.Count ?? 0;
            w.ListCount(count, LobbyLimits.ItemOdds);
            for (var i = 0; i < count; i++)
            {
                var item = odds[i];
                w.String(item.id, LobbyLimits.ContentId);
                w.F32(item.Enabled ? 100f : 0f);
            }
        }

        public static List<PowerupOdds> Odds(WireReader r)
        {
            var count = r.ListCount(LobbyLimits.ItemOdds, 1 + 4);
            var list = new List<PowerupOdds>(count);
            for (var i = 0; i < count; i++) list.Add(new PowerupOdds(r.String(LobbyLimits.ContentId), r.F32()));
            return list;
        }

        public static void Rows(WireWriter w, IReadOnlyList<RaceResultRow> rows, int max)
        {
            var count = rows?.Count ?? 0;
            w.ListCount(count, max);
            for (var i = 0; i < count; i++) rows[i].Write(w);
        }

        public static List<RaceResultRow> Rows(WireReader r, int max)
        {
            var count = r.ListCount(max, RaceResultRow.MinBytes);
            var list = new List<RaceResultRow>(count);
            for (var i = 0; i < count; i++) list.Add(RaceResultRow.Read(r));
            return list;
        }
    }

    /// <summary>One announced pack of ContentHello.</summary>
    public sealed class PackRef
    {
        public string packId = "";
        /// <summary><c>ContentPack.version</c>.</summary>
        public string commit = "";

        public void Write(WireWriter w)
        {
            w.String(packId, LobbyLimits.PackId);
            w.String(commit, LobbyLimits.Commit);
        }

        public static PackRef Read(WireReader r) => new() { packId = r.String(LobbyLimits.PackId), commit = r.String(LobbyLimits.Commit) };
    }

    public sealed class GameplayPack
    {
        public string packId, release, commit;
        public int version;
        public readonly List<GameplayDependency> requires = new();
        public readonly List<(string track, string option, string overlay, bool isDefault)> bindings = new();

        internal void Write(WireWriter w)
        {
            w.String(packId, LobbyLimits.PackId);
            w.I32(version);
            w.String(release ?? "", LobbyLimits.Release);
            w.String(commit ?? "", LobbyLimits.Commit);
            WriteVersions(w, requires);
            w.ListCount(bindings.Count, LobbyLimits.ManifestItems);
            foreach (var (track, option, overlay, isDefault) in bindings)
            {
                w.String(track, LobbyLimits.ContentId);
                w.String(option, LobbyLimits.ContentId);
                w.String(overlay, LobbyLimits.ContentId);
                w.Bool(isDefault);
            }
        }

        internal static void WriteVersions(WireWriter w, List<GameplayDependency> versions)
        {
            w.ListCount(versions.Count, LobbyLimits.AnnouncedPacks);
            foreach (var dep in versions)
            {
                w.String(dep.packId, LobbyLimits.PackId);
                w.I32(dep.version);
            }
        }
    }

    /// <summary>ContentHello announces gameplay versions separately from cache keys.</summary>
    public sealed class ContentHelloRequest
    {
        public int rulesVersion;
        public List<PackRef> packs = new();
        public List<GameplayPack> gameplay;
        public string problem;

        public void Write(WireWriter w)
        {
            w.I32(rulesVersion);
            w.ListCount(packs.Count, LobbyLimits.AnnouncedPacks);
            foreach (var p in packs) p.Write(w);
            if (gameplay == null) return;
            w.U8(10);
            w.ListCount(gameplay.Count, LobbyLimits.AnnouncedPacks);
            foreach (var p in gameplay) p.Write(w);
            w.String(LobbyWire.Clip(problem, LobbyLimits.Issue), LobbyLimits.Issue);
        }
    }

    /// <summary>Answer of ContentHello.</summary>
    public sealed class ContentHelloAnswer
    {
        /// <summary>Ids of the packs whose manifest the server wants (ContentManifests).</summary>
        public List<string> missing = new();

        public static ContentHelloAnswer Read(WireReader r) => new() { missing = LobbyWire.Strings(r, LobbyLimits.AnnouncedPacks, LobbyLimits.PackId) };
    }

    /// <summary>One item of a pack manifest: a content definition the pack registers and its content version.</summary>
    public readonly struct ManifestItem
    {
        public readonly ContentKind kind;
        public readonly string id;
        /// <summary><c>contentVersion</c> of tracks, arenas and karts, 0 for the other kinds.</summary>
        public readonly int version;

        public ManifestItem(ContentKind kind, string id, int version)
        {
            this.kind = kind;
            this.id = id;
            this.version = version;
        }
    }

    /// <summary>The gameplay content of one pack version (ContentManifests).</summary>
    public sealed class PackManifest
    {
        public readonly GameplayPack gameplay = new();
        public bool hasGameplay;
        public string packId = "";
        public string commit = "";
        public int rulesVersion;
        public List<ManifestItem> items = new();

        public void Write(WireWriter w)
        {
            w.String(packId, LobbyLimits.PackId);
            w.String(commit, LobbyLimits.Commit);
            w.I32(rulesVersion);
            WriteItems(w);
        }

        internal void WriteItems(WireWriter w)
        {
            w.ListCount(items.Count, LobbyLimits.ManifestItems);
            foreach (var item in items)
            {
                w.U8((byte)item.kind);
                w.String(item.id, LobbyLimits.ContentId);
                w.I32(item.version);
            }
        }

        public static void WriteList(WireWriter w, IReadOnlyList<PackManifest> manifests)
        {
            w.ListCount(manifests.Count, LobbyLimits.AnnouncedPacks);
            for (var i = 0; i < manifests.Count; i++) manifests[i].Write(w);
        }
    }

    /// <summary>
    /// Settings of a private room (also the effective settings of a public lobby). Serializable: the Create room screen
    /// keeps the last ones in the user settings. Field names are JSON keys: never rename them.
    /// </summary>
    [Serializable]
    public sealed class RoomSettings
    {
        public string name = "";
        public RoomMode mode = RoomMode.RaceSet;
        public List<string> packs = new();
        /// <summary>0-4 (<see cref="Difficulty"/>).</summary>
        public int engineClass = (int)Difficulty.Medium;
        /// <summary>0 = each track's default, else 1-100.</summary>
        public int laps;
        public bool items = true;
        /// <summary>Empty = standard pool. Otherwise positive entries enable their usual position-dependent weights.</summary>
        public List<PowerupOdds> itemOdds = new();
        /// <summary>Most AI karts in a race (0 = none, at most <see cref="maxPlayers"/> - 1): humans + min(maxAi, maxPlayers - humans) race.</summary>
        public int maxAi = DefaultMaxPlayers - 1;
        public int maxPlayers = DefaultMaxPlayers;
        /// <summary>0 owner picks, 1 vote.</summary>
        public int trackPick = 1;
        public int racesPerSet = 4;
        /// <summary>Championship with a cup; "" with a custom track list.</summary>
        public string cupId = "";
        /// <summary>Championship without a cup: the tracks in race order (1-35, duplicates allowed); empty otherwise.</summary>
        public List<string> trackIds = new();
        /// <summary>Seconds a race goes on after the first kart finished (10-300).</summary>
        public int finishWait = DefaultFinishWait;
        /// <summary>Once the first kart finished, every other kart finishes the next time it crosses the line (lapped karts with fewer laps).</summary>
        public bool endAtLine;
        /// <summary>Eliminated racers (battles, Last Man Standing) pick up light powerups, else they drive through item boxes.</summary>
        public bool ghostItems = true;
        /// <summary>Driving behind another kart can earn a speed boost.</summary>
        public bool slipstream;
        public RacerCollisionMode racerCollisions;

        /// <summary>Room size the Create room screen starts with.</summary>
        public const int DefaultMaxPlayers = 10;
        /// <summary><see cref="finishWait"/> of new rooms (the fixed wait of earlier versions).</summary>
        public const int DefaultFinishWait = 30;
        public const int MinFinishWait = 10, MaxFinishWait = 300;

        public bool OwnerPicks => trackPick == 0;

        /// <summary>A championship over <see cref="trackIds"/> instead of a cup.</summary>
        public bool CustomTracks => mode == RoomMode.Championship && string.IsNullOrEmpty(cupId);

        public RoomSettings Clone()
        {
            var c = (RoomSettings)MemberwiseClone();
            c.packs = new List<string>(packs ?? new List<string>());
            c.itemOdds = new List<PowerupOdds>(itemOdds ?? new List<PowerupOdds>());
            c.trackIds = new List<string>(trackIds ?? new List<string>());
            return c;
        }

        public void Write(WireWriter w)
        {
            WriteFields(w);
            WriteCollisions(w);
        }

        internal void WriteCollisions(WireWriter w) => LobbyWire.RacerCollisions(w, racerCollisions);

        internal void WriteFields(WireWriter w)
        {
            w.String(name, LobbyLimits.RoomName);
            w.U8((byte)mode);
            LobbyWire.Strings(w, packs, LobbyLimits.RoomPacks, LobbyLimits.PackId);
            TimeTrialWire.U8(w, engineClass);
            TimeTrialWire.U8(w, laps);
            w.Bool(items);
            LobbyWire.Odds(w, itemOdds);
            TimeTrialWire.U8(w, maxAi);
            TimeTrialWire.U8(w, maxPlayers);
            TimeTrialWire.U8(w, trackPick);
            TimeTrialWire.U8(w, racesPerSet);
            w.String(cupId, LobbyLimits.ContentId);
            LobbyWire.Strings(w, trackIds, LobbyLimits.TrackIds, LobbyLimits.ContentId);
            w.U16((ushort)Math.Clamp(finishWait, 0, ushort.MaxValue));
            w.Bool(endAtLine);
            w.Bool(ghostItems);
            w.Bool(slipstream);
        }

        public static RoomSettings Read(WireReader r)
        {
            var settings = ReadFields(r);
            settings.racerCollisions = LobbyWire.RacerCollisions(r);
            return settings;
        }

        internal static RoomSettings ReadFields(WireReader r) => new()
        {
            name = r.String(LobbyLimits.RoomName), mode = (RoomMode)r.U8(), packs = LobbyWire.Strings(r, LobbyLimits.RoomPacks, LobbyLimits.PackId),
            engineClass = r.U8(), laps = r.U8(), items = r.Bool(), itemOdds = LobbyWire.Odds(r),
            maxAi = r.U8(), maxPlayers = r.U8(), trackPick = r.U8(), racesPerSet = r.U8(), cupId = r.String(LobbyLimits.ContentId),
            trackIds = LobbyWire.Strings(r, LobbyLimits.TrackIds, LobbyLimits.ContentId), finishWait = r.U16(), endAtLine = r.Bool(), ghostItems = r.Bool(),
            slipstream = r.Bool(),
        };
    }

    /// <summary>A lobby as listed (public instances) and in <see cref="LobbyState"/>.</summary>
    public sealed class LobbySummary
    {
        // u64 u8 u8 u16, empty name, u8 bool, empty packs, u8 u8 u8 i32 u8 u8 u8 u8.
        internal const int MinBytes = 8 + 1 + 1 + 2 + 1 + 1 + 1 + 1 + 1 + 1 + 4 + 1 + 1 + 1 + 1;

        public long lobbyId;
        /// <summary>False: a private room.</summary>
        public bool isPublic;
        /// <summary>Public category (1-10), 0 for private rooms.</summary>
        public int category;
        /// <summary>Number within the category (#1, #2, ...).</summary>
        public int instance;
        public string name = "";
        public RoomMode mode;
        public List<string> packs = new();
        /// <summary>Humans in the lobby.</summary>
        public int players;
        public int maxPlayers;
        public LobbyPhase phase;
        public bool RaceInProgress => phase is LobbyPhase.Loading or LobbyPhase.Countdown or LobbyPhase.Racing;
        public int rulesVersion;
        /// <summary>0-4 (<see cref="Difficulty"/>).</summary>
        public int engineClass;
        /// <summary>Race of the running set (1-based), 0 when no set runs.</summary>
        public int setRace;
        /// <summary>Races per set.</summary>
        public int setSize;
        /// <summary>Most AI karts in a race (<see cref="RoomSettings.maxAi"/>), 0 = no AI.</summary>
        public int maxAi;

        public void Write(WireWriter w)
        {
            w.I64(lobbyId);
            w.U8(isPublic ? (byte)0 : (byte)1);
            TimeTrialWire.U8(w, category);
            w.U16((ushort)instance);
            w.String(name, LobbyLimits.LobbyName);
            w.U8((byte)mode);
            LobbyWire.Strings(w, packs, LobbyLimits.RoomPacks, LobbyLimits.PackId);
            TimeTrialWire.U8(w, players);
            TimeTrialWire.U8(w, maxPlayers);
            w.U8((byte)phase);
            w.I32(rulesVersion);
            TimeTrialWire.U8(w, engineClass);
            TimeTrialWire.U8(w, setRace);
            TimeTrialWire.U8(w, setSize);
            TimeTrialWire.U8(w, maxAi);
        }

        public static LobbySummary Read(WireReader r) => new()
        {
            lobbyId = r.I64(), isPublic = r.U8() == 0, category = r.U8(), instance = r.U16(), name = r.String(LobbyLimits.LobbyName),
            mode = (RoomMode)r.U8(), packs = LobbyWire.Strings(r, LobbyLimits.RoomPacks, LobbyLimits.PackId),
            players = r.U8(), maxPlayers = r.U8(), phase = (LobbyPhase)r.U8(), rulesVersion = r.I32(), engineClass = r.U8(), setRace = r.U8(),
            setSize = r.U8(), maxAi = r.U8(),
        };

        public static List<LobbySummary> ReadList(WireReader r)
        {
            var count = r.ListCount(LobbyLimits.Lobbies, MinBytes);
            var list = new List<LobbySummary>(count);
            for (var i = 0; i < count; i++) list.Add(Read(r));
            return list;
        }
    }

    /// <summary>A player in a lobby.</summary>
    public sealed class LobbyMember
    {
        // u64, 4 empty strings, 5 bools, u16 i32 i64 u8.
        internal const int MinBytes = 8 + 4 + 5 + 2 + 4 + 8 + 1;

        public long accountId;
        public string username = "";
        public string country = "";
        /// <summary>"" = not chosen.</summary>
        public string characterId = "";
        public string kartId = "";
        /// <summary>Private rooms.</summary>
        public bool ready;
        public bool spectating, blocked;
        public bool Participating => !spectating && !blocked;
        public bool owner;
        public bool moderator;
        /// <summary>Racing in the current race (false while a race runs: waiting for the next one).</summary>
        public bool inRace;
        /// <summary>0 = unknown.</summary>
        public int pingMs;
        public int setPoints;
        /// <summary>Unix milliseconds.</summary>
        public long joined;
        /// <summary>The member's device: 0 unknown, 1 Windows, 2 macOS, 3 Linux, 4 Android, 5 iOS.</summary>
        public int platform;

        public bool HasLoadout => !string.IsNullOrEmpty(characterId) && !string.IsNullOrEmpty(kartId);

        public void Write(WireWriter w)
        {
            w.I64(accountId);
            w.String(username, LobbyLimits.Username);
            w.String(country, LobbyLimits.Country);
            w.String(characterId, LobbyLimits.ContentId);
            w.String(kartId, LobbyLimits.ContentId);
            w.Bool(ready);
            w.Bool(owner);
            w.Bool(moderator);
            w.Bool(inRace);
            w.U16((ushort)pingMs);
            w.I32(setPoints);
            w.I64(joined);
            w.U8((byte)platform);
        }

        public static LobbyMember Read(WireReader r) => new()
        {
            accountId = r.I64(), username = r.String(LobbyLimits.Username), country = r.String(LobbyLimits.Country),
            characterId = r.String(LobbyLimits.ContentId), kartId = r.String(LobbyLimits.ContentId), ready = r.Bool(), owner = r.Bool(),
            moderator = r.Bool(), inRace = r.Bool(), pingMs = r.U16(), setPoints = r.I32(), joined = r.I64(), platform = r.U8(),
        };
    }

    /// <summary>One racer's line of a race result.</summary>
    public sealed class RaceResultRow
    {
        // u8 u64, empty name, u8 i32 i32 i32 u8 bool, empty character, u8.
        internal const int MinBytes = 1 + 8 + 1 + 1 + 4 + 4 + 4 + 1 + 1 + 1 + 1;

        public int slot;
        /// <summary>0 for AI.</summary>
        public long accountId;
        /// <summary>"" for AI (shown with the character's name).</summary>
        public string username = "";
        /// <summary>1-based.</summary>
        public int position;
        /// <summary>0 = DNF.</summary>
        public int finishMs;
        public int points;
        public int setPoints;
        public RaceOutcome outcome;
        public bool ai;
        public string characterId = "";
        /// <summary>Whole laps this finisher was behind the winner when it finished at the line (end at the line), 0 otherwise.</summary>
        public int lapsDown;

        public void Write(WireWriter w)
        {
            TimeTrialWire.U8(w, slot);
            w.I64(accountId);
            w.String(username, LobbyLimits.Username);
            TimeTrialWire.U8(w, position);
            w.I32(finishMs);
            w.I32(points);
            w.I32(setPoints);
            w.U8((byte)outcome);
            w.Bool(ai);
            w.String(characterId, LobbyLimits.ContentId);
            TimeTrialWire.U8(w, lapsDown);
        }

        public static RaceResultRow Read(WireReader r) => new()
        {
            slot = r.U8(), accountId = r.I64(), username = r.String(LobbyLimits.Username), position = r.U8(), finishMs = r.I32(),
            points = r.I32(), setPoints = r.I32(), outcome = (RaceOutcome)r.U8(), ai = r.Bool(), characterId = r.String(LobbyLimits.ContentId),
            lapsDown = r.U8(),
        };
    }

    /// <summary>A member's track vote ("" = Random) and its variant key.</summary>
    public readonly struct LobbyVote
    {
        public readonly long accountId;
        public readonly string trackId;
        public readonly string variant;

        public LobbyVote(long accountId, string trackId, string variant)
        {
            this.accountId = accountId;
            this.trackId = trackId ?? "";
            this.variant = variant ?? "";
        }
    }

    /// <summary>One AI driver of the lobby's current set (<see cref="LobbyState.aiDrivers"/>): the same drivers race every race of a set.</summary>
    public sealed class AiDriver
    {
        public string characterId = "";
        public string kartId = "";
        public int setPoints;

        public void Write(WireWriter w)
        {
            w.String(characterId, LobbyLimits.ContentId);
            w.String(kartId, LobbyLimits.ContentId);
            w.I32(setPoints);
        }

        public static AiDriver Read(WireReader r) => new() { characterId = r.String(LobbyLimits.ContentId), kartId = r.String(LobbyLimits.ContentId), setPoints = r.I32() };
    }

    public sealed class LiveStanding
    {
        public string username, characterId;
        public byte lap, health;
        public bool finished, eliminated;
    }

    /// <summary>Everything about the lobby the player is in (push 256 and the answer of joins).</summary>
    public sealed class LobbyState
    {
        public LobbySummary summary = new();
        /// <summary>Private rooms (members only), else "".</summary>
        public string code = "";
        /// <summary>Effective settings (public lobbies too).</summary>
        public RoomSettings settings = new();
        public List<LobbyMember> members = new();
        /// <summary>Server clock Unix milliseconds the phase ends at, 0 = no timer.</summary>
        public long phaseEnds;
        /// <summary>1-based race number in the set, 0 between sets.</summary>
        public int setRace;
        public int setSize;
        public List<LobbyVote> votes = new();
        /// <summary>Drawn or current track, "" before the draw.</summary>
        public string trackId = "";
        /// <summary>Variant key of <see cref="trackId"/>.</summary>
        public string variant = "";
        /// <summary>Current race, 0 = none.</summary>
        public long raceId;
        /// <summary>Of the previous race, for the results phases.</summary>
        public List<RaceResultRow> lastResults = new();
        /// <summary>The set's AI drivers in grid order; empty between sets.</summary>
        public List<AiDriver> aiDrivers = new();
        /// <summary>The cup the owner started as the current set (<see cref="LobbyMessageType.StartCup"/>), "" = none.</summary>
        public string cupId = "";
        /// <summary>Tracks of <see cref="cupId"/> in race order; empty without it.</summary>
        public List<string> cupTrackIds = new();
        public uint revision;
        public bool compareOnly;
        public readonly List<GameplayDependency> requirements = new();
        public List<string> issues = new();
        public readonly List<LiveStanding> standings = new();

        public LobbyPhase Phase => summary.phase;
        public bool IsPrivate => !summary.isPublic;
        public bool WatchingRace(LobbyMember member) => summary.RaceInProgress && member is { inRace: false };

        /// <summary>The current set is a cup the owner started.</summary>
        public bool RunsCup => !string.IsNullOrEmpty(cupId);

        public LobbyMember Member(long accountId) => members.Find(m => m.accountId == accountId);

        /// <summary>The vote of <paramref name="accountId"/>, null when it did not vote ("" = Random).</summary>
        public string VoteOf(long accountId)
        {
            foreach (var v in votes)
                if (v.accountId == accountId) return v.trackId;
            return null;
        }

        public void Write(WireWriter w)
        {
            summary.Write(w);
            w.String(code, LobbyLimits.Code);
            settings.WriteFields(w);
            w.ListCount(members.Count, LobbyLimits.Members);
            foreach (var m in members) m.Write(w);
            w.I64(phaseEnds);
            TimeTrialWire.U8(w, setRace);
            TimeTrialWire.U8(w, setSize);
            w.ListCount(votes.Count, LobbyLimits.Members);
            foreach (var v in votes)
            {
                w.I64(v.accountId);
                w.String(v.trackId, LobbyLimits.ContentId);
                w.String(v.variant, LobbyLimits.Variant);
            }
            w.String(trackId, LobbyLimits.ContentId);
            w.String(variant, LobbyLimits.Variant);
            w.I64(raceId);
            LobbyWire.Rows(w, lastResults, LobbyLimits.RaceRows);
            w.ListCount(aiDrivers.Count, LobbyLimits.AiDrivers);
            foreach (var d in aiDrivers) d.Write(w);
            w.String(cupId, LobbyLimits.ContentId);
            LobbyWire.Strings(w, cupTrackIds, LobbyLimits.CupTracks, LobbyLimits.ContentId);
            if (revision == 0 && settings.racerCollisions == RacerCollisionMode.On) return;
            w.U8(10);
            w.U32(revision);
            w.Bool(compareOnly);
            GameplayPack.WriteVersions(w, requirements);
            foreach (var member in members)
            {
                w.Bool(member.spectating);
                w.Bool(member.blocked);
            }
            LobbyWire.Strings(w, issues, LobbyLimits.Issues, LobbyLimits.Issue);
            w.ListCount(standings.Count, LobbyLimits.RaceRows);
            foreach (var row in standings)
            {
                w.String(row.username, LobbyLimits.Username);
                w.String(row.characterId, LobbyLimits.ContentId);
                w.U8(row.lap);
                w.U8(row.health);
                w.Bool(row.finished);
                w.Bool(row.eliminated);
            }
            settings.WriteCollisions(w);
        }

        public static LobbyState Read(WireReader r)
        {
            var s = new LobbyState { summary = LobbySummary.Read(r), code = r.String(LobbyLimits.Code), settings = RoomSettings.ReadFields(r) };
            var count = r.ListCount(LobbyLimits.Members, LobbyMember.MinBytes);
            for (var i = 0; i < count; i++) s.members.Add(LobbyMember.Read(r));
            s.phaseEnds = r.I64();
            s.setRace = r.U8();
            s.setSize = r.U8();
            count = r.ListCount(LobbyLimits.Members, 8 + 1 + 1);
            for (var i = 0; i < count; i++) s.votes.Add(new LobbyVote(r.I64(), r.String(LobbyLimits.ContentId), r.String(LobbyLimits.Variant)));
            s.trackId = r.String(LobbyLimits.ContentId);
            s.variant = r.String(LobbyLimits.Variant);
            s.raceId = r.I64();
            s.lastResults = LobbyWire.Rows(r, LobbyLimits.RaceRows);
            count = r.ListCount(LobbyLimits.AiDrivers, 1 + 1 + 4);
            for (var i = 0; i < count; i++) s.aiDrivers.Add(AiDriver.Read(r));
            s.cupId = r.String(LobbyLimits.ContentId);
            s.cupTrackIds = LobbyWire.Strings(r, LobbyLimits.CupTracks, LobbyLimits.ContentId);
            if (r.Remaining == 0 || r.U8() != 10) return s;
            s.revision = r.U32();
            s.compareOnly = r.Bool();
            count = r.ListCount(LobbyLimits.AnnouncedPacks, 5);
            for (var i = 0; i < count; i++)
                s.requirements.Add(new GameplayDependency { packId = r.String(LobbyLimits.PackId), version = r.I32() });
            foreach (var member in s.members)
            {
                member.spectating = r.Bool();
                member.blocked = r.Bool();
            }
            s.issues = LobbyWire.Strings(r, LobbyLimits.Issues, LobbyLimits.Issue);
            count = r.ListCount(LobbyLimits.RaceRows, 6);
            for (var i = 0; i < count; i++)
                s.standings.Add(new LiveStanding
                {
                    username = r.String(LobbyLimits.Username), characterId = r.String(LobbyLimits.ContentId),
                    lap = r.U8(), health = r.U8(), finished = r.Bool(), eliminated = r.Bool(),
                });
            s.settings.racerCollisions = LobbyWire.RacerCollisions(r);
            return s;
        }
    }

    /// <summary>Push 257: the player is no longer in the lobby.</summary>
    public sealed class LobbyLeftPush
    {
        public LobbyLeftReason reason;
        public string message = "";

        public static LobbyLeftPush Read(WireReader r) => new() { reason = (LobbyLeftReason)r.U8(), message = r.String(LobbyLimits.Message) };
    }

    /// <summary>Push 523: the result of a race (every kart, AI included, ranked by the server) and whether the set is over.</summary>
    public sealed class RaceResults
    {
        public long raceId;
        public List<RaceResultRow> rows = new();
        public bool setDone;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            LobbyWire.Rows(w, rows, LobbyLimits.RaceRows);
            w.Bool(setDone);
        }

        public static RaceResults Read(WireReader r) => new() { raceId = r.I64(), rows = LobbyWire.Rows(r, LobbyLimits.RaceRows), setDone = r.Bool() };
    }
}
