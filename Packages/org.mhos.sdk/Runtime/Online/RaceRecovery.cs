namespace MHK.Online
{
    public sealed class RaceRecovery
    {
        public const ushort Owned = 550, Event = 551, Snapshot = 552, Resume = 553;

        public sealed class Kart
        {
            public int slot, charges;
            public KartState state;
            public string powerupId;
            public uint usableAt, lastPickup, revision, lastUseId;
            public Effect[] effects;
        }

        public struct Effect
        {
            public string id;
            public uint useId, expires;
            public int attacker;
        }

        public long raceId, goMs;
        public uint epoch, planRevision, cursor;
        public int aiHost;
        public bool loaded, reconnected;
        public IRacePush[] events;
        public Kart[] karts;
        public uint[] boxFreeAt;

        internal static IRacePush ReadEvent(WireReader r, out uint sequence)
        {
            sequence = r.U32();
            var type = r.U16();
            return OnlineRace.ReadPush(type, r.Body(4096)) ?? throw new WireFormatException("Unknown race event.");
        }

        public static RaceRecovery Read(WireReader r)
        {
            var m = new RaceRecovery
            {
                raceId = r.I64(), epoch = r.U32(), planRevision = r.U32(), cursor = r.U32(), aiHost = RaceWire.Slot(r),
                loaded = r.Bool(), reconnected = r.Bool(), goMs = r.I64(),
                events = new IRacePush[r.ListCount(1024, 7)],
            };
            if (m.events.Length > m.cursor) throw new WireFormatException("Invalid race cursor.");
            var cursor = m.cursor - (uint)m.events.Length;
            for (var i = 0; i < m.events.Length; i++)
            {
                var push = ReadEvent(r, out var sequence);
                if (push.RaceId != m.raceId || sequence != ++cursor) throw new WireFormatException("Missing race event.");
                m.events[i] = push;
            }
            m.karts = new Kart[r.ListCount(RaceProtocol.MaxRacers, 21)];
            for (var i = 0; i < m.karts.Length; i++)
            {
                var k = m.karts[i] = new Kart { slot = r.U8() };
                if (r.Bool())
                {
                    k.state = new KartState();
                    k.state.ReadMotion(r);
                }
                k.powerupId = r.String(RaceProtocol.MaxContentId);
                k.charges = r.U8();
                k.usableAt = r.U32();
                k.lastPickup = r.U32();
                k.revision = r.U32();
                k.lastUseId = r.U32();
                k.effects = new Effect[r.ListCount(RaceProtocol.MaxEffects, 10)];
                for (var j = 0; j < k.effects.Length; j++)
                    k.effects[j] = new Effect { id = r.String(RaceProtocol.MaxContentId), useId = r.U32(), attacker = RaceWire.Slot(r), expires = r.U32() };
            }
            m.boxFreeAt = new uint[r.ListCount(RaceProtocol.MaxItemBoxes, 4)];
            for (var i = 0; i < m.boxFreeAt.Length; i++) m.boxFreeAt[i] = r.U32();
            return m;
        }
    }
}
