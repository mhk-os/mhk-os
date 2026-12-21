using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using MHK.Powerups;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class ItemOddsTests
    {
        ContentPack pack;
        ContentRegistry content;
        GameSession session;
        readonly List<ItemPoolEntry> pool = new();

        [SetUp]
        public void SetUp()
        {
            pack = ScriptableObject.CreateInstance<ContentPack>();
            pack.packId = "pool";
            content = new ContentRegistry();
            session = new GameSession();
        }

        [TearDown]
        public void TearDown()
        {
            pool.Clear();
            foreach (var asset in pack.content) Object.DestroyImmediate(asset);
            Object.DestroyImmediate(pack);
        }

        T Add<T>(string name) where T : ContentDefinition
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = "pool." + name;
            pack.content.Add(asset);
            return asset;
        }

        [Test]
        public void NetworkManifest_VisualReplacementsAreNotGameplayOverrides()
        {
            var hat = Add<CosmeticDefinition>("hat");
            content.RegisterRoot(pack);
            var skins = ScriptableObject.CreateInstance<ContentPack>();
            var replacement = ScriptableObject.CreateInstance<CosmeticDefinition>();
            try
            {
                skins.packId = "skins";
                replacement.name = hat.Id;
                skins.content.Add(replacement);
                content.RegisterRoot(skins);
                Assert.AreSame(replacement, content.Get<CosmeticDefinition>(hat.Id));
                var manifests = ContentManifests.Build(content);
                Assert.IsFalse(manifests[0].hasGameplay);
                Assert.IsFalse(manifests[1].hasGameplay);
                Assert.IsNull(ContentManifests.Problem);
            }
            finally
            {
                Object.DestroyImmediate(replacement);
                Object.DestroyImmediate(skins);
            }
        }

        [Test]
        public void LegacySettings_KeepDisabledAndUnloadedItemsAndEnableNewOnes()
        {
            Add<PowerupDefinition>("boost");
            Add<PowerupDefinition>("trap");
            Add<PowerupDefinition>("new");
            Add<PowerupDefinition>("special").excludeFromItemBoxes = true;
            content.RegisterRoot(pack);
            var settings = JsonUtility.FromJson<UserSettings>("{\"ownItemOdds\":[{\"id\":\"pool.boost\",\"percent\":0.01}," +
                "{\"id\":\"pool.trap\",\"percent\":0},{\"id\":\"other.unloaded\",\"percent\":3}]}");

            PowerupOdds.Normalize(settings.ownItemOdds);
            Assert.IsTrue(ItemOdds.PlayerOdds(content, settings, session.powerupOdds));

            CollectionAssert.AreEqual(new[] { new PowerupOdds("pool.boost", 100f), new PowerupOdds("pool.trap", 0f),
                new PowerupOdds("pool.new", 100f) }, session.powerupOdds);
            Assert.AreEqual(new PowerupOdds("other.unloaded", 100f), settings.ownItemOdds[2]);
            settings.ownItemOdds.Clear();
            Assert.IsFalse(ItemOdds.PlayerOdds(content, settings, session.powerupOdds));
            Assert.IsTrue(session.powerupOdds.TrueForAll(item => item.Enabled));
        }

        [Test]
        public void Select_UsesRelativeCurveWeightsRegardlessOfSavedPercentages()
        {
            var trap = Add<PowerupDefinition>("trap");
            var boost = Add<PowerupDefinition>("boost");
            trap.weightByPosition = AnimationCurve.Linear(0, 8, 1, 1);
            boost.weightByPosition = AnimationCurve.Linear(0, 2, 1, 9);
            Add<PowerupDefinition>("off").weightByPosition = AnimationCurve.Constant(0, 1, 1000);
            content.RegisterRoot(pack);
            session.powerupOdds.Add(new PowerupOdds(trap.Id, 0.1f));
            session.powerupOdds.Add(new PowerupOdds(boost.Id, 99.9f));
            session.powerupOdds.Add(new PowerupOdds("pool.off", false));

            ItemOdds.BuildPool(content, session, pool);

            Assert.AreEqual(10f, PowerupRoller.TotalWeight(pool, 0));
            Assert.AreEqual(10f, PowerupRoller.TotalWeight(pool, 1));
            Assert.AreSame(trap, PowerupRoller.Select(pool, 0, 7.9f));
            Assert.AreSame(boost, PowerupRoller.Select(pool, 0, 8.1f));
            Assert.AreSame(boost, PowerupRoller.Select(pool, 1, 1.1f));
            Assert.AreSame(trap, PowerupRoller.Select(pool, 1, 0.9f));
        }

        [Test]
        public void Select_DoesNotFlattenACurveThatPeaksBetweenNetworkSamples()
        {
            var rare = Add<PowerupDefinition>("rare");
            rare.weightByPosition = new AnimationCurve(new Keyframe(0.3f, 0), new Keyframe(0.35f, 4), new Keyframe(0.4f, 0));
            content.RegisterRoot(pack);
            session.powerupOdds.Add(new PowerupOdds(rare.Id, true));

            ItemOdds.BuildPool(content, session, pool);

            Assert.IsNull(PowerupRoller.Select(pool, 0, 0));
            Assert.AreSame(rare, PowerupRoller.Select(pool, 0.35f, 2));
            Assert.IsNull(PowerupRoller.Select(pool, 1, 0));
        }

        [Test]
        public void HealthOnlySelection_DisablesRaceItemsButStillGivesHealthInBattle()
        {
            var health = Add<PowerupDefinition>("health");
            health.battleOnly = true;
            var trap = Add<PowerupDefinition>("trap");
            content.RegisterRoot(pack);
            session.powerupOdds.Add(new PowerupOdds(trap.Id, false));
            session.powerupOdds.Add(new PowerupOdds(health.Id, true));

            Assert.IsFalse(ItemOdds.AnyEnabled(content, session.powerupOdds, false));
            ItemOdds.BuildPool(content, session, pool);
            Assert.IsEmpty(pool);
            session.mode = GameMode.Battle;
            Assert.IsTrue(ItemOdds.AnyEnabled(content, session.powerupOdds, true));
            ItemOdds.BuildPool(content, session, pool);
            Assert.AreSame(health, PowerupRoller.Select(pool, 0.5f, 0));
            session.mode = GameMode.Championship;
            ItemOdds.BuildPool(content, session, pool);
            Assert.IsEmpty(pool);
        }

        [Test]
        public void RandomSpecial_ExcludesDisabledItemsAndHonoursCharacterOnlyItems()
        {
            var star = Add<PowerupDefinition>("star");
            star.excludeFromItemBoxes = true;
            var boost = Add<PowerupDefinition>("boost");
            var health = Add<PowerupDefinition>("health");
            health.battleOnly = true;
            Add<CharacterDefinition>("one").specialPowerup = star;
            Add<CharacterDefinition>("two").specialPowerup = boost;
            Add<CharacterDefinition>("three").specialPowerup = health;
            content.RegisterRoot(pack);
            session.powerupOdds.Add(new PowerupOdds(boost.Id, false));
            var specials = new List<PowerupDefinition>();

            RandomSpecialPowerup.CollectPool(content, new[] { pack.packId }, session, specials);

            CollectionAssert.AreEqual(new[] { star }, specials);
            ItemOdds.BuildPool(content, session, pool);
            Assert.IsEmpty(pool);
            session.powerupsEnabled = false;
            RandomSpecialPowerup.CollectPool(content, null, session, specials);
            Assert.IsEmpty(specials);
        }

        [Test]
        public void LobbyContent_ResolvesOnlyAgreedPacksAndAppliesSwitchesById()
        {
            var item = Add<PowerupDefinition>("trap");
            content.RegisterRoot(pack);
            var custom = new[] { new PowerupOdds(item.Id, false) };
            ItemOdds.Resolve(content, new[] { "other" }, custom, session.powerupOdds);
            Assert.IsEmpty(session.powerupOdds);
            ItemOdds.Resolve(content, new[] { pack.packId }, custom, session.powerupOdds);
            CollectionAssert.AreEqual(custom, session.powerupOdds);
            Assert.AreEqual(0, ItemOdds.Total(session.powerupOdds));
        }

        [Test]
        public void NetworkManifest_EffectiveItemsSeparateOverridesFromTheOriginalRelease()
        {
            pack.version = "v1";
            Add<PowerupDefinition>("BOOST");
            content.RegisterRoot(pack);
            var original = ContentManifests.Build(content)[0];
            StringAssert.StartsWith("m1:f842d9bbbdc96a5b:", original.commit);
            Assert.AreEqual("v1", original.gameplay.commit);
            var replacement = ScriptableObject.CreateInstance<ContentPack>();
            var boost = ScriptableObject.CreateInstance<PowerupDefinition>();
            try
            {
                replacement.packId = "other";
                boost.name = "pool.boost";
                replacement.content.Add(boost);
                content.RegisterRoot(replacement);
                var modified = ContentManifests.Build(content);
                Assert.AreEqual("other", modified[0].packId);
                Assert.AreEqual("pool.boost", modified[0].items[0].id);
                Assert.AreEqual("pool", modified[1].packId);
                Assert.IsEmpty(modified[1].items);
                Assert.AreNotEqual(original.commit, modified[1].commit);
                Assert.IsTrue(modified[1].hasGameplay);
                Assert.IsTrue(ContentManifests.IsLobbyContent(content, boost, new[] { "pool" }));
                Assert.IsFalse(ContentManifests.IsLobbyContent(content, boost, new[] { "other" }));
            }
            finally
            {
                Object.DestroyImmediate(boost);
                Object.DestroyImmediate(replacement);
            }
        }

        [Test]
        public void NetworkManifest_IncludesAuthorVersionsAndReportsDuplicateIds()
        {
            pack.gameplayVersion = 4;
            pack.gameplayDependencies.Add(new GameplayDependency { packId = "Other", version = 3 });
            Add<PowerupDefinition>("boost");
            content.RegisterRoot(pack);
            var original = ContentManifests.Build(content)[0];
            Assert.AreEqual(4, original.gameplay.version);
            Assert.AreEqual("other", original.gameplay.requires[0].packId);
            Assert.AreEqual(3, original.gameplay.requires[0].version);
            content.Clear();
            pack.gameplayVersion++;
            content.RegisterRoot(pack);
            Assert.AreNotEqual(original.commit, ContentManifests.Build(content)[0].commit);
            content.Clear();
            Add<PowerupDefinition>("BOOST");
            content.RegisterRoot(pack);
            ContentManifests.Build(content);
            StringAssert.Contains("twice", ContentManifests.Problem);
        }

        [Test]
        public void NetworkTables_IgnoreModOrderAndIdentifierCaseButKeepContentVersions()
        {
            var kart = Add<KartDefinition>("kart");
            kart.contentVersion = 2;
            Add<StatusEffectDefinition>("ZAP");
            Add<StatusEffectDefinition>("burn");
            var second = ScriptableObject.CreateInstance<ContentPack>();
            var ice = ScriptableObject.CreateInstance<StatusEffectDefinition>();
            try
            {
                second.packId = "ICE";
                ice.name = "Ice.freeze";
                second.content.Add(ice);
                var packs = new[] { "POOL", "ice" };
                content.RegisterRoot(second);
                content.RegisterRoot(pack);
                var first = ContentManifests.Build(content);
                CollectionAssert.AreEqual(new[] { "ice.freeze", "pool.burn", "pool.zap" }, OnlineRace.EffectTable(content, packs));
                content.Clear();
                pack.content.Reverse();
                content.RegisterRoot(pack);
                content.RegisterRoot(second);
                var reordered = ContentManifests.Build(content);
                Assert.AreEqual(first[0].commit, reordered[0].commit);
                Assert.AreEqual(first[1].commit, reordered[1].commit);
                CollectionAssert.AreEqual(new[] { "ice.freeze", "pool.burn", "pool.zap" }, OnlineRace.EffectTable(content, packs));
                CollectionAssert.AreEqual(new[] { "pool.burn", "pool.zap" }, OnlineRace.EffectTable(content, new[] { "pool" }));
                content.Clear();
                kart.contentVersion++;
                content.RegisterRoot(pack);
                Assert.AreNotEqual(first[1].commit, ContentManifests.Build(content)[0].commit);
            }
            finally
            {
                Object.DestroyImmediate(ice);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void NetworkPool_UsesAuthoredWeightsAndKeepsSpecialChargesOutOfRandomDraws()
        {
            var boost = Add<PowerupDefinition>("turbo");
            boost.weightByPosition = AnimationCurve.Linear(0, 1, 1, 11);
            boost.charges = 3;
            boost.battleCharges = 1;
            var special = Add<PowerupDefinition>("feather");
            special.excludeFromItemBoxes = true;
            special.charges = 3;
            var disabled = Add<PowerupDefinition>("off");
            disabled.charges = 2;
            Add<PowerupDefinition>("omitted");
            content.RegisterRoot(pack);
            session.online = true;
            session.powerupOdds.Add(new PowerupOdds(boost.Id, 2f));
            session.powerupOdds.Add(new PowerupOdds(disabled.Id, false));
            var loaded = new RaceLoaded();
            loaded.specialPool.Add(special.Id);
            loaded.specials.Add(new SpecialEntry { powerupId = special.Id });
            loaded.boxes.Add(new ItemBoxInfo { fixedContent = disabled.Id });

            NetItemContent.FillPool(loaded, content, session);

            Assert.AreEqual(2, loaded.pool.Count);
            Assert.AreEqual(special.Id, loaded.pool[0].powerupId);
            Assert.AreEqual(3, loaded.pool[0].charges);
            Assert.That(loaded.pool[0].weights, Is.All.EqualTo(0f));
            var turbo = loaded.pool[1];
            Assert.AreEqual(boost.Id, turbo.powerupId);
            Assert.AreEqual(3, turbo.charges);
            Assert.AreEqual(1, turbo.battleCharges);
            Assert.AreEqual(1, turbo.weights[0]);
            Assert.AreEqual(6, turbo.weights[5], 0.0001f);
            Assert.AreEqual(11, turbo.weights[10]);
        }
    }
}
