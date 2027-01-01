using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;

namespace MHK.Online
{
    /// <summary>Request types for lobbies. They have to match the server and all need a login.</summary>
    public static class LobbyMessageType
    {
        public const ushort ContentHello = 256;
        /// <summary>Sends the manifests that the answer to ContentHello asked for.</summary>
        public const ushort ContentManifests = 257;
        /// <summary>Lists the public lobbies of every category.</summary>
        public const ushort ListLobbies = 258;
        /// <summary>Sends a lobby id, or 0 and a room code.</summary>
        public const ushort JoinLobby = 259;
        public const ushort CreateRoom = 261;
        /// <summary>Only the owner can send this, while the room is waiting.</summary>
        public const ushort UpdateRoom = 262;
        public const ushort LeaveLobby = 263;
        public const ushort SetLoadout = 264;
        public const ushort SetReady = 265;
        /// <summary>Sends a track id and a variant key. An empty track id votes for a random track.</summary>
        public const ushort Vote = 266;
        /// <summary>Sends a track id and a variant key. Both are empty when players vote.</summary>
        public const ushort StartRace = 267;
        public const ushort EndRaceEarly = 268;
        public const ushort KickMember = 269;
        /// <summary>Starts a cup as the next set of a room where the owner picks the tracks.</summary>
        public const ushort StartCup = 270;
        public const ushort Spectate = 271;
    }

    /// <summary>Push types for lobbies, which have to match the server.</summary>
    public static class LobbyPushType
    {
        /// <summary>Arrives after every change to the lobby.</summary>
        public const ushort LobbyState = 256;
        public const ushort LobbyLeft = 257;
        /// <summary>Carries the name of someone who waits while this player races alone against AI.</summary>
        public const ushort SoloRaceJoinWaiting = 258;
        public const ushort RaceResults = 523;
    }

    /// <summary>Kind of an item in a pack manifest.</summary>
    public enum ContentKind : byte
    {
        RaceTrack = 1,
        Kart = 2,
        Character = 3,
        Powerup = 4,
        StatusEffect = 5,
        Cup = 6,
        Arena = 7,
        /// <summary>An arena that can also host races.</summary>
        RaceableArena = 8,
        Overlay = 9,
        Option = 10,
        Modifier = 11,
    }

    /// <summary>What a lobby plays.</summary>
    public enum RoomMode : byte
    {
        RaceSet = 0,
        BattleSet = 1,
        /// <summary>The races of one cup or of a custom track list.</summary>
        Championship = 2,
        /// <summary>Races where one kart is knocked out every lap.</summary>
        LastManStandingSet = 3,
    }

    /// <summary>What a lobby is doing right now.</summary>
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

    /// <summary>How the race ended for a racer.</summary>
    public enum RaceOutcome : byte
    {
        Finished = 0,
        Dnf = 1,
        Left = 2,
        KickedModerator = 4,
        /// <summary>The racer's content or race data differed from the others'.</summary>
        Desync = 5,
    }

    /// <summary>Why the player is no longer in a lobby.</summary>
    public enum LobbyLeftReason : byte
    {
        Left = 0,
        KickedByOwner = 1,
        KickedByModerator = 2,
        Closed = 3,
    }

    /// <summary>Limits of the lobby messages, in bytes for strings and in items for lists. They have to match the server.</summary>
    public static class LobbyLimits
    {
        public const int PackId = 64, Commit = 40, ContentId = 96, AnnouncedPacks = 64, Variant = 128;
        public const int Release = 96, Issues = 256, Issue = 512;
        public const int ManifestItems = 4096, RoomName = 32, LobbyName = 64, RoomPacks = 32;
        public const int Lobbies = 500, Members = 50, Code = 8, RaceRows = 50, KickReason = 256, Message = 256;
        public const int ItemOdds = 64, Username = 20, Country = 2, Laps = 100, AiDrivers = 49, TrackIds = 35;
        public const int MinPlayers = 2, MaxPlayers = 50, MaxRacesPerSet = 16;
        public const int CupTracks = MaxRacesPerSet;
    }

    /// <summary>Encodings shared by the lobby messages.</summary>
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

        /// <summary>Cuts text to a UTF-8 byte limit without splitting a character.</summary>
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

