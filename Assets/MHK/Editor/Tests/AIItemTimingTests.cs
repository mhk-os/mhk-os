using System.Reflection;
using MHK.AI;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class AIItemTimingTests
    {
        const float BoxAt = 100f;
        delegate void Tick(Kart kart, ref KartInput input, float dt, GameConfig cfg);
        static readonly Assembly Runtime = typeof(AIKartDriver).Assembly;
        GameObject root;
        GameConfig cfg;
        Kart kart;
        ItemBox box;
        PowerupDefinition item;
        RaceManager previousRace;
        TrackRuntime previousTrack;

        [SetUp]
        public void SetUp()
        {
            previousRace = RaceManager.Current;
            previousTrack = TrackRuntime.Current;
            root = new GameObject("AI item timing");
            var race = root.AddComponent<RaceManager>();
            Set(race, nameof(RaceManager.Session), new GameSession());
            Invoke(race, "Awake");
            Invoke(root.AddComponent<TrackRuntime>(), "Awake");
            root.AddComponent<TrackPath>().SetNodes(new[]
            {
                new TrackPath.Node { position = Vector3.zero },
                new TrackPath.Node { position = new Vector3(0, 0, 200) },
                new TrackPath.Node { position = new Vector3(200, 0, 200) },
                new TrackPath.Node { position = new Vector3(200, 0, 0) },
            });
            cfg = ScriptableObject.CreateInstance<GameConfig>();
            cfg.aiItemMinHoldSeconds = 30f; // Only the box deadline should fire during these short approaches.
            cfg.aiItemUseBeforeBoxes = 16f;
            kart = root.AddComponent<Kart>();
            Invoke(kart, "Awake");
            Invoke(kart.Effects, "Awake");
            kart.ControlsEnabled = true;
            item = ScriptableObject.CreateInstance<PowerupDefinition>();
            item.aiUsage = PowerupAiUsage.Defensive;
            Set(kart.Inventory, nameof(PowerupInventory.Held), item);
            Set(kart.Inventory, nameof(PowerupInventory.Charges), 1);
            Set(kart.Inventory, nameof(PowerupInventory.Received), 1);
        }

        [TearDown]
        public void TearDown()
        {
            if (box != null) Invoke(box, "OnDisable");
            Object.DestroyImmediate(root);
            typeof(RaceManager).GetProperty(nameof(RaceManager.Current)).SetValue(null, previousRace);
            typeof(TrackRuntime).GetProperty(nameof(TrackRuntime.Current)).SetValue(null, previousTrack);
            Runtime.GetType("MHK.AI.AIItemProfile").GetMethod("ClearCache").Invoke(null, null);
            Object.DestroyImmediate(item);
            Object.DestroyImmediate(cfg);
        }

        [TestCase("")]
        [TestCase(ItemBox.CharacterSpecialId)]
        public void DropsSpreadAcrossDriversAndRepeatedPickupsButNotPhysicsSteps(string boxId)
        {
            AddBox(boxId);
            var drivers = new float[6];
            for (var i = 0; i < drivers.Length; i++) drivers[i] = DropLead(Driver(i));
            Assert.Greater(Mathf.Max(drivers) - Mathf.Min(drivers), 2f);

            var driver = Driver(42);
            var replay = Driver(42);
            var pickups = new float[6];
            for (var i = 0; i < pickups.Length; i++)
            {
                // A fresh copy of the same item, with no intervening empty inventory tick.
                Set(kart.Inventory, nameof(PowerupInventory.Received), i + 1);
                pickups[i] = DropLead(driver);
                Assert.That(pickups[i], Is.InRange(cfg.aiItemUseBeforeBoxes, 30f));
                Assert.AreEqual(pickups[i], DropLead(replay, extraStep: true));
            }
            Assert.Greater(Mathf.Max(pickups) - Mathf.Min(pickups), 2f);
        }

        [Test]
        public void EarlierChargesReserveCooldownDistanceFromTheSameLastCharge()
        {
            AddBox(ItemBox.CharacterSpecialId);
            var driver = Driver(9);
            item.useCooldown = 0.75f;
            Set(kart.Physics, nameof(KartPhysics.ForwardSpeed), 20f);
            Set(kart.Inventory, nameof(PowerupInventory.Charges), 3);
            var first = DropLead(driver, 20f);
            Set(kart.Inventory, nameof(PowerupInventory.Charges), 2);
            var second = DropLead(driver, BoxAt - first);
            Set(kart.Inventory, nameof(PowerupInventory.Charges), 1);
            var last = DropLead(driver, BoxAt - second);
            Assert.That(last, Is.InRange(cfg.aiItemUseBeforeBoxes, 30f));
            Assert.AreEqual(last + 15f, second);
            Assert.AreEqual(last + 30f, first);
        }

        [Test]
        public void BattleUsesHoldTimeEvenAtABox()
        {
            RaceManager.Current.Session.mode = GameMode.Battle;
            cfg.aiBattleItemMaxHoldSeconds = 2f;
            AddBox("");
            var driver = Driver(9);
            Assert.IsFalse(Fires(driver, 0f));
            Assert.IsFalse(Fires(driver, BoxAt, 1f));
            Assert.IsTrue(Fires(driver, BoxAt, 1f));
        }

        [Test]
        public void WithoutBoxesDistanceNeverForcesADrop()
        {
            var driver = Driver(9);
            Assert.IsFalse(Fires(driver, 0f));
            Assert.IsFalse(Fires(driver, 750f));
        }

        void AddBox(string id)
        {
            box = new GameObject("Box").AddComponent<ItemBox>();
            box.transform.SetParent(root.transform, false);
            box.transform.localPosition = Vector3.forward * BoxAt;
            box.fixedPowerupId = id;
            Invoke(box, "OnEnable");
        }

        static Tick Driver(int seed)
        {
            var type = Runtime.GetType("MHK.AI.AIItemBrain");
            var board = System.Activator.CreateInstance(Runtime.GetType("MHK.AI.AIBlackboard"));
            var brain = System.Activator.CreateInstance(type, new DifficultySettings(), board, new System.Random(seed));
            return (Tick)type.GetMethod("Tick").CreateDelegate(typeof(Tick), brain);
        }

        float DropLead(Tick driver, float start = 65f, bool extraStep = false)
        {
            for (var d = start; d <= BoxAt; d += 0.25f)
                if (Fires(driver, d) || (extraStep && Fires(driver, d, 0f))) return BoxAt - d;
            Assert.Fail("Reached the box still holding the item.");
            return 0f;
        }

        bool Fires(Tick driver, float distance, float dt = 0.01f)
        {
            Set(kart.Progress, nameof(RacerProgress.PathDistance), distance);
            kart.Progress.ApplyRemote(1, distance);
            KartInput input = default;
            driver(kart, ref input, dt, cfg);
            if (input.fire) Assert.IsTrue(input.lookBack, "Drop a defensive item behind the kart.");
            return input.fire;
        }

        static void Set(object target, string property, object value) => target.GetType().GetProperty(property).SetValue(target, value);
        static void Invoke(object target, string method) =>
            target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, null);
    }
}
