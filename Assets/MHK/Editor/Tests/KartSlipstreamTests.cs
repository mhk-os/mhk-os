using System;
using System.Collections.Generic;
using System.Reflection;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MHK.Tests
{
    public class KartSlipstreamTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly Vector3 Origin = new(20000f, 600f, 20000f);
        GameObject root;
        RaceManager race;
        StatusEffectDefinition boost;
        Kart leader, follower;
        BoxCollider road;
        Action step;
        int ChargeTicks => Mathf.CeilToInt(1f / Time.fixedDeltaTime);

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Slipstream tests");
            race = root.AddComponent<RaceManager>();
            Set(race, nameof(RaceManager.TrackRuntime), root.AddComponent<TrackRuntime>());
            Set(race, nameof(RaceManager.Session), new GameSession { slipstream = true });
            Set(race, nameof(RaceManager.Phase), RacePhase.Racing);
            Set(race, nameof(RaceManager.ClockRunning), true);
            var pack = AssetDatabase.LoadAssetAtPath<ContentPack>("Packages/org.mhkose.sdk/Settings/Game.asset");
            boost = (StatusEffectDefinition)pack.content.Find(d => d != null && d.Id == KartSlipstream.EffectId);
            var type = typeof(KartSlipstream).Assembly.GetType("MHK.Karts.SlipstreamField");
            var field = root.AddComponent(type);
            type.GetField("race", Private).SetValue(field, race);
            type.GetField("boost", Private).SetValue(field, boost);
            step = (Action)type.GetMethod("FixedUpdate", Private).CreateDelegate(typeof(Action), field);
            road = Box(new Vector3(0f, -0.8f, 8f), new Vector3(20f, 1f, 30f));
            leader = AddKart(10f);
            follower = AddKart(0f);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void FullSecondRaisesSpeedWithoutLockingControlsAndCannotChain()
        {
            Advance(ChargeTicks - 1);
            Assert.That(follower.Slipstream.Charge, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.AreEqual(1f, follower.Effects.MaxSpeedMultiplier);
            step();
            Assert.IsTrue(follower.Effects.Has(boost));
            Assert.Greater(follower.Effects.MaxSpeedMultiplier, 1f);
            Assert.Greater(follower.Effects.AccelerationMultiplier, 1f);
            Assert.IsFalse(follower.Effects.ForceThrottle || follower.Effects.ControlsLocked);
            Assert.IsFalse(leader.Effects.Has(boost));

            typeof(KartEffects).GetMethod("Tick", Private).Invoke(follower.Effects, new object[] { boost.duration });
            Advance(Mathf.CeilToInt(2f / Time.fixedDeltaTime));
            Assert.AreEqual(0f, follower.Slipstream.Charge);
            Assert.AreEqual(1f, follower.Effects.MaxSpeedMultiplier);
            Advance(ChargeTicks);
            Assert.IsTrue(follower.Effects.Has(boost));
        }

        [TestCase(0f, 0f, 2f, 8f, 0f, true)]
        [TestCase(0f, 0f, 18f, 20f, 0f, true)]
        [TestCase(0f, 0f, 18.1f, 20f, 0f, false)]
        [TestCase(0f, 0f, 1.9f, 20f, 0f, false)]
        [TestCase(0f, 0f, -5f, 20f, 0f, false)]
        [TestCase(0f, 0f, 10f, 7.9f, 0f, false)]
        [TestCase(0f, 0f, 10f, -20f, 0f, false)]
        [TestCase(0f, 0f, 10f, 20f, 180f, false)]
        [TestCase(0f, 0f, 10f, 20f, 45f, false)]
        [TestCase(0f, 2f, 10f, 20f, 0f, false)]
        [TestCase(2.2f, 0f, 10f, 20f, 0f, false)]
        public void OnlyMovingKartsInTheSameWakeCharge(float x, float y, float z, float speed, float yaw, bool expected)
        {
            var body = leader.Physics.Body;
            body.position = Origin + new Vector3(x, y, z);
            body.rotation = Quaternion.Euler(0f, yaw, 0f);
            body.linearVelocity = body.rotation * Vector3.forward * speed;
            step();
            Assert.AreEqual(expected, follower.Slipstream.Charge > 0f);
        }

        [Test]
        public void AWallButNotATriggerBlocksTheWake()
        {
            var wall = Box(new Vector3(0f, 1f, 5f), new Vector3(6f, 3f, 0.3f));
            Physics.SyncTransforms();
            step();
            Assert.Zero(follower.Slipstream.Charge);
            wall.isTrigger = true;
            step();
            Assert.AreSame(leader, follower.Slipstream.Leader);
        }

        [Test]
        public void JumpOverLowerRoadDoesNotCarryTheWake()
        {
            road.transform.position += Vector3.down * 5f;
            Box(Vector3.down * 0.8f, new Vector3(8f, 1f, 4f));
            Box(new Vector3(0f, -0.8f, 10f), new Vector3(8f, 1f, 4f));
            Physics.SyncTransforms();
            step();
            Assert.Zero(follower.Slipstream.Charge);
        }

        [Test]
        public void ANewLeaderOrTeleportRestartsTheCharge()
        {
            Advance(ChargeTicks - 1);
            var replacement = AddKart(12f);
            leader.IsGhost = true;
            step();
            Assert.AreSame(replacement, follower.Slipstream.Leader);
            Assert.IsFalse(follower.Effects.Has(boost));
            Assert.AreEqual(1f / ChargeTicks, follower.Slipstream.Charge);
            replacement.Physics.Teleport(Origin + Vector3.forward * 12f, Quaternion.identity);
            replacement.Physics.Body.linearVelocity = Vector3.forward * 20f;
            step();
            Assert.Zero(follower.Slipstream.Charge);
        }

        [Test]
        public void RemoteLeadersGiveLocalKartsAWakeButStandInsNeverLaunch()
        {
            Set(leader, nameof(Kart.IsRemote), true);
            Set(leader.Physics, nameof(KartPhysics.ForwardSpeed), 20f);
            leader.Physics.Body.linearVelocity = Vector3.zero;
            Set(follower, nameof(Kart.IsRemote), true);
            Set(follower.Physics, nameof(KartPhysics.ForwardSpeed), 20f);
            Advance(ChargeTicks);
            Assert.IsFalse(follower.Effects.Has(boost));
            Set(follower, nameof(Kart.IsRemote), false);
            step();
            Assert.AreEqual(1f / ChargeTicks, follower.Slipstream.Charge);
            Advance(ChargeTicks - 1);
            Assert.IsTrue(follower.Effects.Has(boost));
        }

        [Test]
        public void GapsGhostsAndInactiveRacesDiscardPartialCharge()
        {
            step();
            Assert.Greater(follower.Slipstream.Charge, 0f);
            Set(leader.Physics, nameof(KartPhysics.IsGrounded), false);
            step();
            Assert.Zero(follower.Slipstream.Charge);
            Set(leader.Physics, nameof(KartPhysics.IsGrounded), true);
            follower.IsGhost = true;
            step();
            Assert.Zero(follower.Slipstream.Charge);
            follower.IsGhost = false;
            race.Session.mode = GameMode.TimeTrial;
            step();
            Assert.Zero(follower.Slipstream.Charge);
            race.Session.mode = GameMode.SingleRace;
            Set(race, nameof(RaceManager.Phase), RacePhase.Countdown);
            step();
            Assert.Zero(follower.Slipstream.Charge);
            Set(race, nameof(RaceManager.Phase), RacePhase.Racing);
            Advance(ChargeTicks);
            Assert.IsTrue(follower.Effects.Has(boost));
            race.Session.slipstream = false;
            step();
            Assert.IsFalse(follower.Effects.Has(boost));
        }

        Kart AddKart(float z)
        {
            var go = new GameObject("Racer") { layer = GameLayers.Kart };
            go.transform.SetParent(root.transform, false);
            go.transform.position = Origin + Vector3.forward * z;
            var kart = go.AddComponent<Kart>();
            Awake(kart);
            Awake(kart.Physics);
            Awake(kart.Effects);
            kart.ControlsEnabled = true;
            Set(kart.Physics, nameof(KartPhysics.IsGrounded), true);
            kart.Physics.Body.linearVelocity = Vector3.forward * 20f;
            ((List<Kart>)race.Karts).Add(kart);
            return kart;
        }

        BoxCollider Box(Vector3 offset, Vector3 size)
        {
            var go = new GameObject("Track") { layer = GameLayers.Track };
            go.transform.SetParent(root.transform, false);
            go.transform.position = Origin + offset;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        void Advance(int count)
        {
            for (var i = 0; i < count; i++) step();
        }

        static void Awake(object obj) => obj.GetType().GetMethod("Awake", Private).Invoke(obj, null);
        static void Set(object obj, string property, object value) => obj.GetType().GetProperty(property).SetValue(obj, value);
    }
}