    /// <summary>A loaded pack in a <see cref="ContentHelloRequest"/>.</summary>
    public sealed class PackRef
    {
        public string packId = "";
        /// <summary>The manifest's cache key. The server asks for the manifest when it does not know the key.</summary>
        public string commit = "";

        public void Write(WireWriter w)
        {
            w.String(packId, LobbyLimits.PackId);
            w.String(commit, LobbyLimits.Commit);
        }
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

    /// <summary>Tells the server which packs and gameplay versions this client has loaded.</summary>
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

    /// <summary>Answer to <see cref="ContentHelloRequest"/>.</summary>
    public sealed class ContentHelloAnswer
    {
        /// <summary>Ids of the packs whose manifest the server wants.</summary>
        public List<string> missing = new();

        public static ContentHelloAnswer Read(WireReader r) => new() { missing = LobbyWire.Strings(r, LobbyLimits.AnnouncedPacks, LobbyLimits.PackId) };
    }

    /// <summary>One content definition in a pack manifest.</summary>
    public readonly struct ManifestItem
    {
        public readonly ContentKind kind;
        public readonly string id;
        /// <summary>Content version, 0 for kinds that have none.</summary>
        public readonly int version;

        public ManifestItem(ContentKind kind, string id, int version)
        {
            this.kind = kind;
            this.id = id;
            this.version = version;
        }
    }

    /// <summary>The gameplay content of one pack.</summary>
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

    /// <summary>Settings of a lobby. The user settings store them as JSON, so the fields must keep their names.</summary>
    [Serializable]
    public sealed class RoomSettings
    {
        public string name = "";
        public RoomMode mode = RoomMode.RaceSet;
        public List<string> packs = new();
        /// <summary>A <see cref="Difficulty"/> value.</summary>
        public int engineClass = (int)Difficulty.Medium;
        /// <summary>Number of laps, or 0 for each track's default.</summary>
        public int laps;
        public bool items = true;
        /// <summary>Items that can appear, or empty for all of them. An entry above 0 turns its item on.</summary>
        public List<PowerupOdds> itemOdds = new();
        /// <summary>Most AI karts in a race. They only fill places that no player takes.</summary>
        public int maxAi = DefaultMaxPlayers - 1;
        public int maxPlayers = DefaultMaxPlayers;
        /// <summary>0 lets the owner pick the tracks, 1 lets the players vote.</summary>
        public int trackPick = 1;
        public int racesPerSet = 4;
        /// <summary>Cup of a championship, empty if it uses <see cref="trackIds"/>.</summary>
        public string cupId = "";
        /// <summary>Tracks of a championship without a cup, in race order. A track can appear more than once.</summary>
        public List<string> trackIds = new();
        /// <summary>Seconds a race goes on after the first kart finished.</summary>
        public int finishWait = DefaultFinishWait;
        /// <summary>After the first kart finished, every other kart finishes the next time it crosses the line.</summary>
        public bool endAtLine;
        /// <summary>Whether eliminated racers can pick up light powerups.</summary>
        public bool ghostItems = true;
        /// <summary>Whether driving behind another kart gives a speed boost.</summary>
        public bool slipstream;
        public RacerCollisionMode racerCollisions;

        public const int DefaultMaxPlayers = 10;
        public const int DefaultFinishWait = 30;
        public const int MaxFinishWait = 300;

        public bool OwnerPicks => trackPick == 0;

        /// <summary>Whether this is a championship with its own track list.</summary>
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

    /// <summary>The part of a lobby that the lobby list shows.</summary>
    public sealed class LobbySummary
    {
        internal const int MinBytes = 8 + 1 + 1 + 2 + 1 + 1 + 1 + 1 + 1 + 1 + 4 + 1 + 1 + 1 + 1;

        public long lobbyId;
        /// <summary>False for a private room.</summary>
        public bool isPublic;
        /// <summary>Id of the <see cref="LobbyCategory"/>, 0 for private rooms.</summary>
        public int category;
        /// <summary>Number of the lobby within its category, starting at 1.</summary>
        public int instance;
        public string name = "";
        public RoomMode mode;
        public List<string> packs = new();
        /// <summary>Number of humans in the lobby.</summary>
        public int players;
        public int maxPlayers;
        public LobbyPhase phase;
        public bool RaceInProgress => phase is LobbyPhase.Loading or LobbyPhase.Countdown or LobbyPhase.Racing;
        public int rulesVersion;
        /// <summary>A <see cref="Difficulty"/> value.</summary>
        public int engineClass;
        /// <summary>Number of the current race in the set from 1, or 0 when no set runs.</summary>
        public int setRace;
        public int setSize;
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
        internal const int MinBytes = 8 + 4 + 5 + 2 + 4 + 8 + 1;

