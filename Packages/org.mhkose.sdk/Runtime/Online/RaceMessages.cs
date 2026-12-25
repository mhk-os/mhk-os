using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>Numbers and limits of the race messages, which have to match the server.</summary>
    public static class RaceProtocol
    {
        public const ushort RaceSetup = 512, RaceGo = 513, ItemGranted = 514, ItemBoxTaken = 515, ItemDenied = 516,
            ItemUsed = 517, ItemUseRejected = 518, ProjectileCorrect = 519, HitApplied = 520, HitForce = 521,
            PlayerFinished = 522, RaceResults = 523, PlayerLeftRace = 524, Eliminated = 525, BridgeTriggered = 526,
            AiHost = 527;

        public const ushort RaceLoaded = 528, ItemPickup = 529, ItemUse = 530, HitTaken = 531, HitSeen = 532,
            Finished = 533, UnknownContent = 535, EliminatedSelf = 536, BridgeTrigger = 537,
            ProjectileGone = 538;

        public const ushort RacePlan = 540, PlanAck = 541;
        public const int MaxBridges = 512, MaxPlanProblem = 192, MaxCourse = 64;

        public const byte UdpPing = 1, UdpPong = 2, UdpState = 3, UdpWorld = 4, UdpAiStates = 5;

        public const int MaxRacers = 50, MaxItemBoxes = 512, MaxPool = 128, MaxEffects = 1024, MaxLaps = 100,
            MaxContentId = 96, MaxUsername = 20, MaxCountry = 2, MaxVariant = 128, MaxMessage = 256, MaxOdds = 64,
            UdpKeySize = 32, PoolWeights = 11;

        /// <summary>Largest datagram in bytes that either side sends or accepts.</summary>
        public const int UdpMaxDatagram = 1200;
        /// <summary>Holds the type as u8, the token as u64 and the sequence number as u32.</summary>
        public const int UdpHeaderSize = 13;
        public const int UdpMacSize = 8;

        /// <summary>Race ticks per second. This has to be the physics rate.</summary>
        public const int TickRate = 60;

        /// <summary>Means no slot and is sent as 255. In the slot field of a notify it stands for the sender's own kart.</summary>
        public const int NoSlot = -1;

        /// <summary>Box id in the answer to a random special, which has no item box.</summary>
        public const int UseGrantBox = 0xFFFF;
    }

    /// <summary>A race message from the server.</summary>
    public interface IRacePush
    {
        ushort Type { get; }
        long RaceId { get; }
    }

    /// <summary>A race message to the server. Send it with <see cref="OnlineRace.Notify"/>.</summary>
    public interface IRaceNotify
    {
        ushort Type { get; }
        void Write(WireWriter w);
    }

    /// <summary>Encodings shared by the race messages.</summary>
    public static class RaceWire
    {
        public static void Vec3(WireWriter w, Vector3 v)
        {
            w.F32(v.x);
            w.F32(v.y);
            w.F32(v.z);
        }

        public static Vector3 Vec3(WireReader r) => new(r.F32(), r.F32(), r.F32());

        public static void Quat(WireWriter w, Quaternion q)
        {
            w.F32(q.x);
            w.F32(q.y);
            w.F32(q.z);
            w.F32(q.w);
        }

        public static Quaternion Quat(WireReader r) => new(r.F32(), r.F32(), r.F32(), r.F32());

        /// <summary>Writes a slot as u8, with 255 for <see cref="RaceProtocol.NoSlot"/>.</summary>
        public static void Slot(WireWriter w, int slot) => w.U8(slot < 0 || slot > 254 ? (byte)255 : (byte)slot);

        public static int Slot(WireReader r)
        {
            var v = r.U8();
            return v == 255 ? RaceProtocol.NoSlot : v;
        }

        public static void U8(WireWriter w, int v) => w.U8((byte)Mathf.Clamp(v, 0, 255));

        public static void U32(WireWriter w, int v) => w.U32(unchecked((uint)v));

        public static int U32(WireReader r) => unchecked((int)r.U32());

        public static void LapMs(WireWriter w, List<int> laps)
        {
            var count = laps?.Count ?? 0;
            w.ListCount(count, RaceProtocol.MaxLaps);
            for (var i = 0; i < count; i++) w.I32(laps[i]);
        }

        public static List<int> LapMs(WireReader r)
        {
            var count = r.ListCount(RaceProtocol.MaxLaps, 4);
            var list = new List<int>(count);
            for (var i = 0; i < count; i++) list.Add(r.I32());
            return list;
        }

        public static void Odds(WireWriter w, List<RaceOdds> odds)
        {
            var count = odds?.Count ?? 0;
            w.ListCount(count, RaceProtocol.MaxOdds);
            for (var i = 0; i < count; i++)
            {
                w.String(odds[i].powerupId, RaceProtocol.MaxContentId);
                w.F32(odds[i].percent);
            }
        }

        public static List<RaceOdds> Odds(WireReader r)
        {
            var count = r.ListCount(RaceProtocol.MaxOdds, 5);
            var list = new List<RaceOdds>(count);
            for (var i = 0; i < count; i++) list.Add(new RaceOdds { powerupId = r.String(RaceProtocol.MaxContentId), percent = r.F32() });
            return list;
        }
    }

    /// <summary>Turns one item on or off. A percentage above 0 means on.</summary>
    public struct RaceOdds
    {
        public string powerupId;
        public float percent;
    }

    /// <summary>One racer on the grid.</summary>
    public sealed class RaceSlot
    {
        public int slot;
        public long accountId;
        public string username = "";
        public string country = "";
        public string characterId = "";
        public string kartId = "";
        /// <summary>The racer's device. 0 is unknown, 1 Windows, 2 macOS, 3 Linux, 4 Android and 5 iOS.</summary>
        public int platform;
        /// <summary>Whether this is an AI kart, which has no account or username.</summary>
        public bool ai;
        /// <summary>What the racer wears. <see cref="RaceSetup"/> sends it after its other fields, because older servers leave it out.</summary>
        public List<Cosmetics.CosmeticChoice> cosmetics = new();

        public void Write(WireWriter w)
        {
            RaceWire.U8(w, slot);
            w.I64(accountId);
            w.String(username, RaceProtocol.MaxUsername);
            w.String(country, RaceProtocol.MaxCountry);
            w.String(characterId, RaceProtocol.MaxContentId);
            w.String(kartId, RaceProtocol.MaxContentId);
            RaceWire.U8(w, platform);
            w.Bool(ai);
        }

        public static RaceSlot Read(WireReader r) => new()
        {
            slot = r.U8(), accountId = r.I64(), username = r.String(RaceProtocol.MaxUsername), country = r.String(RaceProtocol.MaxCountry),
            characterId = r.String(RaceProtocol.MaxContentId), kartId = r.String(RaceProtocol.MaxContentId), platform = r.U8(), ai = r.Bool(),
        };
    }

    /// <summary>Tells a client to load a race. Every client gets its own slot and UDP key.</summary>
    public sealed class RaceSetup : IRacePush
    {
        public long raceId;
        public long lobbyId;
        public string trackId = "";
        /// <summary>Variant key of the track, empty for its default.</summary>
        public string variant = "";
        /// <summary>0 is a race, 1 a battle and 2 Last Man Standing.</summary>
        public int mode;
        public int engineClass;
        /// <summary>Number of laps, or 0 for the track's default.</summary>
        public int laps;
        public bool items;
        public List<RaceOdds> itemOdds = new();
        /// <summary>Slot of the player whose game simulates the AI karts, or NoSlot without AI.</summary>
        public int aiHost = RaceProtocol.NoSlot;
        public ulong seed;
        /// <summary>The racers in start order.</summary>
        public List<RaceSlot> grid = new();
        public int yourSlot;
        public int udpPort;
        public ulong udpToken;
        public byte[] udpKey = Array.Empty<byte>();
        /// <summary>Number of the race in the set from 1, or 0 if it is not part of a set.</summary>
        public int setRace;
        public int setSize;
        /// <summary>Seconds the race goes on after the first kart finished.</summary>
        public int finishWait = RoomSettings.DefaultFinishWait;
        /// <summary>After the first kart finished, every other kart finishes the next time it crosses the line.</summary>
        public bool endAtLine;
        /// <summary>Whether eliminated racers can pick up light powerups.</summary>
        public bool ghostItems = true;
        /// <summary>Whether driving behind another kart gives a speed boost.</summary>
        public bool slipstream;
        public Core.RacerCollisionMode racerCollisions;

        /// <summary>Revision of the room settings this race was started with.</summary>
        public uint revision;

        public ushort Type => RaceProtocol.RaceSetup;
        public long RaceId => raceId;
        public bool Battle => mode == 1;
        public bool LastManStanding => mode == 2;

        /// <summary>Returns the racer in a slot, null if there is none.</summary>
        public RaceSlot Slot(int slotNumber)
        {
            foreach (var s in grid)
                if (s.slot == slotNumber) return s;
            return null;
        }

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            w.I64(lobbyId);
            w.String(trackId, RaceProtocol.MaxContentId);
            w.String(variant, RaceProtocol.MaxVariant);
            RaceWire.U8(w, mode);
            RaceWire.U8(w, engineClass);
            RaceWire.U8(w, laps);
            w.Bool(items);
            RaceWire.Odds(w, itemOdds);
            RaceWire.Slot(w, aiHost);
            w.U64(seed);
            w.ListCount(grid.Count, RaceProtocol.MaxRacers);
            foreach (var s in grid) s.Write(w);
            RaceWire.U8(w, yourSlot);
            w.U16((ushort)udpPort);
            w.U64(udpToken);
            w.Bytes(udpKey, RaceProtocol.UdpKeySize);
            RaceWire.U8(w, setRace);
            RaceWire.U8(w, setSize);
            w.U16((ushort)Mathf.Clamp(finishWait, 0, ushort.MaxValue));
            w.Bool(endAtLine);
            w.Bool(ghostItems);
            w.Bool(slipstream);
            w.ListCount(grid.Count, RaceProtocol.MaxRacers);
            foreach (var s in grid) CosmeticWire.Write(w, s.cosmetics, RaceProtocol.MaxContentId);
            if (revision != 0 || racerCollisions != Core.RacerCollisionMode.On) w.U32(revision);
            LobbyWire.RacerCollisions(w, racerCollisions);
        }

        public static RaceSetup Read(WireReader r)
        {
            var m = new RaceSetup
            {
                raceId = r.I64(), lobbyId = r.I64(), trackId = r.String(RaceProtocol.MaxContentId), variant = r.String(RaceProtocol.MaxVariant),
                mode = r.U8(), engineClass = r.U8(),
                laps = r.U8(), items = r.Bool(), itemOdds = RaceWire.Odds(r), aiHost = RaceWire.Slot(r),
                seed = r.U64(),
            };
            var count = r.ListCount(RaceProtocol.MaxRacers, 15);
            for (var i = 0; i < count; i++) m.grid.Add(RaceSlot.Read(r));
            m.yourSlot = r.U8();
            m.udpPort = r.U16();
            m.udpToken = r.U64();
            m.udpKey = r.Bytes(RaceProtocol.UdpKeySize);
            m.setRace = r.U8();
            m.setSize = r.U8();
            m.finishWait = r.U16();
            m.endAtLine = r.Bool();
            m.ghostItems = r.Bool();
            m.slipstream = r.Bool();
            if (r.Remaining > 0) ReadCosmetics(r, m.grid);
            if (r.Remaining > 0) m.revision = r.U32();
            m.racerCollisions = LobbyWire.RacerCollisions(r);
            return m;
        }

        static void ReadCosmetics(WireReader r, List<RaceSlot> grid)
        {
            var lists = r.ListCount(RaceProtocol.MaxRacers);
            for (var i = 0; i < lists; i++)
            {
                var worn = CosmeticWire.Read(r, RaceProtocol.MaxContentId);
                if (i < grid.Count) grid[i].cosmetics = worn;
            }
        }
    }

    /// <summary>Sets the time of the start signal once everyone has loaded.</summary>
    public sealed class RaceGo : IRacePush
    {
        public long raceId;
        /// <summary>Time of the start signal in Unix milliseconds on the server clock.</summary>
        public long goMs;

        public ushort Type => RaceProtocol.RaceGo;
        public long RaceId => raceId;

        public static RaceGo Read(WireReader r) => new() { raceId = r.I64(), goMs = r.Time().ToUnixTimeMilliseconds() };
    }

    /// <summary>Gives a kart the item from a box. Everyone gets this for an AI kart, and only the owner for a player's kart.</summary>
    public sealed class ItemGranted : IRacePush
    {
        public long raceId;
        public int boxId;
        public string powerupId = "";
        public int charges;
        public int tick;
        public int slot;

        public uint requestId;
        public uint revision;
        public uint usableAtTick;

        public ushort Type => RaceProtocol.ItemGranted;
        public long RaceId => raceId;

        public static ItemGranted Read(WireReader r)
        {
            var m = new ItemGranted
            {
                raceId = r.I64(), boxId = r.U16(), powerupId = r.String(RaceProtocol.MaxContentId),
                charges = r.U8(), tick = RaceWire.U32(r), slot = RaceWire.Slot(r),
            };
            if (r.Remaining == 0) return m;
            m.requestId = r.U32();
            m.revision = r.U32();
            m.usableAtTick = r.U32();
            return m;
        }
    }

    /// <summary>Tells the others that a racer took an item box.</summary>
    public sealed class ItemBoxTaken : IRacePush
    {
        public long raceId;
        public int slot;
        public int boxId;
        public int tick;

        public ushort Type => RaceProtocol.ItemBoxTaken;
        public long RaceId => raceId;

        public static ItemBoxTaken Read(WireReader r) => new() { raceId = r.I64(), slot = RaceWire.Slot(r), boxId = r.U16(), tick = RaceWire.U32(r) };
    }

    /// <summary>Refuses an <see cref="ItemPickup"/>.</summary>
    public sealed class ItemDenied : IRacePush
    {
        public const int NotAvailable = 1, TooFar = 2, CannotReceive = 3;

        public long raceId;
        public int boxId;
        public int reason;
        public int slot;

        public uint requestId;
        public uint boxFreeAtTick;

        public ushort Type => RaceProtocol.ItemDenied;
        public long RaceId => raceId;

        public static ItemDenied Read(WireReader r)
        {
            var m = new ItemDenied { raceId = r.I64(), boxId = r.U16(), reason = r.U8(), slot = RaceWire.Slot(r) };
            if (r.Remaining == 0) return m;
            m.requestId = r.U32();
            m.boxFreeAtTick = r.U32();
            return m;
        }
    }

    /// <summary>Tells the others that a racer used an item.</summary>
    public sealed class ItemUsed : IRacePush
    {
        public long raceId;
        public int slot;
        public int useId;
        public string powerupId = "";
        public int tick;
        public Vector3 pos;
        public Quaternion rot = Quaternion.identity;
        public bool backwards;
        public int targetSlot = RaceProtocol.NoSlot;

        public ushort Type => RaceProtocol.ItemUsed;
        public long RaceId => raceId;

        public static ItemUsed Read(WireReader r) => new()
        {
            raceId = r.I64(), slot = RaceWire.Slot(r), useId = RaceWire.U32(r), powerupId = r.String(RaceProtocol.MaxContentId),
            tick = RaceWire.U32(r), pos = RaceWire.Vec3(r), rot = RaceWire.Quat(r), backwards = r.Bool(), targetSlot = RaceWire.Slot(r),
        };
    }

    /// <summary>Refuses an <see cref="ItemUse"/>.</summary>
    public sealed class ItemUseRejected : IRacePush
    {
        public long raceId;
        public int useId;
        public int reason;

        public ushort Type => RaceProtocol.ItemUseRejected;
        public long RaceId => raceId;

        public static ItemUseRejected Read(WireReader r) => new() { raceId = r.I64(), useId = RaceWire.U32(r), reason = r.U8() };
    }

    /// <summary>The latest position of a shot or dropped item, as its owner sees it.</summary>
    public sealed class ProjectileCorrect : IRacePush
    {
        public long raceId;
        public int useId;
        public int tick;
        public Vector3 pos;
        public Vector3 vel;
        public byte part;

        public ushort Type => RaceProtocol.ProjectileCorrect;
        public long RaceId => raceId;

        public static ProjectileCorrect Read(WireReader r) => new()
        {
            raceId = r.I64(), useId = RaceWire.U32(r), tick = RaceWire.U32(r), pos = RaceWire.Vec3(r), vel = RaceWire.Vec3(r), part = r.U8(),
        };
    }

    /// <summary>Tells the others about a hit that the victim confirmed.</summary>
    public sealed class HitApplied : IRacePush
    {
        public long raceId;
        public int victimSlot;
        public int attackerSlot = RaceProtocol.NoSlot;
        public int useId;
        public string effectId = "";
        public int tick;

        public ushort Type => RaceProtocol.HitApplied;
        public long RaceId => raceId;

        public static HitApplied Read(WireReader r) => new()
        {
            raceId = r.I64(), victimSlot = RaceWire.Slot(r), attackerSlot = RaceWire.Slot(r), useId = RaceWire.U32(r),
            effectId = r.String(RaceProtocol.MaxContentId), tick = RaceWire.U32(r),
        };
    }

    /// <summary>Tells the victim about a hit that others saw. The victim applies it and answers with <see cref="HitTaken"/>.</summary>
    public sealed class HitForce : IRacePush
    {
        public long raceId;
        public int attackerSlot;
        public int useId;
        public string effectId = "";

        public ushort Type => RaceProtocol.HitForce;
        public long RaceId => raceId;

        public static HitForce Read(WireReader r) => new()
        {
            raceId = r.I64(), attackerSlot = RaceWire.Slot(r), useId = RaceWire.U32(r), effectId = r.String(RaceProtocol.MaxContentId),
        };
    }

    /// <summary>Tells everyone that a racer finished, with the time the server accepted.</summary>
    public sealed class PlayerFinished : IRacePush
    {
        public long raceId;
        public int slot;
        public int finishMs;
        public List<int> lapMs = new();

        public ushort Type => RaceProtocol.PlayerFinished;
        public long RaceId => raceId;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, slot);
            w.I32(finishMs);
            RaceWire.LapMs(w, lapMs);
        }

        public static PlayerFinished Read(WireReader r) => new() { raceId = r.I64(), slot = RaceWire.Slot(r), finishMs = r.I32(), lapMs = RaceWire.LapMs(r) };
    }

    /// <summary>Tells everyone that a racer left the race. The outcome is a <see cref="RaceOutcome"/> value.</summary>
    public sealed class PlayerLeftRace : IRacePush
    {
        public const int Left = 2, KickedModerator = 4, Desync = 5;

        public long raceId;
        public int slot;
        public int outcome;
        public string message = "";

        public ushort Type => RaceProtocol.PlayerLeftRace;
        public long RaceId => raceId;

        public static PlayerLeftRace Read(WireReader r) => new() { raceId = r.I64(), slot = RaceWire.Slot(r), outcome = r.U8(), message = r.String(RaceProtocol.MaxMessage) };
    }

    /// <summary>Tells everyone that a racer was eliminated.</summary>
    public sealed class Eliminated : IRacePush
    {
        public long raceId;
        public int slot;
        public int attackerSlot = RaceProtocol.NoSlot;
        public int tick;

        public ushort Type => RaceProtocol.Eliminated;
        public long RaceId => raceId;

        public static Eliminated Read(WireReader r) => new() { raceId = r.I64(), slot = RaceWire.Slot(r), attackerSlot = RaceWire.Slot(r), tick = RaceWire.U32(r) };
    }

    /// <summary>Tells everyone when a collapsing bridge was triggered first.</summary>
    public sealed class BridgeTriggered : IRacePush
    {
        public long raceId;
        public int bridgeId;
        public int tick;

        public ushort Type => RaceProtocol.BridgeTriggered;
        public long RaceId => raceId;

        public static BridgeTriggered Read(WireReader r) => new() { raceId = r.I64(), bridgeId = r.U16(), tick = RaceWire.U32(r) };
    }

    /// <summary>Names the new player whose game simulates the AI karts, after the previous one left.</summary>
    public sealed class AiHost : IRacePush
    {
        public long raceId;
        public int slot;
        public uint epoch;

        public ushort Type => RaceProtocol.AiHost;
        public long RaceId => raceId;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, slot);
            if (epoch != 0) w.U32(epoch);
        }

        public static AiHost Read(WireReader r) => new()
        {
            raceId = r.I64(), slot = RaceWire.Slot(r), epoch = r.Remaining == 0 ? 0u : r.U32(),
        };
    }

    /// <summary>An item box on the track. Messages refer to it by its position in the race plan.</summary>
    public sealed class ItemBoxInfo
    {
        public string id = "";
        public Vector3 pos;
        /// <summary>Respawn time in tenths of a second.</summary>
        public int respawnTenths;
        /// <summary>Id of the powerup or status effect the box gives. Empty means random, and "@special" and "@disabled" have their own meaning.</summary>
        public string fixedContent = "";

        public void Write(WireWriter w)
        {
            RaceWire.Vec3(w, pos);
            w.U16((ushort)Mathf.Clamp(respawnTenths, 0, ushort.MaxValue));
            w.String(fixedContent, RaceProtocol.MaxContentId);
        }

        public static ItemBoxInfo Read(WireReader r) => new() { pos = RaceWire.Vec3(r), respawnTenths = r.U16(), fixedContent = r.String(RaceProtocol.MaxContentId) };
    }

    /// <summary>A powerup in the item pool. Its weights go from the leader to the last place in even steps.</summary>
    public sealed class PoolEntry
    {
        public string powerupId = "";
        public int charges;
        public int battleCharges;
        public int cooldownMs;
        public readonly float[] weights = new float[RaceProtocol.PoolWeights];

        public void Write(WireWriter w)
        {
            w.String(powerupId, RaceProtocol.MaxContentId);
            RaceWire.U8(w, charges);
            RaceWire.U8(w, battleCharges);
            for (var i = 0; i < weights.Length; i++) w.F32(weights[i]);
        }

        public static PoolEntry Read(WireReader r)
        {
            var e = new PoolEntry { powerupId = r.String(RaceProtocol.MaxContentId), charges = r.U8(), battleCharges = r.U8() };
            for (var i = 0; i < e.weights.Length; i++) e.weights[i] = r.F32();
            return e;
        }
    }

    /// <summary>The special powerup of a racer's character.</summary>
    public struct SpecialEntry
    {
        public int slot;
        public string powerupId;
    }

    /// <summary>Item rules that the server has to know.</summary>
    public struct ItemRules
    {
        /// <summary>Whether a new item replaces the held one. Otherwise a racer with an item can't get another.</summary>
        public bool replacesHeld;
        public int rouletteMs;
    }

    /// <summary>Describes the race as this client loaded it. The server builds the <see cref="RacePlan"/> from it.</summary>
    public sealed partial class RaceLoaded : IRaceNotify
    {
        public long raceId;
        /// <summary>Content version of the loaded track variant.</summary>
        public int trackVersion;
        public string variant = "";
        /// <summary>Actual number of laps, never 0 for the default.</summary>
        public int laps;
        public List<ItemBoxInfo> boxes = new();
        public List<PoolEntry> pool = new();
        public List<SpecialEntry> specials = new();
        public ItemRules rules;
        /// <summary>Sorted status effect ids. <see cref="KartState.effects"/> refers to them by position.</summary>
        public List<string> effects = new();
        /// <summary>Sorted ids of the specials that a random special can turn into.</summary>
        public List<string> specialPool = new();
        /// <summary>Sorted ids of the powerups that give a random special when used.</summary>
        public List<string> randomSpecials = new();

        public ushort Type => RaceProtocol.RaceLoaded;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            w.I32(trackVersion);
            w.String(variant, RaceProtocol.MaxVariant);
            RaceWire.U8(w, laps);
            w.ListCount(boxes.Count, RaceProtocol.MaxItemBoxes);
            foreach (var b in boxes) b.Write(w);
            w.ListCount(pool.Count, RaceProtocol.MaxPool);
            foreach (var p in pool) p.Write(w);
            w.ListCount(specials.Count, RaceProtocol.MaxRacers);
            foreach (var s in specials)
            {
                RaceWire.U8(w, s.slot);
                w.String(s.powerupId, RaceProtocol.MaxContentId);
            }
            w.Bool(rules.replacesHeld);
            w.U16((ushort)Mathf.Clamp(rules.rouletteMs, 0, ushort.MaxValue));
            w.ListCount(effects.Count, RaceProtocol.MaxEffects);
            foreach (var e in effects) w.String(e, RaceProtocol.MaxContentId);
            w.ListCount(specialPool.Count, RaceProtocol.MaxPool);
            foreach (var id in specialPool) w.String(id, RaceProtocol.MaxContentId);
            w.ListCount(randomSpecials.Count, RaceProtocol.MaxPool);
            foreach (var id in randomSpecials) w.String(id, RaceProtocol.MaxContentId);
            if (revision != 0) WriteDeclaration(w);
        }

        public static RaceLoaded Read(WireReader r)
        {
            var m = new RaceLoaded { raceId = r.I64(), trackVersion = r.I32(), variant = r.String(RaceProtocol.MaxVariant), laps = r.U8() };
            var n = r.ListCount(RaceProtocol.MaxItemBoxes, 15);
            for (var i = 0; i < n; i++) m.boxes.Add(ItemBoxInfo.Read(r));
            n = r.ListCount(RaceProtocol.MaxPool, 3 + 4 * RaceProtocol.PoolWeights);
            for (var i = 0; i < n; i++) m.pool.Add(PoolEntry.Read(r));
            n = r.ListCount(RaceProtocol.MaxRacers, 2);
            for (var i = 0; i < n; i++) m.specials.Add(new SpecialEntry { slot = r.U8(), powerupId = r.String(RaceProtocol.MaxContentId) });
            m.rules = new ItemRules { replacesHeld = r.Bool(), rouletteMs = r.U16() };
            n = r.ListCount(RaceProtocol.MaxEffects, 1);
            for (var i = 0; i < n; i++) m.effects.Add(r.String(RaceProtocol.MaxContentId));
            n = r.ListCount(RaceProtocol.MaxPool, 1);
            for (var i = 0; i < n; i++) m.specialPool.Add(r.String(RaceProtocol.MaxContentId));
            n = r.ListCount(RaceProtocol.MaxPool, 1);
            for (var i = 0; i < n; i++) m.randomSpecials.Add(r.String(RaceProtocol.MaxContentId));
            if (r.Remaining > 0) m.ReadDeclaration(r);
            return m;
        }
    }

    /// <summary>Reports that a kart touched an item box.</summary>
    public sealed class ItemPickup : IRaceNotify
    {
        public long raceId;
        public int boxId;
        public int tick;
        public Vector3 pos;
        public int slot = RaceProtocol.NoSlot;

        public uint requestId;

        public ushort Type => RaceProtocol.ItemPickup;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            w.U16((ushort)boxId);
            RaceWire.U32(w, tick);
            RaceWire.Vec3(w, pos);
            RaceWire.Slot(w, slot);
            if (requestId != 0) w.U32(requestId);
        }
    }

    /// <summary>Reports that a kart used its item.</summary>
    public sealed class ItemUse : IRaceNotify
    {
        const int UseCountMask = 0xFFFFFF;

        public long raceId;
        public int useId;
        public int tick;
        public Vector3 pos;
        public Quaternion rot = Quaternion.identity;
        public bool backwards;
        public int targetSlot = RaceProtocol.NoSlot;
        public int slot = RaceProtocol.NoSlot;

        public uint revision;

        public ushort Type => RaceProtocol.ItemUse;

        /// <summary>Puts the slot plus 1 in the top byte and the kart's use count in the rest. The server expects this layout.</summary>
        public static int UseId(int slot, int n) => (slot + 1) << 24 | (n & UseCountMask);

        /// <summary>Returns the use count from a use id.</summary>
        public static int UseCount(int useId) => useId & UseCountMask;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.U32(w, useId);
            RaceWire.U32(w, tick);
            RaceWire.Vec3(w, pos);
            RaceWire.Quat(w, rot);
            w.Bool(backwards);
            RaceWire.Slot(w, targetSlot);
            RaceWire.Slot(w, slot);
            if (revision != 0) w.U32(revision);
        }
    }

    /// <summary>Reports that a kart took a hit. The use id is 0 if the track itself caused it.</summary>
    public sealed class HitTaken : IRaceNotify
    {
        public long raceId;
        public int attackerSlot = RaceProtocol.NoSlot;
        public int useId;
        public string effectId = "";
        public int tick;
        public int slot = RaceProtocol.NoSlot;

        public ushort Type => RaceProtocol.HitTaken;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, attackerSlot);
            RaceWire.U32(w, useId);
            w.String(effectId, RaceProtocol.MaxContentId);
            RaceWire.U32(w, tick);
            RaceWire.Slot(w, slot);
        }
    }

    /// <summary>Reports that this client saw a projectile hit another player's kart. The hit is not applied here.</summary>
    public sealed class HitSeen : IRaceNotify
    {
        public long raceId;
        public int victimSlot;
        public int attackerSlot = RaceProtocol.NoSlot;
        public int useId;
        public string effectId = "";
        public int tick;

        public ushort Type => RaceProtocol.HitSeen;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, victimSlot);
            RaceWire.Slot(w, attackerSlot);
            RaceWire.U32(w, useId);
            w.String(effectId, RaceProtocol.MaxContentId);
            RaceWire.U32(w, tick);
        }
    }

    /// <summary>Reports that a kart finished.</summary>
    public sealed class Finished : IRaceNotify
    {
        public long raceId;
        public int finishMs;
        public List<int> lapMs = new();
        public int tick;
        public int slot = RaceProtocol.NoSlot;

        public ushort Type => RaceProtocol.Finished;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            w.I32(finishMs);
            RaceWire.LapMs(w, lapMs);
            RaceWire.U32(w, tick);
            RaceWire.Slot(w, slot);
        }
    }

    /// <summary>Reports that a racer uses content this client does not have. The kind is a <see cref="ContentKind"/> value.</summary>
    public sealed class UnknownContent : IRaceNotify
    {
        public long raceId;
        public int slot;
        public int kind;
        public string id = "";

        public ushort Type => RaceProtocol.UnknownContent;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, slot);
            RaceWire.U8(w, kind);
            w.String(id, RaceProtocol.MaxContentId);
        }
    }

    /// <summary>Reports that a kart was eliminated.</summary>
    public sealed class EliminatedSelf : IRaceNotify
    {
        public long raceId;
        public int attackerSlot = RaceProtocol.NoSlot;
        public int tick;
        public int slot = RaceProtocol.NoSlot;

        public ushort Type => RaceProtocol.EliminatedSelf;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, attackerSlot);
            RaceWire.U32(w, tick);
            RaceWire.Slot(w, slot);
        }
    }

    /// <summary>Reports that the local kart triggered a collapsing bridge.</summary>
    public sealed class BridgeTrigger : IRaceNotify
    {
        public long raceId;
        public int bridgeId;
        public int tick;

        public ushort Type => RaceProtocol.BridgeTrigger;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            w.U16((ushort)bridgeId);
            RaceWire.U32(w, tick);
        }
    }

    /// <summary>Reports that a shot or dropped item is gone. The server passes it on to the other racers.</summary>
    public sealed class ProjectileGone : IRaceNotify, IRacePush
    {
        public long raceId;
        public int useId;
        public int tick;
        public byte part;

        public ushort Type => RaceProtocol.ProjectileGone;
        public long RaceId => raceId;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.U32(w, useId);
            RaceWire.U32(w, tick);
            w.U8(part);
        }

        public static ProjectileGone Read(WireReader r) => new() { raceId = r.I64(), useId = RaceWire.U32(r), tick = RaceWire.U32(r), part = r.U8() };
    }

    /// <summary>On/off states of a <see cref="KartState"/>.</summary>
    [Flags]
    public enum KartStateFlags : byte
    {
        None = 0,
        /// <summary>The kart jumped since the previous state, so receivers must not interpolate.</summary>
        Cut = 1 << 0,
        ControlsEnabled = 1 << 1,
        Finished = 1 << 2,
        Eliminated = 1 << 3,
        Intangible = 1 << 4,
        Airborne = 1 << 5,
        LookBack = 1 << 6,
        Headlights = 1 << 7,
    }

    /// <summary>A snapshot of a kart, sent over UDP many times a second.</summary>
    public sealed class KartState
    {
        const float RotScale = 32767f;
        const int MaxEffectsPerState = 255;
        /// <summary>Encoded size in bytes without the effects.</summary>
        const int FixedSize = 4 + 12 + 8 + 6 + 1 + 1 + 1 + 1 + 4 + 1 + 1;

        /// <summary>Number of bytes that <see cref="Write"/> produces.</summary>
        public int EncodedSize => FixedSize + 2 * Math.Min(effects.Count, MaxEffectsPerState);
        public int MotionSize => sizeof(uint) + EncodedSize;

        /// <summary>Number of the last server event that was applied before this snapshot.</summary>
        public uint cursor;

        /// <summary>Physics steps since the start signal, 0 before it.</summary>
        public int tick;
        public Vector3 pos;
        public Quaternion rot = Quaternion.identity;
        /// <summary>Velocity in m/s. It is sent in cm/s and limited to about 327 m/s per axis.</summary>
        public Vector3 vel;
        /// <summary>Input as <see cref="Ghosts.GhostInputKeys"/> bits.</summary>
        public byte keys;
        public KartStateFlags flags;
        /// <summary>Visible steering from -1 to 1.</summary>
        public float steer;
        public int lap;
        /// <summary>Metres driven along the race, used for the ranking.</summary>
        public float raceDistance;
        /// <summary>Battle health from 0 to 255.</summary>
        public int health;
        /// <summary>Active status effects as positions in <see cref="RaceLoaded.effects"/>.</summary>
        public readonly List<ushort> effects = new();

        public bool Has(KartStateFlags f) => (flags & f) != 0;

        /// <summary>Writes the cursor and then the state.</summary>
        public void WriteMotion(WireWriter w)
        {
            w.U32(cursor);
            Write(w);
        }

        public void ReadMotion(WireReader r)
        {
            var applied = r.U32();
            Read(r);
            cursor = applied;
        }

        public void Write(WireWriter w)
        {
            RaceWire.U32(w, tick);
            RaceWire.Vec3(w, Finite(pos));
            var q = rot;
            var norm = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (!(norm > 1e-6f) || float.IsInfinity(norm)) q = Quaternion.identity;
            else q = new Quaternion(q.x / norm, q.y / norm, q.z / norm, q.w / norm);
            w.U16(unchecked((ushort)Quantize(q.x, RotScale)));
            w.U16(unchecked((ushort)Quantize(q.y, RotScale)));
            w.U16(unchecked((ushort)Quantize(q.z, RotScale)));
            w.U16(unchecked((ushort)Quantize(q.w, RotScale)));
            w.U16(unchecked((ushort)Quantize(vel.x, 100f)));
            w.U16(unchecked((ushort)Quantize(vel.y, 100f)));
            w.U16(unchecked((ushort)Quantize(vel.z, 100f)));
            w.U8(keys);
            w.U8((byte)flags);
            w.U8(unchecked((byte)(sbyte)Mathf.Clamp(Mathf.RoundToInt(steer * 127f), -127, 127)));
            RaceWire.U8(w, lap);
            w.F32(float.IsNaN(raceDistance) || float.IsInfinity(raceDistance) ? 0f : raceDistance);
            RaceWire.U8(w, health);
            var n = Math.Min(effects.Count, MaxEffectsPerState);
            w.U8((byte)n);
            for (var i = 0; i < n; i++) w.U16(effects[i]);
        }

        /// <summary>Overwrites this instance.</summary>
        public void Read(WireReader r)
        {
            cursor = 0;
            tick = RaceWire.U32(r);
            pos = RaceWire.Vec3(r);
            var x = (short)r.U16() / RotScale;
            var y = (short)r.U16() / RotScale;
            var z = (short)r.U16() / RotScale;
            var qw = (short)r.U16() / RotScale;
            var norm = Mathf.Sqrt(x * x + y * y + z * z + qw * qw);
            rot = norm > 1e-4f ? new Quaternion(x / norm, y / norm, z / norm, qw / norm) : Quaternion.identity;
            vel = new Vector3((short)r.U16() / 100f, (short)r.U16() / 100f, (short)r.U16() / 100f);
            keys = r.U8();
            flags = (KartStateFlags)r.U8();
            steer = (sbyte)r.U8() / 127f;
            lap = r.U8();
            raceDistance = r.F32();
            health = r.U8();
            var n = r.U8();
            if (r.Remaining < 2 * n) throw new WireFormatException("Truncated effects.");
            effects.Clear();
            for (var i = 0; i < n; i++) effects.Add(r.U16());
        }

        public void CopyFrom(KartState o)
        {
            cursor = o.cursor;
            tick = o.tick;
            pos = o.pos;
            rot = o.rot;
            vel = o.vel;
            keys = o.keys;
            flags = o.flags;
            steer = o.steer;
            lap = o.lap;
            raceDistance = o.raceDistance;
            health = o.health;
            effects.Clear();
            effects.AddRange(o.effects);
        }

        static short Quantize(float v, float scale)
        {
            if (float.IsNaN(v)) return 0;
            return (short)Mathf.Clamp(Mathf.RoundToInt(v * scale), -32767, 32767);
        }

        static Vector3 Finite(Vector3 v) =>
            float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z) ? Vector3.zero : v;
    }

    /// <summary>The owner's state of a shot or dropped item, sent along with the kart's state.</summary>
    public struct ProjectileReport
    {
        public const int Size = 4 + 4 + 12 + 12 + 1;
        public const byte Settled = 1 << 7;

        public int useId;
        public int tick;
        public Vector3 pos;
        public Vector3 vel;
        /// <summary>Which object of the use this is, counted from 0. The <see cref="Settled"/> bit is set once it stopped moving.</summary>
        public byte part;

        public void Write(WireWriter w)
        {
            RaceWire.U32(w, useId);
            RaceWire.U32(w, tick);
            RaceWire.Vec3(w, pos);
            RaceWire.Vec3(w, vel);
            w.U8(part);
        }
    }
}
