using System.Collections.Generic;
using System.Reflection;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using MHK.Powerups;
using MHK.Race;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class ItemPickupTests
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo Root = typeof(GameRoot).GetField("instance", Static);
        static readonly FieldInfo Arbitration = typeof(OnlineItems).GetField("race", Static);
        static readonly List<ItemBox> Boxes = (List<ItemBox>)typeof(OnlineItems).GetField("boxes", Static).GetValue(null);
        static readonly Dictionary<int, int> Uses = (Dictionary<int, int>)typeof(OnlineItems).GetField("usesMade", Static).GetValue(null);
        int previousUses;
        bool hadUses;

        GameObject root;
        GameRoot previousRoot;
        RaceManager race, previousRace;
        OnlineRace previousOnline, previousArbitration;
        GameConfig config;
        ContentPack pack;
        PowerupDefinition item;
        Kart kart;
        ItemBox first, second;
        PowerupInventory Inventory => kart.Inventory;

        [SetUp]
        public void SetUp()
        {
            previousRoot = (GameRoot)Root.GetValue(null);
            previousRace = RaceManager.Current;
            previousOnline = OnlineRace.Current;
            previousArbitration = (OnlineRace)Arbitration.GetValue(null);
            hadUses = Uses.TryGetValue(0, out previousUses);
            Uses.Remove(0);
            Arbitration.SetValue(null, null);
            root = new GameObject("Pickup race");
            var game = root.AddComponent<GameRoot>();
            Root.SetValue(null, game);
            config = ScriptableObject.CreateInstance<GameConfig>();
            config.itemRouletteSeconds = 0f;
            config.itemBoxReplacesHeld = true;
            config.itemBoxRespawnSeconds = 30f;
            Set(game, nameof(GameRoot.Config), config);
            pack = ScriptableObject.CreateInstance<ContentPack>();
            pack.packId = "pickup";
            item = ScriptableObject.CreateInstance<PowerupDefinition>();
            item.name = "pickup.boost";
            item.charges = 3;
            pack.content.Add(item);
            var content = new ContentRegistry();
            content.RegisterRoot(pack);
            Set(game, nameof(GameRoot.Content), content);
            race = root.AddComponent<RaceManager>();
            Invoke(race, "Awake");
            Set(race, nameof(RaceManager.Session), new GameSession());
            Set(race, nameof(RaceManager.Track), ScriptableObject.CreateInstance<TrackDefinition>());
            kart = new GameObject("Kart").AddComponent<Kart>();
            kart.transform.SetParent(root.transform, false);
            Invoke(kart, "Awake");
            Invoke(Inventory, "Awake");
            Invoke(kart, "OnEnable");
            first = Box(Vector3.zero);
            second = Box(Vector3.forward * 40f);
        }

        [TearDown]
        public void TearDown()
        {
            Invoke(kart, "OnDisable");
            Boxes.Remove(second);
            Boxes.Remove(first);
            Arbitration.SetValue(null, previousArbitration);
            if (hadUses) Uses[0] = previousUses;
            else Uses.Remove(0);
            typeof(OnlineRace).GetProperty(nameof(OnlineRace.Current)).SetValue(null, previousOnline);
            typeof(RaceManager).GetProperty(nameof(RaceManager.Current)).SetValue(null, previousRace);
            Root.SetValue(null, previousRoot);
            Object.DestroyImmediate(race.Track);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(pack);
            Object.DestroyImmediate(item);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void SpawnInsideBoxWaitsForGoAndCanCollectAgainAfterTeleport()
        {
            Step(first);
            Set(race, nameof(RaceManager.Phase), RacePhase.Countdown);
            Step(first);
            Assert.IsTrue(first.Available);
            Assert.IsNull(Inventory.Held);

            Go();
            Step(first);
            Step(first);
            Assert.IsFalse(first.Available);
            Assert.AreSame(item, Inventory.Held);
            Assert.AreEqual(1, Inventory.Received);

            Inventory.Clear();
            kart.transform.position = second.transform.position;
            Step(second);
            Assert.AreEqual(2, Inventory.Received);
        }

        [Test]
        public void OnlineGridAndUnsentPickupNeverGiveALocalItemOrLockTheBox()
        {
            race.Session.online = true;
            Step(first); // Grid spawned before OnlineItems.Begin.
            AttachOnline();
            Set(race, nameof(RaceManager.Phase), RacePhase.Countdown);
            Step(first);
            Go();
            Step(first); // The race is ending, so Notify cannot enqueue the request.
            Assert.IsTrue(first.Available);
            Assert.IsFalse(Inventory.Rolling);
            Assert.IsTrue(Inventory.CanReceive);
            Assert.AreEqual(0, Inventory.Received);
        }

        [Test]
        public void UnansweredReplacementRestoresBoxAndChargesAndAllowsNextPickup()
        {
            AttachOnline();
            Go();
            Inventory.Give(item);
            Predict(first);
            Assert.IsFalse(Inventory.CanReceive);
            Assert.IsTrue(Inventory.Rolling);
            Set(race, nameof(RaceManager.RaceTicks), Mathf.CeilToInt(6f / Time.fixedDeltaTime));
            Step(Inventory);
            Assert.IsTrue(first.Available);
            Assert.IsTrue(Inventory.CanReceive);
            Assert.IsTrue(Inventory.HasItem);
            Assert.AreEqual(3, Inventory.Charges);

            Predict(second);
            Push(new ItemDenied { boxId = first.NetId, requestId = 1, reason = ItemDenied.TooFar });
            Assert.IsTrue(Inventory.IsPending(second.NetId));
            var grant = Grant(second, 2, 1, 2);
            Push(grant);
            Assert.AreEqual(2, Inventory.Received);
            Assert.AreEqual(2, Inventory.Charges);
            Inventory.Clear();
            Push(grant);
            Assert.IsNull(Inventory.Held, "A duplicate grant must not refill an item that has been spent.");
        }

        [Test]
        public void DelayedGrantSurvivesARefusedSecondRequestWhenItemsCannotBeReplaced()
        {
            config.itemBoxReplacesHeld = false;
            AttachOnline();
            Go();
            Predict(first);
            Set(race, nameof(RaceManager.RaceTicks), Mathf.CeilToInt(6f / Time.fixedDeltaTime));
            Step(Inventory);
            Assert.IsTrue(Inventory.CanReceive);
            Assert.IsFalse(Inventory.Rolling);

            Predict(second);
            Push(Grant(first, 1, 1, 1, 2));
            Assert.IsTrue(Inventory.IsPending(second.NetId));
            Push(new ItemDenied { boxId = second.NetId, requestId = 2, reason = ItemDenied.CannotReceive });
            Assert.IsTrue(Inventory.HasItem);
            Assert.AreSame(item, Inventory.Held);
            Assert.IsFalse(first.Available);
            Assert.IsTrue(second.Available);
            Inventory.Clear();
            Assert.IsTrue(Inventory.CanReceive);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void StalePositionDenialAllowsRetryButWinningKartKeepsTheBox(bool denialArrives)
        {
            AttachOnline();
            Go();
            Predict(first);
            Push(new ItemDenied { boxId = first.NetId, requestId = 1, reason = ItemDenied.TooFar });
            Assert.IsTrue(first.Available);
            Assert.IsTrue(Inventory.CanReceive);
            Predict(first);
            Push(new ItemBoxTaken { boxId = first.NetId, slot = 1, tick = RaceClock.Ticks });
            if (denialArrives) Push(new ItemDenied { boxId = first.NetId, requestId = 2, reason = ItemDenied.NotAvailable });
            else
            {
                Set(race, nameof(RaceManager.RaceTicks), Mathf.CeilToInt(6f / Time.fixedDeltaTime));
                Step(Inventory);
            }
            Assert.IsFalse(first.Available);
            Assert.IsTrue(Inventory.CanReceive);
            Assert.AreEqual(0, Inventory.Received);
        }

        [Test]
        public void MissedGrantRecoversWithoutReplayingTheAwardOrRefillingAfterUse()
        {
            AttachOnline();
            Go();
            Predict(first);
            Set(race, nameof(RaceManager.RaceTicks), 360);
            Step(Inventory);
            Assert.IsTrue(first.Available);
            Assert.IsFalse(Inventory.Rolling);
            var recovered = new MHK.Online.Inventory
            {
                requestId = 1, boxId = first.NetId, boxFreeAtTick = 1801, lastPickup = 1,
                revision = 1, powerupId = item.Id, charges = 3, usableAtTick = 1,
            };
            Push(recovered);
            Assert.IsFalse(first.Available);
            Assert.AreSame(item, Inventory.Held);
            Assert.AreEqual(3, Inventory.Charges);
            Assert.AreEqual(0, Inventory.Received);

            var afterUse = new MHK.Online.Inventory
            {
                boxId = RaceProtocol.UseGrantBox, lastPickup = 1, lastUseId = (uint)ItemUse.UseId(0, 1),
                revision = 2, powerupId = item.Id, charges = 2, usableAtTick = 390,
            };
            Push(afterUse);
            Push(recovered);
            Push(Grant(first, 1, 1, 3, 1));
            Push(afterUse);
            Assert.AreEqual(2, Inventory.Charges);
            Assert.IsTrue(Inventory.CoolingDown);
            Set(race, nameof(RaceManager.RaceTicks), 390);
            Assert.IsFalse(Inventory.CoolingDown);
            Set(race, nameof(RaceManager.RaceTicks), 1801);
            kart.transform.position = Vector3.left * 10;
            Step(first);
            Assert.IsTrue(first.Available);
        }

        [Test]
        public void SameBoxRetryIgnoresOldDenialAndLateRecoveryCannotRemoveNewGrant()
        {
            AttachOnline();
            Go();
            Predict(first);
            Set(race, nameof(RaceManager.RaceTicks), 360);
            Step(Inventory);
            Predict(first);
            Push(new ItemDenied { boxId = first.NetId, requestId = 1, reason = ItemDenied.TooFar });
            Assert.IsTrue(Inventory.IsPending(first.NetId));
            Assert.IsFalse(first.Available);
            Push(Grant(first, 2, 2, 3));
            Push(new MHK.Online.Inventory { boxId = first.NetId, requestId = 1, revision = 1, lastPickup = 1 });
            Push(Grant(second, 1, 1, 1, 1));
            Assert.AreEqual(1, Inventory.Received);
            Assert.AreEqual(3, Inventory.Charges);
            Assert.IsTrue(Inventory.HasItem);
            Assert.IsFalse(second.Available, "A stale item still carries independent box state.");
        }

        [Test]
        public void LostSpecialRecoversAndOldRepliesCannotFillAnEmptyInventory()
        {
            AttachOnline();
            Go();
            var use = (uint)ItemUse.UseId(0, 1);
            Inventory.BeginPending(RaceProtocol.UseGrantBox, use);
            Set(race, nameof(RaceManager.RaceTicks), 360);
            Step(Inventory);
            var recovered = new MHK.Online.Inventory
            {
                boxId = RaceProtocol.UseGrantBox, requestId = use, lastUseId = use,
                powerupId = item.Id, charges = 3, revision = 3, usableAtTick = 61,
            };
            Push(recovered);
            Assert.IsTrue(Inventory.HasItem);
            Push(new MHK.Online.Inventory { boxId = RaceProtocol.UseGrantBox, revision = 4, lastUseId = use + 1 });
            Push(new ItemGranted { boxId = RaceProtocol.UseGrantBox, requestId = use, revision = 3, powerupId = item.Id, charges = 3 });
            Push(recovered);
            Assert.IsNull(Inventory.Held);
            Assert.IsTrue(Inventory.CanReceive);
        }

        [Test]
        public void HandoverClearsPredictionsAndAdvancesBothCountersWithoutAnotherPickup()
        {
            AttachOnline();
            Go();
            Predict(first);
            var online = OnlineRace.Current;
            Invoke(online, "RestoreInventory", 0, item.Id, 2, 90u, 7u, 9u, (uint)ItemUse.UseId(0, 4));
            Invoke(online, "RestoreBox", second.NetId, 120u);
            Assert.IsTrue(first.Available);
            Assert.IsFalse(second.Available);
            Assert.AreEqual(2, Inventory.Charges);
            Assert.IsTrue(Inventory.CoolingDown);
            Assert.AreEqual(0, Inventory.Received);
            var nextUse = (int)typeof(OnlineItems).GetMethod("NextUseId", Static).Invoke(null, new object[] { kart });
            Assert.AreEqual(ItemUse.UseId(0, 5), nextUse);
            Predict(first);
            Push(new ItemDenied { boxId = first.NetId, requestId = 1, reason = ItemDenied.TooFar });
            Assert.IsTrue(Inventory.Rolling);
            Push(new ItemDenied { boxId = first.NetId, requestId = 8, reason = ItemDenied.TooFar });
            Assert.IsFalse(Inventory.Rolling);
            Assert.AreEqual(2, Inventory.Charges);
            Invoke(online, "RestoreBox", second.NetId, 0u);
            Assert.IsTrue(second.Available);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InABattleOnlyTheBoxItemLoadsNotTheSpecialARandomSpecialGives(bool online)
        {
            const int Roulette = 30, Load = 120;
            config.itemRouletteSeconds = Roulette * Time.fixedDeltaTime;
            config.battleItemLoadSeconds = Load * Time.fixedDeltaTime;
            race.Session.mode = GameMode.Battle;
            if (online) AttachOnline();
            Go();
            var boxGrant = Grant(first, 1, 1, 1);
            boxGrant.usableAtTick += Roulette + Load;
            if (online) Push(boxGrant);
            else Inventory.Give(item);
            At(1 + Roulette);
            Assert.IsTrue(Inventory.Loading);
            Assert.IsFalse(Inventory.CanReceive);
            At(1 + Roulette + Load);
            Assert.IsFalse(Inventory.Loading);

            Inventory.Clear();
            var used = RaceClock.Ticks;
            if (online)
            {
                var use = (uint)ItemUse.UseId(0, 1);
                Inventory.BeginPending(RaceProtocol.UseGrantBox, use);
                Push(new ItemGranted
                {
                    boxId = RaceProtocol.UseGrantBox, requestId = use, revision = 2, powerupId = item.Id, charges = 3,
                    tick = used, usableAtTick = (uint)(used + Roulette),
                });
                // The server confirms the inventory after every use, which must not cut the roulette short.
                Push(new MHK.Online.Inventory
                {
                    boxId = RaceProtocol.UseGrantBox, lastPickup = 1, lastUseId = use, revision = 3, powerupId = item.Id,
                    charges = 3, usableAtTick = (uint)(used + Roulette),
                });
            }
            else Inventory.Give(item, loads: false);
            At(used + Roulette - 1);
            Assert.IsTrue(Inventory.Rolling);
            At(used + Roulette);
            Assert.IsTrue(Inventory.HasItem);
            Assert.IsFalse(Inventory.Loading);
            Assert.IsTrue(Inventory.CanReceive);
        }

        void At(int tick) => Set(race, nameof(RaceManager.RaceTicks), tick);

        ItemGranted Grant(ItemBox box, uint request, uint revision, int charges, int tick = -1) => new()
        {
            boxId = box.NetId, requestId = request, revision = revision, powerupId = item.Id, charges = charges,
            tick = tick < 0 ? RaceClock.Ticks : tick, usableAtTick = (uint)(tick < 0 ? RaceClock.Ticks : tick),
        };

        ItemBox Box(Vector3 position)
        {
            var box = new GameObject("Box").AddComponent<ItemBox>();
            box.transform.SetParent(root.transform, false);
            box.transform.position = position;
            box.fixedPowerupId = item.Id;
            return box;
        }

        void Go()
        {
            Set(race, nameof(RaceManager.Phase), RacePhase.Racing);
            Set(race, nameof(RaceManager.ClockRunning), true);
            Set(race, nameof(RaceManager.RaceTicks), 1);
        }

        void AttachOnline()
        {
            race.Session.online = true;
            var online = root.AddComponent<OnlineRace>();
            Set(online, nameof(OnlineRace.Setup), new RaceSetup { yourSlot = 0 });
            typeof(OnlineRace).GetField("ending", Instance).SetValue(online, true);
            typeof(OnlineRace).GetProperty(nameof(OnlineRace.Current)).SetValue(null, online);
            online.Register(0, kart);
            Arbitration.SetValue(null, online);
            foreach (var box in new[] { first, second })
            {
                Set(box, nameof(ItemBox.NetId), Boxes.Count);
                Boxes.Add(box);
            }
        }

        void Predict(ItemBox box)
        {
            Inventory.BeginPending(box.NetId);
            Invoke(box, "Collect", Inventory);
        }

        static void Push(IRacePush message) => typeof(OnlineItems).GetMethod("OnPushed", Static).Invoke(null, new object[] { message });
        static void Step(object target) => Invoke(target, "FixedUpdate");
        static void Invoke(object target, string method, params object[] args) => target.GetType().GetMethod(method, Instance).Invoke(target, args);
        static void Set(object target, string property, object value) => target.GetType().GetProperty(property).SetValue(target, value);
    }
}