        public long accountId;
        public string username = "";
        public string country = "";
        /// <summary>Empty until the member chose a driver.</summary>
        public string characterId = "";
        public string kartId = "";
        /// <summary>Only used in private rooms.</summary>
        public bool ready;
        public bool spectating, blocked;
        public bool Participating => !spectating && !blocked;
        public bool owner;
        public bool moderator;
        /// <summary>Whether the member takes part in the current race.</summary>
        public bool inRace;
        /// <summary>Ping in milliseconds, 0 if unknown.</summary>
        public int pingMs;
        public int setPoints;
        /// <summary>When the member joined, in Unix milliseconds.</summary>
        public long joined;
        /// <summary>The member's device. 0 is unknown, 1 Windows, 2 macOS, 3 Linux, 4 Android and 5 iOS.</summary>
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
        internal const int MinBytes = 1 + 8 + 1 + 1 + 4 + 4 + 4 + 1 + 1 + 1 + 1;

        public int slot;
        /// <summary>0 for an AI kart.</summary>
        public long accountId;
        /// <summary>Empty for an AI kart, which shows its character's name.</summary>
        public string username = "";
        /// <summary>Final position, starting at 1.</summary>
        public int position;
        /// <summary>Finish time in milliseconds, 0 if the racer did not finish.</summary>
        public int finishMs;
        public int points;
        public int setPoints;
        public RaceOutcome outcome;
        public bool ai;
        public string characterId = "";
        /// <summary>Laps behind the winner when the race ended at the line, otherwise 0.</summary>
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

    /// <summary>A member's vote for the next track. An empty track id stands for a random track.</summary>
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

    /// <summary>An AI driver, who takes part in every race of a set.</summary>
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

    /// <summary>Everything about the lobby the player is in.</summary>
    public sealed class LobbyState
    {
        public LobbySummary summary = new();
        /// <summary>Room code of a private room, empty for a public lobby.</summary>
        public string code = "";
        public RoomSettings settings = new();
        public List<LobbyMember> members = new();
        /// <summary>When the phase ends in Unix milliseconds on the server clock, 0 without a timer.</summary>
        public long phaseEnds;
        /// <summary>Number of the current race in the set from 1, or 0 between sets.</summary>
        public int setRace;
        public int setSize;
        public List<LobbyVote> votes = new();
        /// <summary>The current track, empty until it is chosen.</summary>
        public string trackId = "";
        public string variant = "";
        /// <summary>The current race, 0 if there is none.</summary>
        public long raceId;
        /// <summary>Results of the previous race.</summary>
        public List<RaceResultRow> lastResults = new();
        /// <summary>AI drivers of the set in grid order, empty between sets.</summary>
        public List<AiDriver> aiDrivers = new();
        /// <summary>The cup that the owner started as the current set, empty if there is none.</summary>
        public string cupId = "";
        /// <summary>Tracks of that cup in race order.</summary>
        public List<string> cupTrackIds = new();
        public uint revision;
        public bool compareOnly;
        public readonly List<GameplayDependency> requirements = new();
        public List<string> issues = new();
        public readonly List<LiveStanding> standings = new();

        public LobbyPhase Phase => summary.phase;
        public bool IsPrivate => !summary.isPublic;
        public bool WatchingRace(LobbyMember member) => summary.RaceInProgress && member is { inRace: false };

        public bool RunsCup => !string.IsNullOrEmpty(cupId);

        public LobbyMember Member(long accountId) => members.Find(m => m.accountId == accountId);

        /// <summary>Returns the track id an account voted for, empty for a random track and null without a vote.</summary>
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

    /// <summary>Tells the player that they are no longer in the lobby.</summary>
    public sealed class LobbyLeftPush
    {
        public LobbyLeftReason reason;
        public string message = "";

        public static LobbyLeftPush Read(WireReader r) => new() { reason = (LobbyLeftReason)r.U8(), message = r.String(LobbyLimits.Message) };
    }

    /// <summary>The server's ranking of all karts after a race, and whether the set is over.</summary>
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
