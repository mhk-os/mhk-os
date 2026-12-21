using System;
using MHK.Online;
using NUnit.Framework;

namespace MHK.Tests
{
    public class RaceRecoveryTests
    {
        const string Vector = "0700000000000000020000000300000004000000010101e803000000000000010400000003020f07000000000000000102003c000000000200000000b4000000";

        static byte[] Packet()
        {
            var bytes = new byte[Vector.Length / 2];
            for (var i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(Vector.Substring(2 * i, 2), 16);
            return bytes;
        }

        [Test]
        public void MissedPickupKeepsTheOriginalBoxAndCooldown()
        {
            var recovery = RaceRecovery.Read(new WireReader(Packet()));
            Assert.AreEqual(4, recovery.cursor);
            Assert.AreEqual(2, recovery.epoch);
            Assert.AreEqual(3, recovery.planRevision);
            Assert.AreEqual(1000, recovery.goMs);
            Assert.IsTrue(recovery.reconnected);
            var pickup = (ItemBoxTaken)recovery.events[0];
            Assert.AreEqual(7, pickup.raceId);
            Assert.AreEqual(2, pickup.boxId);
            Assert.AreEqual(60, pickup.tick);
            CollectionAssert.AreEqual(new uint[] { 0, 180 }, recovery.boxFreeAt);
        }

        [TestCase(32)]
        [TestCase(39)]
        public void ReplayRejectsGapsAndEventsFromAnotherRace(int at)
        {
            var bytes = Packet();
            bytes[at]++;
            Assert.Throws<WireFormatException>(() => RaceRecovery.Read(new WireReader(bytes)));
        }
    }
}
