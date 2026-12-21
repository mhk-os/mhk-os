namespace MHK.Online
{
    /// <summary>Fences a timed-out pickup or use and requests the kart's current inventory.</summary>
    public sealed class InventoryRequest : IRaceNotify
    {
        public long raceId;
        public int slot = RaceProtocol.NoSlot;
        public int boxId;
        public uint requestId;

        public ushort Type => 542;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, slot);
            w.U16((ushort)boxId);
            w.U32(requestId);
        }

        public static InventoryRequest Read(WireReader r) => new()
        {
            raceId = r.I64(), slot = RaceWire.Slot(r), boxId = r.U16(), requestId = r.U32(),
        };
    }

    /// <summary>The absolute inventory after a timeout, use or item drop. Not another award.</summary>
    public sealed class Inventory : IRacePush
    {
        public const ushort Push = 543;
        public long raceId;
        public int slot;
        public int boxId;
        public uint requestId;
        public uint lastPickup;
        public uint lastUseId;
        public uint revision;
        public uint usableAtTick;
        public uint boxFreeAtTick;
        public string powerupId = "";
        public int charges;

        public ushort Type => Push;
        public long RaceId => raceId;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, slot);
            w.U16((ushort)boxId);
            w.U32(requestId);
            w.U32(lastPickup);
            w.U32(lastUseId);
            w.U32(revision);
            w.U32(usableAtTick);
            w.U32(boxFreeAtTick);
            w.String(powerupId, RaceProtocol.MaxContentId);
            RaceWire.U8(w, charges);
        }

        public static Inventory Read(WireReader r) => new()
        {
            raceId = r.I64(), slot = RaceWire.Slot(r), boxId = r.U16(), requestId = r.U32(),
            lastPickup = r.U32(), lastUseId = r.U32(), revision = r.U32(), usableAtTick = r.U32(),
            boxFreeAtTick = r.U32(), powerupId = r.String(RaceProtocol.MaxContentId), charges = r.U8(),
        };
    }
}
