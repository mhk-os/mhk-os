using System;

namespace MHK.Online
{
    [Flags]
    public enum ContactFlags : ushort
    {
        Shield = 1, Exclusive = 2, EndOnRespawn = 4, DropItem = 8, InitialDropItem = 16,
        Respawn = 32, Ghost = 64, BlockUse = 128, LockControls = 256, Plough = 512,
    }

    /// <summary>One powerup's active effect and the reaction it causes on contact. The distance is in millimetres and the speed in cm/s.</summary>
    public struct ContactRule
    {
        public const byte Ram = 1, Shrink = 2, Guard = 3;
        public string powerupId, effectId, reactionId;
        public byte kind;
        public ContactFlags flags;
        public ushort durationTicks, reactionTicks, projectileTicks, radiusMm, minSpeedCm;
        public ushort damage, initialDamage, dealtPermille, takenPermille, scalePermille;

        public readonly void Write(WireWriter w)
        {
            w.String(powerupId, RaceProtocol.MaxContentId);
            w.String(effectId, RaceProtocol.MaxContentId);
            w.String(reactionId, RaceProtocol.MaxContentId);
            w.U8(kind);
            w.U16((ushort)flags);
            w.U16(durationTicks);
            w.U16(reactionTicks);
            w.U16(projectileTicks);
            w.U16(radiusMm);
            w.U16(minSpeedCm);
            w.U16(damage);
            w.U16(initialDamage);
            w.U16(dealtPermille);
            w.U16(takenPermille);
            w.U16(scalePermille);
        }

        public static ContactRule Read(WireReader r) => new()
        {
            powerupId = r.String(RaceProtocol.MaxContentId), effectId = r.String(RaceProtocol.MaxContentId),
            reactionId = r.String(RaceProtocol.MaxContentId), kind = r.U8(), flags = (ContactFlags)r.U16(),
            durationTicks = r.U16(), reactionTicks = r.U16(), projectileTicks = r.U16(), radiusMm = r.U16(),
            minSpeedCm = r.U16(), damage = r.U16(), initialDamage = r.U16(), dealtPermille = r.U16(),
            takenPermille = r.U16(), scalePermille = r.U16(),
        };
    }

    public sealed class Contact : IRaceNotify
    {
        public long raceId;
        public int slot = RaceProtocol.NoSlot, attackerSlot, victimSlot, useId, tick;
        public ushort Type => 544;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, slot);
            RaceWire.Slot(w, attackerSlot);
            RaceWire.Slot(w, victimSlot);
            RaceWire.U32(w, useId);
            RaceWire.U32(w, tick);
        }
    }

    public sealed class ContactApplied : IRacePush
    {
        public const ushort Push = 545;
        public long raceId;
        public int attackerSlot, victimSlot, useId, tick, expires;
        public uint sequence;
        public string effectId;
        public ushort damage;
        public ushort Type => Push;
        public long RaceId => raceId;

        public static ContactApplied Read(WireReader r) => new()
        {
            raceId = r.I64(), attackerSlot = RaceWire.Slot(r), victimSlot = RaceWire.Slot(r), useId = RaceWire.U32(r),
            tick = RaceWire.U32(r), expires = RaceWire.U32(r), sequence = r.U32(),
            effectId = r.String(RaceProtocol.MaxContentId), damage = r.U16(),
        };
    }

    public sealed class EffectEnded : IRacePush, IRaceNotify
    {
        public const ushort Push = 547;
        public long raceId;
        public int slot, useId, tick;
        public string effectId;
        ushort IRaceNotify.Type => 546;
        public ushort Type => Push;
        public long RaceId => raceId;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            RaceWire.Slot(w, slot);
            RaceWire.U32(w, useId);
            RaceWire.U32(w, tick);
            w.String(effectId, RaceProtocol.MaxContentId);
        }

        public static EffectEnded Read(WireReader r) => new()
        {
            raceId = r.I64(), slot = RaceWire.Slot(r), useId = RaceWire.U32(r), tick = RaceWire.U32(r),
            effectId = r.String(RaceProtocol.MaxContentId),
        };
    }
}
