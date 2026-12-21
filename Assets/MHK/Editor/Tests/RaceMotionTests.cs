using System;
using System.Collections.Generic;
using System.Reflection;
using MHK.Core;
using MHK.Karts;
using MHK.Online;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MHK.Tests
{
    public class RaceMotionTests
    {
        static readonly Type Udp = typeof(OnlineRace).Assembly.GetType("MHK.Online.OnlineRaceUdp", true);

        [Test]
        public void StateAndEpochMatchGo()
        {
            var state = new KartState { cursor = 4, tick = 5, health = 42, effects = { 2 } };
            var w = new WireWriter();
            state.WriteMotion(w);
            Assert.AreEqual(state.MotionSize, w.Length);
            const string Kart = "04000000" + "05000000" + "000000000000000000000000" + "000000000000ff7f" + "0000000000000000000000000000" + "2a010200";
            Assert.AreEqual(Kart, Hex(w));
            var host = new WireWriter();
            new AiHost { raceId = 7, slot = 2, epoch = 3 }.Write(host);
            Assert.AreEqual("07000000000000000203000000", Hex(host));
            Assert.AreEqual(3u, AiHost.Read(new WireReader(host.ToArray())).epoch);
            var copy = new KartState();
            copy.ReadMotion(new WireReader(w.ToArray()));
            Assert.AreEqual(4u, copy.cursor);
            Assert.AreEqual(42, copy.health);
            CollectionAssert.AreEqual(new ushort[] { 2 }, copy.effects);
        }

        static string Hex(WireWriter w) => BitConverter.ToString(w.ToArray()).Replace("-", "").ToLowerInvariant();

        [Test]
        public void PackedMotionAccountsForEveryHeaderAndCursor()
        {
            var states = new List<KartState>();
            for (var i = 0; i < RaceProtocol.MaxRacers; i++)
            {
                var state = new KartState();
                for (ushort j = 0; j < (i % 3 == 0 ? 255 : 1); j++) state.effects.Add(j);
                states.Add(state);
            }
            var capacity = Udp.GetMethod("AiStatesCapacity");
            var reports = Udp.GetMethod("ReportCapacity");
            const int Head = RaceProtocol.UdpHeaderSize + RaceProtocol.UdpMacSize + 12 + 1;
            for (var start = 0; start < states.Count;)
            {
                var n = (int)capacity.Invoke(null, new object[] { states, start });
                Assert.Greater(n, 0);
                var bytes = Head;
                for (var i = start; i < start + n; i++) bytes += 1 + states[i].MotionSize;
                Assert.LessOrEqual(bytes, RaceProtocol.UdpMaxDatagram);
                start += n;
                if (start < states.Count) Assert.Greater(bytes + 1 + states[start].MotionSize, RaceProtocol.UdpMaxDatagram);
            }
            foreach (var state in states)
            {
                var n = (int)reports.Invoke(null, new object[] { state });
                var bytes = Head + state.MotionSize + n * ProjectileReport.Size;
                Assert.LessOrEqual(bytes, RaceProtocol.UdpMaxDatagram);
                Assert.Greater(bytes + ProjectileReport.Size, RaceProtocol.UdpMaxDatagram);
            }
        }

        [Test]
        public void SplitWorldReordersPerSlotAndDropsOldEpochEvenWhenQueued()
        {
            var type = Udp.GetNestedType("WorldStream", BindingFlags.NonPublic);
            var stream = Activator.CreateInstance(type, 7L, 1u);
            var read = type.GetMethod("Read");
            var take = type.GetMethod("TryReceive");
            var output = new object[1];
            bool Deliver(long race, uint epoch, uint seq, byte slot, int tick)
            {
                var w = new WireWriter();
                w.I64(race);
                w.U32(epoch);
                w.I64(1000);
                w.U8(1);
                w.U8(slot);
                w.U16(50);
                new KartState { tick = tick, health = 80 }.WriteMotion(w);
                return (bool)read.Invoke(stream, new object[] { new WireReader(w.ToArray()), seq, 1000.0 });
            }
            Assert.IsTrue(Deliver(7, 1, 4, 1, 0));
            Assert.IsTrue(Deliver(7, 1, 3, 0, 0));
            Assert.IsFalse(Deliver(7, 1, 2, 1, 0));
            Assert.IsTrue(Deliver(7, 1, 5, 1, 110));
            Assert.IsFalse(Deliver(7, 1, 4, 1, 112));
            Assert.IsFalse(Deliver(7, 1, 6, 1, 110));
            Assert.IsFalse(Deliver(7, 1, 7, 1, 0));
            type.GetField("Epoch").SetValue(stream, 3u);
            Assert.IsFalse(Deliver(7, 1, 99, 1, 151));
            Assert.IsFalse(Deliver(8, 3, 100, 1, 153));
            Assert.IsTrue(Deliver(7, 3, 8, 1, 108));
            Assert.IsTrue((bool)take.Invoke(stream, output));
            var state = (KartState)output[0].GetType().GetField("state").GetValue(output[0]);
            Assert.AreEqual(108, state.tick);
            Assert.IsFalse((bool)take.Invoke(stream, output));
        }
    }

    public class RaceMotionPlaybackTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo Instance = typeof(GameRoot).GetField("instance", BindingFlags.NonPublic | BindingFlags.Static);
        readonly List<Kart> karts = new();
        GameObject root;
        GameConfig config;
        GameRoot previous;
        OnlineRace race;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Motion playback");
            root.transform.position = Vector3.up * 900;
            previous = (GameRoot)Instance.GetValue(null);
            var game = root.AddComponent<GameRoot>();
            Instance.SetValue(null, game);
            config = ScriptableObject.CreateInstance<GameConfig>();
            config.maxHealth = 100;
            Set(game, nameof(GameRoot.Config), config);
            race = root.AddComponent<OnlineRace>();
            Set(race, nameof(OnlineRace.Setup), new RaceSetup { raceId = 7, yourSlot = 2, aiHost = 1 });
            Set(race, nameof(OnlineRace.AiHostSlot), 1);
            Set(race, nameof(OnlineRace.Epoch), 1u);
            typeof(OnlineRace).GetField("ending", Private).SetValue(race, true);
            typeof(OnlineRace).GetField("goServerMs", Private).SetValue(race, 1000L);
            ((HashSet<int>)typeof(OnlineRace).GetField("aiSlots", Private).GetValue(race)).Add(0);
        }

        [TearDown]
        public void TearDown()
        {
            Call(race, "ReleaseSentKarts");
            foreach (var kart in karts)
            {
                Call(kart.Physics, "OnDisable");
                Call(kart.Physics, "OnDestroy");
            }
            karts.Clear();
            Instance.SetValue(null, previous);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(config);
        }

        Kart Spawn(int slot)
        {
            var go = new GameObject("Kart " + slot);
            go.transform.SetParent(root.transform, false);
            var kart = go.AddComponent<Kart>();
            go.layer = GameLayers.Kart;
            karts.Add(kart);
            Call(kart, "Awake");
            Call(kart.Physics, "Awake");
            Call(kart.Effects, "Awake");
            kart.Physics.Profile = AssetDatabase.LoadAssetAtPath<KartPhysicsProfile>("Packages/org.mhkose.sdk/Settings/DefaultKartPhysics.asset");
            if (slot != race.LocalSlot && !race.IsAi(slot)) RemoteKart.Attach(kart, slot, race);
            race.Register(slot, kart);
            return kart;
        }

        static KartState Pose(int tick, float z) => new()
        {
            tick = tick, pos = new Vector3(0, 900, z), vel = Vector3.forward * 6f, raceDistance = z, lap = 2, health = 71,
            flags = KartStateFlags.Headlights | KartStateFlags.ControlsEnabled,
        };

        static void Receive(RemoteKart remote, KartState state, double arrival) =>
            remote.Push(state, arrival / 60.0, arrival * 1000.0 / 60.0);

        static void Step(RemoteKart remote, double tick) => Call(remote, "Step", tick / 60.0, tick);

        [Test]
        public void JitterLossAndReorderingUseServerTimeThenHoldAndSignalLag()
        {
            var kart = Spawn(1);
            var remote = kart.GetComponent<RemoteKart>();
            var other = Spawn(0).GetComponent<RemoteKart>();
            Receive(remote, Pose(90, 9), 92);
            Receive(remote, Pose(94, 9.4f), 95); // tick 92 lost
            Receive(remote, Pose(98, 9.8f), 99);
            Receive(remote, Pose(96, 55), 100); // late
            Step(remote, 101);
            Assert.That(kart.Progress.RaceDistance, Is.EqualTo(9.5f).Within(0.001f));
            Assert.That(kart.Physics.ForwardSpeed, Is.EqualTo(6f).Within(0.001f));
            Step(remote, 200);
            var stopped = kart.Physics.Body.position.z;
            Assert.That(stopped, Is.InRange(9.8f, 11.9f));
            Assert.AreEqual(0, kart.Physics.ForwardSpeed);
            Step(remote, 300);
            Assert.AreEqual(stopped, kart.Physics.Body.position.z);
            Receive(other, Pose(298, 20), 300);
            Assert.IsTrue((bool)Call(race, "HasStaleMotion", 5000.0, 300.0));
            Assert.IsFalse(race.LocalLeft);
            Receive(remote, Pose(298, 30), 300);
            Step(remote, 300);
            Assert.AreEqual(30, kart.Physics.Body.position.z);
            Assert.IsFalse((bool)Call(race, "HasStaleMotion", 5000.0, 300.0));
        }

        [TestCase(true, 10.5f)]
        [TestCase(false, 80f)]
        public void RespawnOrUnflaggedTeleportNeverSweepsTheOldPose(bool cut, float destination)
        {
            var kart = Spawn(1);
            var remote = kart.GetComponent<RemoteKart>();
            Receive(remote, Pose(100, 10), 101);
            Step(remote, 110);
            var next = Pose(102, destination);
            if (cut) next.flags |= KartStateFlags.Cut;
            Receive(remote, next, 111);
            Step(remote, 111);
            Assert.That(kart.Physics.Body.position.z, Is.EqualTo(destination).Within(0.001f));
            Assert.AreEqual(0, kart.Physics.ForwardSpeed);
            Assert.AreEqual(next.pos, (Vector3)Call(kart.Physics, "RemoteContactPosition", Vector3.zero));
        }

        [Test]
        public void FollowingANewOwnerResetsTheClockEvenWhenTheNewTickIsLower()
        {
            var kart = Spawn(0);
            var remote = kart.GetComponent<RemoteKart>();
            Receive(remote, Pose(120, 12), 122);
            Step(remote, 130);
            Call(race, "ChangeAiHost", 3, 2u);
            var held = kart.Physics.Body.position;
            Step(remote, 160);
            Assert.AreEqual(held, kart.Physics.Body.position);
            Assert.AreEqual(0, kart.Physics.ForwardSpeed);
            Receive(remote, Pose(118, 9), 161);
            Step(remote, 161);
            Assert.AreEqual(9, kart.Physics.Body.position.z);
            Assert.AreEqual(0, kart.Physics.ForwardSpeed);
        }

        [Test]
        public void HandoverWaitsForAuthoritativePoseAndResumesWithoutThePredictedVelocity()
        {
            var ai = Spawn(0);
            var remote = ai.GetComponent<RemoteKart>();
            Receive(remote, Pose(150, 15), 152);
            Step(remote, 160);
            Call(race, "ChangeAiHost", 2, 2u);
            Assert.IsTrue(ai.IsRemote);
            Assert.IsFalse(race.IsAiHost);
            Assert.AreEqual(0, ai.Physics.ForwardSpeed);
            var accepted = Pose(149, 12);
            accepted.rot = Quaternion.Euler(0, 60, 0);
            accepted.vel = new Vector3(2f, 1f, 3f);
            Call(race, "RestoreMotion", 0, accepted);
            Call(race, "CompleteMotionRecovery");
            Assert.IsTrue(race.IsAiHost);
            Assert.IsFalse(ai.IsRemote);
            Assert.IsFalse(ai.Progress.Mirror);
            AssertPose(ai, accepted);
            Call(race, "ChangeAiHost", 1, 1u);
            Assert.IsTrue(race.IsAiHost);
            Assert.AreEqual(2u, race.Epoch);
        }

        [Test]
        public void ReconnectRestoresHumanPoseAndHealthWithoutCountingAFalseCrossing()
        {
            var local = Spawn(2);
            local.Physics.Body.linearVelocity = Vector3.left * 10;
            var state = Pose(96, 123);
            Call(race, "RestoreMotion", 2, state);
            AssertPose(local, state);
            Assert.IsFalse(local.Progress.Finished);
            Assert.IsFalse(local.Progress.Remote);
        }

        static void AssertPose(Kart kart, KartState state)
        {
            Assert.AreEqual(state.pos, kart.Physics.Body.position);
            Assert.Less(Quaternion.Angle(state.rot, kart.Physics.Body.rotation), 0.1f);
            Assert.AreEqual(state.vel, kart.Physics.Body.linearVelocity);
            Assert.That(kart.Physics.ForwardSpeed, Is.EqualTo(Vector3.Dot(state.vel, state.rot * Vector3.forward)).Within(0.001f));
            Assert.AreEqual(state.lap, kart.Progress.Lap);
            Assert.AreEqual(state.raceDistance, kart.Progress.RaceDistance);
            Assert.AreEqual(state.health, kart.Health);
            Assert.IsTrue(kart.ControlsEnabled && kart.Headlights);
        }

        static void Set(object o, string property, object value) => o.GetType().GetProperty(property).SetValue(o, value);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, Private).Invoke(o, args);
    }
}
