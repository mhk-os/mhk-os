using System.Collections.Generic;
using System.Reflection;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using MHK.Powerups;
using MHK.Race;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MHK.Tests
{
    public class OnlineKartContactTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        static readonly Vector3 Origin = new(0f, 900f, 0f);
        static readonly int RamUse = ItemUse.UseId(1, 2);
        static readonly int ShrinkUse = ItemUse.UseId(1, 1);
        readonly List<Kart> karts = new();
        GameObject root;
        GameRoot previousRoot;
        RaceManager previousRace;
        GameConfig config;
        ContentPack pack;
        OnlineRace race;
        Kart local, remote;
        RemoteKart standIn;
        StatusEffectDefinition ram, spin, shrink, squash;
        PowerupDefinition ramItem, shrinkItem;
        uint sequence;

        [SetUp]
        public void SetUp()
        {
            previousRace = RaceManager.Current;
            root = new GameObject("Online kart contacts");
            root.transform.position = Origin;
            var game = root.AddComponent<GameRoot>();
            previousRoot = (GameRoot)typeof(GameRoot).GetField("instance", Static).GetValue(null);
            typeof(GameRoot).GetField("instance", Static).SetValue(null, game);
            config = ScriptableObject.CreateInstance<GameConfig>();
            config.maxHealth = 100;
            Set(game, nameof(GameRoot.Config), config);
            pack = ScriptableObject.CreateInstance<ContentPack>();
            ram = Effect("ram");
            ram.hostile = false;
            ram.ploughsThrough = true;
            ram.blocksHostileEffects = true;
            spin = Effect("rammed");
            spin.lockControls = true;
            ram.auraEffect = spin;
            ram.auraRadius = 1.75f;
            squash = Effect("crushed");
            squash.runOver = squash.freezeKart = squash.respawnOnEnd = true;
            squash.verticalScale = 0.2f;
            shrink = Effect("shrunk");
            shrink.scaleMultiplier = 0.27f;
            shrink.endOnRespawn = true;
            shrink.attachedVfxPrefab = Child("Crushable");
            var crush = shrink.attachedVfxPrefab.AddComponent<CrushOnKartContact>();
            typeof(CrushOnKartContact).GetField("crushEffect", Private).SetValue(crush, squash);
            sequence = 0;
            ramItem = ScriptableObject.CreateInstance<PowerupDefinition>();
            ramItem.name = "test.ram";
            ramItem.usePrefab = Child("Ram");
            ramItem.usePrefab.AddComponent<SelfEffectPowerup>().effects = new[] { ram };
            shrinkItem = ScriptableObject.CreateInstance<PowerupDefinition>();
            shrinkItem.name = "test.ray";
            shrinkItem.usePrefab = Child("Shrink ray");
            var shot = shrinkItem.usePrefab.AddComponent<StraightProjectile>();
            typeof(ProjectileBehaviour).GetField("hitEffect", Private).SetValue(shot, shrink);
            pack.content.Add(ramItem);
            pack.content.Add(shrinkItem);
            var content = new ContentRegistry();
            content.RegisterRoot(pack);
            Set(game, nameof(GameRoot.Content), content);

            race = root.AddComponent<OnlineRace>();
            Set(race, nameof(OnlineRace.Setup), new RaceSetup { yourSlot = 0 });
            Set(race, nameof(OnlineRace.PlanRevision), 1u);
            Set(race, nameof(OnlineRace.Loaded), new RaceLoaded
            {
                effects = { ram.Id, shrink.Id, squash.Id, spin.Id },
                pool = { new PoolEntry { powerupId = ramItem.Id }, new PoolEntry { powerupId = shrinkItem.Id } },
            });
            Invoke(race, "BuildContactRules", race.Loaded);
            // No connection or scene-wide item box indexing in edit mode.
            typeof(OnlineRace).GetField("ending", Private).SetValue(race, true);
            typeof(OnlineRace).GetProperty(nameof(OnlineRace.Current)).SetValue(null, race);
            typeof(OnlineItems).GetField("race", Static).SetValue(null, race);
            local = AddKart(0);
            remote = AddKart(1);
            standIn = RemoteKart.Attach(remote, 1, race);
            race.Register(1, remote);
        }

        [TearDown]
        public void TearDown()
        {
            Items("Stop");
            typeof(OnlineRace).GetProperty(nameof(OnlineRace.Current)).SetValue(null, null);
            typeof(RaceManager).GetProperty(nameof(RaceManager.Current)).SetValue(null, previousRace);
            typeof(GameRoot).GetField("instance", Static).SetValue(null, previousRoot);
            foreach (var k in karts)
            {
                foreach (var crush in k.GetComponentsInChildren<CrushOnKartContact>()) Invoke(crush, "OnDisable");
                Invoke(k, "OnDisable");
                Invoke(k.Physics, "OnDisable");
                Invoke(k.Physics, "OnDestroy");
            }
            karts.Clear();
            Object.DestroyImmediate(root);
            foreach (var effect in pack.content) Object.DestroyImmediate(effect);
            Object.DestroyImmediate(pack);
            Object.DestroyImmediate(config);
        }

        void ConfigureCollisions(RacerCollisionMode mode) =>
            typeof(KartPhysics).GetMethod("ConfigureRacerCollisions", Static).Invoke(null, new object[] { karts, mode });

        [Test]
        public void PowerupHitsLetRacersPassUntilBothRecover()
        {
            var third = AddKart(2);
            var held = Effect("held");
            held.freezeKart = true;
            ConfigureCollisions(RacerCollisionMode.PowerupStops);
            var a = local.Physics.Chassis;
            var b = remote.Physics.Chassis;
            var c = third.Physics.Chassis;
            Assert.IsFalse(Physics.GetIgnoreCollision(a, b));
            local.Effects.Apply(held);
            Assert.IsTrue(local.Effects.Frozen);
            Assert.IsFalse(Physics.GetIgnoreCollision(a, b), "A track hazard is not a powerup");
            local.Effects.Remove(held);
            local.Effects.Apply(spin, local, usage: 1);
            Assert.IsFalse(local.Effects.Frozen);
            Assert.IsTrue(Physics.GetIgnoreCollision(a, b), "A spinning kart is affected even while it still moves");
            local.Effects.Remove(spin);
            Assert.IsFalse(Physics.GetIgnoreCollision(a, b));

            remote.Effects.ShowRemote(held, local, usage: 2);
            Assert.IsTrue(Physics.GetIgnoreCollision(a, b));
            Assert.IsTrue(Physics.GetIgnoreCollision(b, c));
            Assert.IsFalse(Physics.GetIgnoreCollision(a, c));
            local.Effects.Apply(held, local, usage: 3);
            remote.Effects.Remove(held);
            Assert.IsTrue(Physics.GetIgnoreCollision(a, b));
            Assert.IsFalse(Physics.GetIgnoreCollision(b, c));
            local.Effects.Remove(held);
            Assert.IsFalse(Physics.GetIgnoreCollision(a, b));
            Assert.IsFalse(Physics.GetIgnoreCollision(a, c));
        }

        [TestCase("Slip", false)]
        [TestCase("SpinOut", true)]
        [TestCase("Blast", true)]
        public void HitsLetRacersPassUnlessTheKartOnlySlips(string reaction, bool passes)
        {
            var hit = Effect("hit");
            hit.reaction = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(
                $"Packages/org.mhkose.sdk/Settings/Reactions/{reaction}.asset");
            Assert.IsNotNull(hit.reaction);
            ConfigureCollisions(RacerCollisionMode.PowerupStops);
            remote.Effects.ShowRemote(hit, local, usage: 1);
            Assert.AreEqual(passes, Physics.GetIgnoreCollision(local.Physics.Chassis, remote.Physics.Chassis));
        }

        [Test]
        public void ProtectiveBuffsKeepTheOwnerSolid()
        {
            var shield = Effect("shield");
            shield.hostile = false;
            shield.blocksHostileEffects = true;
            ConfigureCollisions(RacerCollisionMode.PowerupStops);
            remote.Effects.ShowRemote(shield, remote, usage: 1);
            Assert.IsTrue(remote.Effects.Shielded);
            Assert.IsFalse(Physics.GetIgnoreCollision(local.Physics.Chassis, remote.Physics.Chassis));
        }

        [Test]
        public void WheelProbesPassThroughKartsHeldByPowerupsUntilTheyRecover()
        {
            var chassis = remote.Physics.Chassis;
            chassis.size = new Vector3(10f, 1f, 10f);
            chassis.center = Vector3.down * (local.Physics.RestHeight + 0.48f);
            ConfigureCollisions(RacerCollisionMode.PowerupStops);
            Physics.SyncTransforms();
            local.Physics.Step(default, Time.fixedDeltaTime);
            Assert.Greater(local.Physics.ContactCount, 0);

            var held = Effect("held");
            held.freezeKart = true;
            remote.Effects.ShowRemote(held, local, usage: 1);
            local.Physics.Step(default, Time.fixedDeltaTime);
            Assert.Zero(local.Physics.ContactCount);
            remote.Effects.Remove(held);
            local.Physics.Step(default, Time.fixedDeltaTime);
            Assert.Greater(local.Physics.ContactCount, 0);
        }

        [TestCase(RacerCollisionMode.On, false)]
        [TestCase(RacerCollisionMode.Off, true)]
        public void FixedCollisionRulesOnlyAffectRacerPairs(RacerCollisionMode mode, bool ignored)
        {
            ConfigureCollisions(mode);
            var held = Effect("held");
            held.freezeKart = true;
            remote.Effects.ShowRemote(held, local, usage: 1);
            var chassis = local.Physics.Chassis;
            Assert.AreEqual(ignored, Physics.GetIgnoreCollision(chassis, remote.Physics.Chassis));
            Assert.IsFalse(Physics.GetIgnoreCollision(chassis, Child("Wall").AddComponent<BoxCollider>()));
            var item = Child("Item").AddComponent<BoxCollider>();
            item.gameObject.layer = GameLayers.Item;
            Assert.IsFalse(Physics.GetIgnoreCollision(chassis, item));
            Assert.IsFalse(local.Physics.Intangible);
            Assert.IsTrue(local.Physics.Body.detectCollisions);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RemoteRamWaitsForOneSequencedDecision(bool shrunk)
        {
            if (shrunk) Shrink(local);
            var before = local.Health;
            Decide(1, 1, RamUse, ram, 0);
            Pose(-2f, 60f, plough: true);
            Assert.IsTrue(remote.Physics.RunOver);
            Assert.AreNotEqual(0, remote.Physics.Chassis.excludeLayers.value & GameLayers.KartMask);
            Pose(2f, 60f, tick: 4, plough: true);
            Invoke(remote.Effects, "ApplyAuras");
            var reaction = shrunk ? squash : spin;
            Assert.AreEqual(before, local.Health);
            Assert.IsFalse(local.Effects.Has(reaction));
            var hit = Decide(0, 1, RamUse, reaction, 17, 45);
            Assert.That(local.Health, Is.EqualTo(before - 17));
            Assert.AreEqual(0.75f, local.Effects.Active[local.Effects.Active.Count - 1].TimeLeft);
            Assert.AreSame(remote, local.Effects.LastAttacker);
            Assert.IsTrue(local.Effects.Has(reaction));
            Assert.IsFalse(local.Effects.Has(shrunk ? spin : squash));
            Assert.AreEqual(RamUse, local.Effects.Active[local.Effects.Active.Count - 1].Usage);

            local.Effects.Remove(reaction);
            Invoke(remote.Effects, "ApplyAuras");
            Invoke(race, "ApplyContact", hit);
            Assert.IsFalse(local.Effects.Has(reaction));
            Assert.AreEqual(before - 17, local.Health);
        }

        [Test]
        public void UdpAloneNeverArmsOrRevivesAnExpiredRam()
        {
            Pose(0.5f, 10f, plough: true);
            Assert.IsFalse(remote.Effects.Has(ram));
            Decide(1, 1, RamUse, ram, 0);
            Assert.IsTrue(remote.Effects.Has(ram));
            Invoke(remote.Effects, "ApplyAuras");
            Assert.AreEqual(100, local.Health);
            Invoke(race, "EndContact", new EffectEnded { slot = 1, effectId = ram.Id, useId = RamUse });
            remote.Effects.SyncRemote(new[] { ram });
            Assert.IsFalse(remote.Effects.Has(ram));
        }

        [Test]
        public void ShrinkRayWaitsForAuthorityAndCannotBeReplayed()
        {
            KartReactions.Apply(local, shrink, remote, usage: ShrinkUse);
            Assert.AreEqual(100, local.Health);
            Assert.IsFalse(local.Effects.Has(shrink));
            var initial = Decide(0, 1, ShrinkUse, shrink, 5);
            Decide(0, 1, RamUse, squash, 19);
            Invoke(race, "ApplyContact", initial);
            Assert.IsTrue(local.Effects.RunOverActive);
            Assert.IsFalse(local.Effects.Has(spin));
            Assert.AreEqual(76, local.Health);
        }

        [TestCase(RacerCollisionMode.On)]
        [TestCase(RacerCollisionMode.Off)]
        public void ShrunkVictimTakesOneSeparateRunOverFromAnOrdinaryRemoteKart(RacerCollisionMode mode)
        {
            ConfigureCollisions(mode);
            var crush = Shrink(local);
            var before = local.Health;
            Pose(-2f, 60f);
            Pose(2f, 60f, tick: 4);
            Assert.IsTrue(Touches(crush, remote));
            Invoke(crush, "FixedUpdate");
            Invoke(crush, "FixedUpdate");
            Assert.AreEqual(before, local.Health);
            var hit = Decide(0, 1, ShrinkUse, squash, (ushort)squash.damage);
            Invoke(race, "ApplyContact", hit);
            Assert.AreEqual(before - squash.damage, local.Health);
            Assert.IsTrue(local.Effects.RunOverActive);
            Assert.IsTrue(local.Effects.HasRespawnPending);
            Assert.AreSame(remote, local.Effects.LastAttacker);
            Assert.AreEqual(ShrinkUse, local.Effects.Active[1].Usage);
        }

        [TestCase(0.25f, 0f, false)]
        [TestCase(15f, 2f, false)]
        [TestCase(15f, 0f, true)]
        public void ASlowContactMissOrTeleportDoesNotCrush(float speed, float height, bool cut)
        {
            var crush = Shrink(local);
            var before = local.Health;
            Pose(cut ? -3f : 0f, speed, height: height);
            if (cut) Pose(3f, speed, tick: 4, cut: true);
            Assert.IsFalse(Touches(crush, remote));
            Invoke(crush, "FixedUpdate");
            Assert.IsFalse(local.Effects.RunOverActive);
            Assert.AreEqual(before, local.Health);
        }

        [Test]
        public void AttackerPassesThroughShrunkStandInButOnlyConfirmationAndSnapshotsChangeIt()
        {
            var crush = Shrink(remote);
            Pose(0.5f, 0f);
            Assert.IsTrue(remote.Physics.RunOver);
            local.Physics.Body.linearVelocity = Vector3.forward * 20f;
            var usage = ItemUse.UseId(0, 1);
            local.Effects.Apply(ram, local, usage: usage);
            Invoke(local.Effects, "ApplyAuras");
            Invoke(crush, "FixedUpdate");
            Assert.IsFalse(remote.Effects.Has(squash));
            Assert.AreEqual(100, remote.Health);

            var hit = Decide(1, 0, usage, squash, 20);
            Assert.IsTrue(remote.Effects.Has(squash));
            Assert.AreEqual(100, remote.Health);
            remote.SetRemoteHealth(80);
            Assert.AreEqual(80, remote.Health);
            remote.Effects.Remove(squash);
            Invoke(race, "ApplyContact", hit);
            Assert.IsFalse(remote.Effects.Has(squash));
        }

        [Test]
        public void ContactReportsAndRulesUseTheServersWireOrder()
        {
            var w = new WireWriter();
            new MHK.Online.Contact { raceId = 7, attackerSlot = 1, victimSlot = 2, useId = ItemUse.UseId(1, 3), tick = 60 }.Write(w);
            Assert.AreEqual("0700000000000000FF0102030000023C000000", System.BitConverter.ToString(w.ToArray()).Replace("-", ""));
            w = new WireWriter();
            new ContactRule
            {
                powerupId = "a", effectId = "b", reactionId = "c", kind = ContactRule.Shrink,
                flags = ContactFlags.BlockUse | ContactFlags.EndOnRespawn, durationTicks = 300, reactionTicks = 120,
                projectileTicks = 1800, radiusMm = 2500, minSpeedCm = 50, damage = 20, initialDamage = 10,
                dealtPermille = 1000, takenPermille = 1000, scalePermille = 270,
            }.Write(w);
            Assert.AreEqual("0161016201630284002C0178000807C409320014000A00E803E8030E01", System.BitConverter.ToString(w.ToArray()).Replace("-", ""));
        }

        [Test]
        public void ContactDecisionReadsAbsoluteDeadlineAndDamageFromServer()
        {
            var decision = ContactApplied.Read(new WireReader(new byte[]
            {
                7,0,0,0,0,0,0,0, 1,2, 3,0,0,2, 60,0,0,0, 150,0,0,0, 12,0,0,0, 4,115,112,105,110, 17,0,
            }));
            Assert.AreEqual(ItemUse.UseId(1, 3), decision.useId);
            Assert.AreEqual(12u, decision.sequence);
            Assert.AreEqual(150, decision.expires);
            Assert.AreEqual(17, decision.damage);
            Assert.AreEqual("spin", decision.effectId);
        }

        [Test]
        public void RequiredCrushCapabilityIsRejectedIfItsComponentIsMissing()
        {
            shrinkItem.requiredContact = ContactCapability.Shrink;
            Object.DestroyImmediate(shrink.attachedVfxPrefab.GetComponent<CrushOnKartContact>());
            StringAssert.Contains(shrinkItem.Id, OnlineRace.ContactProblem(GameRoot.Instance.Content, null));
            Invoke(race, "BuildContactRules", race.Loaded);
            StringAssert.Contains(shrinkItem.Id, race.Loaded.problem);
        }

        [Test]
        public void PlanUsesAuthoredTimingDamageAndRadius()
        {
            spin.damage = 33;
            spin.duration = 0.75f;
            ram.duration = 1.5f;
            ram.auraRadius = 1.25f;
            Invoke(race, "BuildContactRules", race.Loaded);
            var rule = race.Loaded.contactRules.Find(r => r.powerupId == ramItem.Id);
            Assert.AreEqual(90, rule.durationTicks);
            Assert.AreEqual(45, rule.reactionTicks);
            Assert.AreEqual(33, rule.damage);
            Assert.AreEqual(1250, rule.radiusMm);
            Assert.AreEqual(spin.Id, rule.reactionId);
        }

        [Test]
        public void PredictedSelfEffectReceivesItsDeadlineWithoutAnotherImpulse()
        {
            var use = ItemUse.UseId(0, 3);
            ram.forwardImpulse = 9f;
            local.Effects.Apply(ram, local, usage: use);
            var predicted = local.Physics.Body.linearVelocity;
            Decide(0, 0, use, ram, 0, 48);
            Assert.AreEqual(predicted, local.Physics.Body.linearVelocity);
            Assert.AreEqual(0.8f, local.Effects.Active[0].TimeLeft);
            Invoke(race, "EndContact", new EffectEnded { slot = 0, effectId = ram.Id, useId = ItemUse.UseId(0, 2) });
            Assert.IsTrue(local.Effects.Has(ram));
        }

        [Test]
        public void HandoverRestoresOnlyRemainingShrinkWithoutReplayingDamage()
        {
            Set(race, nameof(OnlineRace.AiHostSlot), 0);
            ((HashSet<int>)typeof(OnlineRace).GetField("aiSlots", Private).GetValue(race)).Add(2);
            var ai = AddKart(2);
            Decide(2, 1, ShrinkUse, shrink, 7);
            Invoke(race, "ClearContactEffects", 2);
            Invoke(race, "RestoreEffect", 2, shrink.Id, (uint)ShrinkUse, 1, 15u);
            Assert.AreEqual(0.25f, ai.Effects.Active[0].TimeLeft);
            Assert.AreEqual(ShrinkUse, ai.Effects.Active[0].Usage);
            Assert.AreEqual(93, ai.Health);
            Invoke(race, "ClearContactEffects", 2);
            Invoke(race, "RestoreEffect", 2, shrink.Id, (uint)ShrinkUse, 1, 0u);
            Assert.IsFalse(ai.Effects.Has(shrink));
            Assert.AreEqual(93, ai.Health);
        }

        [Test]
        public void HostedAiAndPlayerTakeTheSameUseIndependently()
        {
            Set(race, nameof(OnlineRace.AiHostSlot), 0);
            ((HashSet<int>)typeof(OnlineRace).GetField("aiSlots", Private).GetValue(race)).Add(2);
            var ai = AddKart(2);
            Shrink(ai);
            Decide(1, 1, RamUse, ram, 0);
            Pose(0.5f, 10f, plough: true);
            Invoke(remote.Effects, "ApplyAuras");
            Assert.AreEqual(100, local.Health);
            Assert.AreEqual(100 - shrink.damage, ai.Health);
            Decide(2, 1, RamUse, squash, (ushort)squash.damage);
            Decide(0, 1, RamUse, spin, (ushort)spin.damage);
            Assert.IsTrue(ai.Effects.Has(squash));
            Assert.AreEqual(100 - shrink.damage - squash.damage, ai.Health);
            Assert.IsTrue(local.Effects.Has(spin));
            Assert.AreEqual(100 - spin.damage, local.Health);
        }

        [Test]
        public void TakingOverAnAiDoesNotReplayAConfirmedRamButANewUseStillHits()
        {
            Set(race, nameof(OnlineRace.AiHostSlot), 1);
            ((HashSet<int>)typeof(OnlineRace).GetField("aiSlots", Private).GetValue(race)).Add(2);
            var ai = AddKart(2);
            Decide(1, 1, RamUse, ram, 0);
            Pose(0.5f, 10f, plough: true);
            var first = Decide(2, 1, RamUse, spin, 10);
            ai.SetRemoteHealth(90);
            ai.Effects.Remove(spin);
            Set(race, nameof(OnlineRace.AiHostSlot), 0);
            Invoke(ai, "BecomeLocal", null, Vector3.zero);
            Invoke(race, "ApplyContact", first);
            Invoke(remote.Effects, "ApplyAuras");
            Assert.AreEqual(90, ai.Health);
            Assert.IsFalse(ai.Effects.Has(spin));

            Decide(1, 1, ItemUse.UseId(1, 3), ram, 0);
            Invoke(remote.Effects, "ApplyAuras");
            Decide(2, 1, ItemUse.UseId(1, 3), spin, (ushort)spin.damage);
            Assert.AreEqual(90 - spin.damage, ai.Health);
            Assert.IsTrue(ai.Effects.Has(spin));
        }

        [Test]
        public void OfflineRamKeepsItsAuraAndOnlyChargesHealthOncePerUse()
        {
            Items("Stop");
            var attacker = AddKart(2);
            Shrink(local);
            var before = local.Health;
            attacker.Physics.Body.linearVelocity = Vector3.forward * 20f;
            attacker.Effects.Apply(ram, attacker, usage: 1);
            Invoke(attacker.Effects, "ApplyAuras");
            local.Effects.Remove(spin);
            Invoke(attacker.Effects, "ApplyAuras");
            Assert.IsTrue(local.Effects.Has(spin));
            Assert.IsFalse(local.Effects.Has(squash));
            Assert.AreEqual(before - spin.damage, local.Health);
        }

        [Test]
        public void HitNoticesWaitForRemoteConfirmationEvenWhenTheShotAppearsToConnect()
        {
            var hits = ListenForHits();
            var usage = ItemUse.UseId(0, 1);
            Use(local, ramItem, usage);
            KartReactions.Apply(remote, spin, local, usage: usage);
            Assert.IsEmpty(hits);
            var confirmation = new HitApplied { victimSlot = 1, attackerSlot = 0, useId = usage, effectId = spin.Id };
            Items("OnHitApplied", confirmation);
            Items("OnHitApplied", confirmation);
            CollectionAssert.AreEqual(new[] { (remote, ramItem, false) }, hits);
        }

        [Test]
        public void HitNoticesIgnoreBlockedForcedHitsAndIdentifyTheAttackerOnSuccess()
        {
            var hits = ListenForHits();
            Use(remote, ramItem, RamUse);
            var force = new HitForce { attackerSlot = 1, useId = RamUse, effectId = spin.Id };
            local.Effects.Apply(ram, local);
            Items("OnHitForce", force);
            Assert.IsEmpty(hits);
            local.Effects.Remove(ram);
            Items("OnHitForce", force);
            Items("OnHitForce", force);
            CollectionAssert.AreEqual(new[] { (remote, ramItem, true) }, hits);
        }

        [Test]
        public void HitNoticesDistinguishTheRayFromAnUnarmedRunOver()
        {
            var hits = ListenForHits();
            Use(remote, shrinkItem, ShrinkUse);
            KartReactions.Apply(local, shrink, remote, usage: ShrinkUse);
            Assert.IsEmpty(hits);
            Shrink(local);
            Decide(0, 1, ShrinkUse, squash, (ushort)squash.damage);
            CollectionAssert.AreEqual(new[] { (remote, shrinkItem, true) }, hits);
        }

        [Test]
        public void OfflineHitNoticesCountEachVictimOnceAndKeepTheOriginalItem()
        {
            Items("Stop");
            var hits = ListenForHits();
            var first = AddKart(2);
            var second = AddKart(3);
            Use(local, ramItem, 1);
            Use(local, shrinkItem, 2);
            Use(first, shrinkItem, 3);
            KartReactions.Apply(first, spin, local, usage: 1);
            KartReactions.Apply(first, spin, local, usage: 1);
            KartReactions.Apply(second, spin, local, usage: 1);
            KartReactions.Apply(local, spin, local, usage: 2);
            KartReactions.Apply(second, spin, first, usage: 3);
            KartReactions.Apply(local, spin, first, usage: 3);
            KartReactions.Apply(local, spin, first, usage: 3);
            CollectionAssert.AreEqual(new[] { (first, ramItem, false), (second, ramItem, false), (first, shrinkItem, true) }, hits);
        }

        List<(Kart, PowerupDefinition, bool)> ListenForHits()
        {
            var manager = root.AddComponent<RaceManager>();
            Invoke(manager, "Awake");
            Set(manager, nameof(RaceManager.LocalPlayer), local);
            Set(local, nameof(Kart.Setup), new RacerSetup { isHuman = true });
            var hits = new List<(Kart, PowerupDefinition, bool)>();
            System.Action<Kart, PowerupDefinition, bool> heard = (other, item, incoming) => hits.Add((other, item, incoming));
            typeof(RaceManager).GetEvent("PowerupHit", Private).GetAddMethod(true).Invoke(manager, new object[] { heard });
            return hits;
        }

        static void Use(Kart owner, PowerupDefinition item, int usage) =>
            typeof(RaceManager).GetMethod("ItemUsed", Static).Invoke(null, new object[] { owner, item, usage });

        StatusEffectDefinition Effect(string id)
        {
            var effect = ScriptableObject.CreateInstance<StatusEffectDefinition>();
            effect.name = id;
            effect.damage = 10;
            effect.useCharacterAnimation = false;
            pack.content.Add(effect);
            return effect;
        }

        GameObject Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            return go;
        }

        Kart AddKart(int slot)
        {
            var kart = Child("Kart " + slot).AddComponent<Kart>();
            kart.gameObject.layer = GameLayers.Kart;
            Invoke(kart, "Awake");
            Invoke(kart.Physics, "Awake");
            Invoke(kart.Effects, "Awake");
            Invoke(kart, "OnEnable");
            karts.Add(kart);
            kart.Physics.Profile = AssetDatabase.LoadAssetAtPath<KartPhysicsProfile>("Packages/org.mhkose.sdk/Settings/DefaultKartPhysics.asset");
            kart.Heal(100);
            race.Register(slot, kart);
            return kart;
        }

        ContactApplied Decide(int victim, int attacker, int use, StatusEffectDefinition def, ushort damage, int expires = 120)
        {
            var decision = new ContactApplied
            {
                victimSlot = victim, attackerSlot = attacker, useId = use, effectId = def.Id, damage = damage,
                expires = expires, sequence = ++sequence,
            };
            Invoke(race, "ApplyContact", decision);
            return decision;
        }

        CrushOnKartContact Shrink(Kart victim)
        {
            if (!OnlineItems.Active) KartReactions.Apply(victim, shrink, remote, usage: ShrinkUse);
            else if (victim.IsRemote) Decide(1, 0, ItemUse.UseId(0, 2), shrink, (ushort)shrink.damage);
            else Decide(race.SlotOf(victim), 1, ShrinkUse, shrink, (ushort)shrink.damage);
            var crush = victim.Effects.Active[0].Vfx.GetComponent<CrushOnKartContact>();
            Invoke(crush, "OnEnable");
            return crush;
        }

        void Pose(float z, float speed, int tick = 0, float height = 0f, bool plough = false, bool cut = false)
        {
            var state = new KartState
            {
                tick = tick, pos = Origin + new Vector3(0f, height, z), vel = Vector3.forward * speed, health = 100,
                flags = cut ? KartStateFlags.Cut : KartStateFlags.None,
            };
            if (plough) state.effects.Add(0);
            Items("OnRemoteState", 1, state);
            standIn.Push(state, Time.fixedTimeAsDouble, 0);
            Invoke(standIn, "FixedUpdate");
        }

        static bool Touches(CrushOnKartContact crush, Kart other) =>
            (bool)typeof(CrushOnKartContact).GetMethod("Touches", Private).Invoke(crush, new object[] { other });

        static void Set(object target, string name, object value) => target.GetType().GetProperty(name).SetValue(target, value);
        static void Invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);
        static void Items(string name, params object[] args) => typeof(OnlineItems).GetMethod(name, Static).Invoke(null, args);
    }
}
