using System;
using System.Reflection;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using MHK.Validation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MHK.Tests
{
    /// <summary>
    /// The race messages against the server: the byte vectors the Go codec pins in internal/proto
    /// (udp_test.go TestRaceMessageBytes, lobby_test.go TestRaceSlotBytes): AI slots, the AI host, the slot field of
    /// the notifies the AI host sends for AI karts and its AiStates datagrams.
    /// </summary>
    public class RaceProtocolTests
    {
        const string AiSlotHex = "00" + "0000000000000000" + "00" + "00" + "0163" + "016b" + "00" + "01";
        const string HumanSlotHex = "01" + "0900000000000000" + "0175" + "024445" + "0163" + "016b" + "02" + "00";

        [Test]
        public void HelloMatchesGo()
        {
            var hello = new HelloRequest { gameCommit = "ab", gameBuild = 2, rulesVersion = 3, modApi = 4, platform = "W" };
            Assert.AreEqual("4d484b4f" + "0800" + "026162" + "02000000" + "03000000" + "04000000" + "0157", Hex(hello.Write));
        }

        [Test]
        public void RaceSlotsMatchGo()
        {
            var human = new RaceSlot { slot = 3, accountId = 2, username = "u", country = "SK", characterId = "c", kartId = "k", platform = 5 };
            Assert.AreEqual("03" + "0200000000000000" + "0175" + "02534b" + "0163" + "016b" + "05" + "00", Hex(human.Write));
            var ai = RaceSlot.Read(Reader(AiSlotHex));
            Assert.IsTrue(ai.ai);
            Assert.AreEqual(0, ai.accountId);
            Assert.AreEqual(AiSlotHex, Hex(ai.Write));
        }

        [Test]
        public void RaceSetupMatchesGo()
        {
            var key = new byte[RaceProtocol.UdpKeySize];
            for (var i = 0; i < key.Length; i++) key[i] = 7;
            var setup = new RaceSetup
            {
                raceId = 1, lobbyId = 2, trackId = "t", variant = "core.reverse", mode = 0, engineClass = 2, laps = 3, items = true, anticheat = true,
                aiHost = 1, seed = 5,
                yourSlot = 1, udpPort = 7350, udpToken = 0x42, udpKey = key, setRace = 1, setSize = 4, finishWait = 60, endAtLine = true, ghostItems = true,
            };
            setup.grid.Add(new RaceSlot { slot = 0, characterId = "c", kartId = "k", ai = true });
            setup.grid.Add(new RaceSlot { slot = 1, accountId = 9, username = "u", country = "DE", characterId = "c", kartId = "k", platform = 2 });
            var beforeCosmetics = "0100000000000000" + "0200000000000000" + "0174" + "0c636f72652e72657665727365" + "00" + "02" + "03" + "01" + "00" + "01" + "01"
                                  + "0500000000000000" + "02"
                                  + AiSlotHex + HumanSlotHex + "01" + "b61c" + "4200000000000000" + "20" + Repeat("07", 32) + "01" + "04" + "3c00" + "01" + "01" + "01";
            var hex = beforeCosmetics + "02" + "00" + "00";
            Assert.AreEqual(hex, Hex(setup.Write));
            var back = RaceSetup.Read(Reader(hex));
            Assert.AreEqual(1, back.aiHost);
            Assert.IsTrue(back.grid[0].ai);
            Assert.AreEqual(60, back.finishWait);
            Assert.IsTrue(back.endAtLine);
            Assert.IsTrue(back.slipstream);
            Assert.IsTrue(back.ghostItems);
            Assert.IsFalse(back.LastManStanding);
            Assert.AreEqual(hex, Hex(back.Write));
            // A server without cosmetics ends the setup before them.
            var old = RaceSetup.Read(Reader(beforeCosmetics));
            Assert.AreEqual(0, old.grid[1].cosmetics.Count);
            Assert.AreEqual(hex, Hex(old.Write));
        }

        // The trailing lists of TestRaceSetupCosmetics and the cosmetics of TestSetLoadoutCosmetics in cosmetics_test.go.
        [Test]
        public void CosmeticsMatchGo()
        {
            var cape = new Cosmetics.CosmeticChoice("a", new Color32(1, 2, 3, 4));
            Assert.AreEqual("01" + "0161" + "01020304", Hex(w => CosmeticWire.Write(w, new[] { cape }, RaceProtocol.MaxContentId)));
            var setup = new RaceSetup { trackId = "t", aiHost = RaceProtocol.NoSlot, udpKey = new byte[RaceProtocol.UdpKeySize] };
            setup.grid.Add(new RaceSlot { slot = 0, characterId = "c", kartId = "k", ai = true });
            setup.grid.Add(new RaceSlot { slot = 1, accountId = 9, username = "u", characterId = "c", kartId = "k" });
            setup.grid[1].cosmetics.Add(cape);
            var hex = Hex(setup.Write);
            StringAssert.EndsWith("02" + "00" + "01" + "0161" + "01020304", hex);
            var back = RaceSetup.Read(Reader(hex));
            Assert.AreEqual(0, back.grid[0].cosmetics.Count);
            Assert.AreEqual("a", back.grid[1].cosmetics[0].id);
            Assert.AreEqual(new Color32(1, 2, 3, 4), back.grid[1].cosmetics[0].color);
        }

        // Ids the server would drop are not sent, nor more than the list holds.
        [Test]
        public void CosmeticsSendOnlyContentIds()
        {
            var worn = new[] { new Cosmetics.CosmeticChoice("bad id", default), new Cosmetics.CosmeticChoice("", default) };
            Assert.AreEqual("00", Hex(w => CosmeticWire.Write(w, worn, RaceProtocol.MaxContentId)));
            var many = new Cosmetics.CosmeticChoice[CosmeticWire.MaxCosmetics + 2];
            for (var i = 0; i < many.Length; i++) many[i] = new Cosmetics.CosmeticChoice("m.c" + i, default);
            var back = CosmeticWire.Read(Reader(Hex(w => CosmeticWire.Write(w, many, RaceProtocol.MaxContentId))), RaceProtocol.MaxContentId);
            Assert.AreEqual(CosmeticWire.MaxCosmetics, back.Count);
        }

        [Test]
        public void LastManStandingSetupRoundTrips()
        {
            var setup = new RaceSetup { raceId = 1, lobbyId = 2, trackId = "t", mode = 2, laps = 4, udpKey = new byte[RaceProtocol.UdpKeySize] };
            Assert.AreEqual(30, setup.finishWait);
            Assert.IsTrue(setup.ghostItems);
            setup.slipstream = false;
            setup.itemOdds.Add(new RaceOdds { powerupId = "pack.item", percent = 2.5f });
            var back = RaceSetup.Read(Reader(Hex(setup.Write)));
            Assert.AreEqual(2.5f, back.itemOdds[0].percent);
            Assert.IsTrue(back.LastManStanding);
            Assert.IsFalse(back.Battle);
            Assert.AreEqual(4, back.laps);
            Assert.AreEqual(30, back.finishWait);
            Assert.IsFalse(back.endAtLine);
            Assert.IsFalse(back.slipstream);
            Assert.IsTrue(back.ghostItems);
        }

        [Test]
        public void LapListsHoldAHundredLaps()
        {
            Assert.AreEqual(100, RaceProtocol.MaxLaps);
            var finished = new PlayerFinished { raceId = 1, slot = 2, finishMs = 3 };
            for (var i = 0; i < 100; i++) finished.lapMs.Add(i);
            var back = PlayerFinished.Read(Reader(Hex(finished.Write)));
            Assert.AreEqual(100, back.lapMs.Count);
            Assert.AreEqual(99, back.lapMs[99]);
            finished.lapMs.Add(100);
            Assert.Throws<ArgumentException>(() => Hex(finished.Write));
        }

        [Test]
        public void RaceLoadedMatchesGo()
        {
            // Race 1 on track version 2, variant "core.night", 3 laps, no boxes, pool, specials, effects or random specials.
            var hex = "0100000000000000" + "02000000" + "0a636f72652e6e69676874" + "03" + "00" + "00" + "00" + "00" + "0000" + "00" + "00" + "00";
            var loaded = new RaceLoaded { raceId = 1, trackVersion = 2, variant = "core.night", laps = 3 };
            Assert.AreEqual(hex, Hex(loaded.Write));
            var back = RaceLoaded.Read(Reader(hex));
            Assert.AreEqual(2, back.trackVersion);
            Assert.AreEqual("core.night", back.variant);
            Assert.AreEqual(hex, Hex(back.Write));
        }

        [Test]
        public void LiveChecksRecognizeSlipstreamAfterALargeModEffectTable()
        {
            var pack = AssetDatabase.LoadAssetAtPath<ContentPack>("Packages/org.mhkose.sdk/Settings/Game.asset");
            var boost = (StatusEffectDefinition)pack.content.Find(d => d != null && d.Id == KartSlipstream.EffectId);
            var effects = new EffectSet(id => id == KartSlipstream.EffectId ? boost : null);
            var loaded = new RaceLoaded();
            for (var i = 0; i < 80; i++) loaded.effects.Add($"a.mod.effect{i}");
            loaded.effects.Add(KartSlipstream.EffectId);

            var map = typeof(RemoteKartChecks).GetMethod("MapEffectBits", BindingFlags.NonPublic | BindingFlags.Static);
            var bits = (ulong[])map.Invoke(null, new object[] { effects, loaded.effects });
            var active = effects.Describe(bits[loaded.effects.Count - 1]);
            Assert.IsFalse(active.unknown);
            Assert.IsTrue(active.speedBoost);
            Assert.Greater(active.maxSpeed, 1f);
            Assert.Greater(active.acceleration, 1f);
            Assert.IsTrue(effects.Describe(bits[0]).unknown);
        }

        [Test]
        public void PushesMatchGo()
        {
            var granted = ItemGranted.Read(Reader("0100000000000000" + "0200" + "0170" + "03" + "04000000" + "05"));
            Assert.AreEqual(5, granted.slot);
            Assert.AreEqual("p", granted.powerupId);
            Assert.AreEqual(4, ItemDenied.Read(Reader("0100000000000000" + "0200" + "03" + "04")).slot);
            var host = AiHost.Read(Reader("0100000000000000" + "07"));
            Assert.AreEqual(7, host.slot);
            Assert.AreEqual(RaceProtocol.AiHost, host.Type);
        }

        [Test]
        public void NotifiesMatchGo()
        {
            Assert.AreEqual("0100000000000000" + "0200" + "03000000" + "0000803f" + "00000000" + "00000000" + "ff",
                Hex(new ItemPickup { raceId = 1, boxId = 2, tick = 3, pos = new Vector3(1, 0, 0) }.Write));
            Assert.AreEqual("0100000000000000" + "02000001" + "03000000" + Repeat("00", 12) + Repeat("00", 12) + "0000803f" + "01" + "ff" + "00",
                Hex(new ItemUse { raceId = 1, useId = ItemUse.UseId(0, 2), tick = 3, rot = new Quaternion(0, 0, 0, 1), backwards = true, slot = 0 }.Write));
            Assert.AreEqual("0100000000000000" + "02" + "01000003" + "0165" + "04000000" + "00",
                Hex(new HitTaken { raceId = 1, attackerSlot = 2, useId = ItemUse.UseId(2, 1), effectId = "e", tick = 4, slot = 0 }.Write));
            var finished = new Finished { raceId = 1, finishMs = 60000, tick = 3600, slot = 1 };
            finished.lapMs.Add(20000);
            Assert.AreEqual("0100000000000000" + "60ea0000" + "01" + "204e0000" + "100e0000" + "01", Hex(finished.Write));
            Assert.AreEqual("0100000000000000" + "ff" + "09000000" + "02", Hex(new EliminatedSelf { raceId = 1, tick = 9, slot = 2 }.Write));
        }

        [Test]
        public void AiStatesMatchGo()
        {
            var first = new KartState { tick = 3, lap = 2, raceDistance = 1234.5f, health = 100 };
            var second = new KartState { tick = 3, lap = 1, raceDistance = 0.5f };
            second.effects.Add(1);
            var w = new WireWriter();
            w.U8(2);
            RaceWire.U8(w, 0);
            first.Write(w);
            RaceWire.U8(w, 3);
            second.Write(w);
            const string Pose = "03000000" + "000000000000000000000000" + "000000000000ff7f" + "000000000000" + "000000";
            Assert.AreEqual("02" + "00" + Pose + "02" + "00509a44" + "64" + "00" + "03" + Pose + "01" + "0000003f" + "00" + "01" + "0100",
                ToHex(w.ToArray()));
            // The datagram packing counts on the encoded size: everything but the count and the two slots.
            Assert.AreEqual(first.EncodedSize + second.EncodedSize, w.Length - 3);
        }

        static string Repeat(string s, int n) => string.Concat(System.Linq.Enumerable.Repeat(s, n));

        static string Hex(Action<WireWriter> write)
        {
            var w = new WireWriter();
            write(w);
            return ToHex(w.ToArray());
        }

        static string ToHex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();

        static WireReader Reader(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (var i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return new WireReader(bytes);
        }
    }
}
