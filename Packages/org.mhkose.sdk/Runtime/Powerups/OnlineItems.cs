using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Items in online races. The server gives out the items, every client simulates all uses, and each client decides
    /// which hits land on the karts it reports.
    /// </summary>
    public static partial class OnlineItems
    {
        [AutoStaticsCleanup] static OnlineRace race;
        [AutoStaticsCleanup] static readonly List<ItemBox> boxes = new();
        [AutoStaticsCleanup] static readonly List<CollapsingBridge> bridges = new();
        [AutoStaticsCleanup] static readonly Dictionary<int, Vector3> remoteVelocity = new();
        [AutoStaticsCleanup] static uint offlineSalt;

        /// <summary>True while the server decides about the items of the running race.</summary>
        public static bool Active => race != null && race == OnlineRace.Current;

        internal static IReadOnlyList<ItemBox> Boxes => boxes;
        internal static IReadOnlyList<CollapsingBridge> Bridges => bridges;

        internal static string ApplyPlan(RaceLoaded plan)
        {
            var problem = StableOrder.Resolve(boxes, b => b.gameplayId, plan.boxes, b => b.id, "box", out var orderedBoxes);
            if (problem != null) return problem;
            problem = StableOrder.Resolve(bridges, b => b.gameplayId, plan.bridges, b => b.id, "bridge", out var orderedBridges);
            if (problem != null) return problem;
            for (var i = 0; i < orderedBoxes.Length; i++)
            {
                boxes[i] = orderedBoxes[i];
                boxes[i].NetId = i;
            }
            for (var i = 0; i < orderedBridges.Length; i++)
            {
                bridges[i] = orderedBridges[i];
                bridges[i].NetId = i;
            }
            return null;
        }

        /// <summary>Call it once the track and karts are loaded, but before <see cref="RaceLoaded"/> is sent.</summary>
        public static void Begin(OnlineRace r)
        {
            Stop();
            if (r == null) return;
            race = r;
            boxes.AddRange(UnityEngine.Object.FindObjectsByType<ItemBox>(FindObjectsInactive.Include));
            bridges.AddRange(UnityEngine.Object.FindObjectsByType<CollapsingBridge>(FindObjectsInactive.Include));
            StableOrder.IdentifyLegacyTrack(boxes, bridges);
            r.Pushed += OnPushed;
            r.RemoteState += OnRemoteState;
            if (!r.TryGetComponent<OnlineItemsTicker>(out var ticker)) ticker = r.gameObject.AddComponent<OnlineItemsTicker>();
            ticker.race = r;
        }

        internal static void Stop()
        {
            if (!ReferenceEquals(race, null) && race != null)
            {
                race.Pushed -= OnPushed;
                race.RemoteState -= OnRemoteState;
            }
            race = null;
            boxes.Clear();
            bridges.Clear();
            remoteVelocity.Clear();
            ResetUses();
        }

        internal static void StopFor(OnlineRace r)
        {
            if (ReferenceEquals(race, r)) Stop();
        }

        /// <summary>True for the karts this client reports to the server. These are its own kart and the computer drivers it hosts.</summary>
        public static bool IsReported(Kart k) => Active && k != null && !k.IsRemote && (!race.IsAiKart(k) || race.IsAiHost);

        /// <summary>True for a computer driver hosted by another client. It must never take or use items by itself.</summary>
        public static bool IsMirror(Kart k) => Active && k != null && !race.IsAiHost && race.IsAiKart(k);

        static Kart LocalKart => race.KartOf(race.LocalSlot);

        static int NotifySlot(Kart k) => race.IsAiKart(k) ? race.SlotOf(k) : RaceProtocol.NoSlot;

        static ContentRegistry Content => GameRoot.Instance.Content;

        /// <summary>Velocity in m/s. For a remote racer it comes from the latest reported state.</summary>
        public static Vector3 VelocityOf(Kart k)
        {
            if (k == null) return Vector3.zero;
            if (!k.IsRemote) return k.Physics.Body.linearVelocity;
            return Active && remoteVelocity.TryGetValue(race.SlotOf(k), out var v) ? v : Vector3.zero;
        }

        /// <summary>Seed for the random choices of one use. Online it is the same on every client.</summary>
        public static uint SeedOf(int usage)
        {
            uint seed;
            if (Active) seed = (uint)race.Setup.seed ^ (uint)(race.Setup.seed >> 32);
            else
            {
                if (offlineSalt == 0) offlineSalt = (uint)Random.Range(1, int.MaxValue);
                seed = offlineSalt;
            }
            return seed ^ unchecked((uint)usage * 0x85EBCA6Bu);
        }

        static void OnRemoteState(int slot, KartState s) => remoteVelocity[slot] = s.vel;

        static void OnPushed(IRacePush push)
        {
            switch (push)
            {
                case ItemGranted m: OnGranted(m); break;
                case ItemBoxTaken m: OnBoxTaken(m); break;
                case ItemDenied m: OnDenied(m); break;
                case Inventory m: OnInventory(m); break;
                case ItemUsed m: SpawnRemote(m); break;
                case ItemUseRejected m: RejectUse(m); break;
                case ProjectileCorrect m: Correct(m); break;
                case ProjectileGone m: OnGone(m); break;
                case HitApplied m: OnHitApplied(m); break;
                case HitForce m: OnHitForce(m); break;
                case Eliminated m: OnEliminated(m); break;
                case BridgeTriggered m: OnBridgeTriggered(m); break;
            }
        }

        static ItemBox BoxOf(int id) => id >= 0 && id < boxes.Count ? boxes[id] : null;

        /// <summary>Asks the server for an item and starts the roulette. False when the kart can't take one, so the box stays.</summary>
        internal static bool RequestPickup(ItemBox box, Kart k)
        {
            if (box.NetId < 0 || !k.Inventory.CanReceive || !IsReported(k)) return false;
            if (!race.Notify(new ItemPickup
            {
                raceId = race.RaceId, boxId = box.NetId, tick = race.Tick, pos = k.transform.position, slot = NotifySlot(k),
                requestId = k.Inventory.NextPickupRequest,
            })) return false;
            k.Inventory.BeginPending(box.NetId);
            return true;
        }

        internal static void ForgetMotion(int slot) => remoteVelocity.Remove(slot);

        internal static void StopHosting(Kart k, int slot)
        {
            ForgetMotion(slot);
            CancelPickup(k.Inventory);
            k.Inventory.StopPredicting();
        }

        internal static void CancelPickup(PowerupInventory inventory)
        {
            var box = BoxOf(inventory.CancelPending());
            if (box != null) box.Restore(inventory);
        }

        internal static void RequestInventory(Kart k, int boxId, uint requestId)
        {
            if (!IsReported(k)) return;
            race.Notify(new InventoryRequest
            {
                raceId = race.RaceId, slot = NotifySlot(k), boxId = boxId, requestId = requestId,
            });
        }

        static void OnGranted(ItemGranted m)
        {
            if (m.requestId == 0 || m.revision == 0) return;
            var box = BoxOf(m.boxId);
            var k = race.KartOf(m.slot);
            if (box != null) box.HideTaken(m.tick, IsMirror(k));
            if (k == null) return;
            var inventory = k.Inventory;
            if (inventory.Awaiting(m.boxId, m.requestId) && box != null) box.Restore(inventory);
            inventory.Grant(m, Content.Get<PowerupDefinition>(m.powerupId));
        }

        static void OnBoxTaken(ItemBoxTaken m)
        {
            var box = BoxOf(m.boxId);
            if (box != null) box.HideTaken(m.tick);
        }

        static void OnDenied(ItemDenied m)
        {
            var k = race.KartOf(m.slot);
            if (k == null || !k.Inventory.Awaiting(m.boxId, m.requestId)) return;
            CancelPickup(k.Inventory);
            var box = BoxOf(m.boxId);
            if (box != null) box.ConfirmDeadline(m.boxFreeAtTick);
        }

        static void OnInventory(Inventory m)
        {
            var box = BoxOf(m.boxId);
            if (box != null) box.ConfirmDeadline(m.boxFreeAtTick);
            var k = race.KartOf(m.slot);
            if (k == null || !k.Inventory.AcceptCorrection(m)) return;
            AdvanceUseCounter(m.slot, m.lastUseId);
            k.Inventory.Reconcile(Definition(m.powerupId), m.charges, m.usableAtTick, m.lastPickup, m.revision);
        }

        static PowerupDefinition Definition(string id) =>
            string.IsNullOrEmpty(id) ? null : Content.Get<PowerupDefinition>(id);

        static void AdvanceUseCounter(int slot, uint useId)
        {
            var count = ItemUse.UseCount((int)useId);
            if (count > 0 && (!usesMade.TryGetValue(slot, out var made) || count > made)) usesMade[slot] = count;
        }

        internal static void RestoreInventory(int slot, string powerupId, int charges, uint usableAtTick,
            uint lastPickup, uint revision, uint lastUseId)
        {
            if (!Active) return;
            var k = race.KartOf(slot);
            if (k == null || revision < k.Inventory.ConfirmedRevision) return;
            CancelPickup(k.Inventory);
            k.Inventory.StopPredicting();
            AdvanceUseCounter(slot, lastUseId);
            k.Inventory.Reconcile(Definition(powerupId), charges, usableAtTick, lastPickup, revision);
        }

        internal static void RestoreBox(int boxId, uint freeAtTick)
        {
            var box = BoxOf(boxId);
            if (Active && box != null && box.GivesPowerups()) box.RestoreDeadline(freeAtTick);
        }

        /// <summary>Tells the server that a kart is out of the battle and who knocked it out.</summary>
        internal static void SendEliminatedSelf(Kart k)
        {
            if (!IsReported(k)) return;
            race.Notify(new EliminatedSelf
            {
                raceId = race.RaceId, attackerSlot = race.SlotOf(k.Effects.LastAttacker), tick = race.Tick, slot = NotifySlot(k),
            });
        }

        static void OnEliminated(Eliminated m)
        {
            var k = race.KartOf(m.slot);
            var current = RaceManager.Current;
            if (k == null || current == null) return;
            if (current.Battle != null) current.Battle.EliminateShared(k);
            else if (current.LastManStanding != null) current.LastManStanding.EliminateShared(k);
        }

        /// <summary>Tells the server that the local kart set off a bridge. The first report it gets counts.</summary>
        internal static void SendBridgeTrigger(CollapsingBridge bridge, int tick)
        {
            if (bridge.NetId < 0) return;
            race.Notify(new BridgeTrigger { raceId = race.RaceId, bridgeId = bridge.NetId, tick = tick });
        }

        static void OnBridgeTriggered(BridgeTriggered m)
        {
            if (m.bridgeId >= 0 && m.bridgeId < bridges.Count && bridges[m.bridgeId] != null) bridges[m.bridgeId].SetSharedTrigger(m.tick);
        }
    }

    /// <summary>Calls <see cref="OnlineItems.Tick"/> every physics step. It must run after all powerups.</summary>
    [DefaultExecutionOrder(1100)]
    sealed class OnlineItemsTicker : MonoBehaviour
    {
        internal OnlineRace race;

        void FixedUpdate() => OnlineItems.Tick();

        void OnDestroy() => OnlineItems.StopFor(race);
    }
}
