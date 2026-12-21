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
    /// Items in an online race (<see cref="OnlineRace"/>): the server arbitrates item boxes, item uses and hits. A pickup
    /// waits for ItemGranted; uses are announced (ItemUse) and replayed by the others (ItemUsed, fast-forwarded to the
    /// current tick). Each client simulates the uses and reports only its own shots and drops. Each client decides
    /// the hits on its own kart (HitTaken) and only reports those it sees on other humans (HitSeen). AI karts run on the
    /// AI host, which reports their pickups, uses, hits, eliminations and finishes like its own kart's
    /// (<see cref="IsReported"/>); everywhere else they are stand-ins following its states (<see cref="IsMirror"/>) whose
    /// inventory the server's events keep. Battle eliminations and collapsing bridges are shared here too. Offline nothing
    /// here is active.
    /// </summary>
    public static partial class OnlineItems
    {
        [AutoStaticsCleanup] static OnlineRace race;
        [AutoStaticsCleanup] static readonly List<ItemBox> boxes = new();
        [AutoStaticsCleanup] static readonly List<CollapsingBridge> bridges = new();
        [AutoStaticsCleanup] static readonly Dictionary<int, Vector3> remoteVelocity = new();
        [AutoStaticsCleanup] static uint offlineSalt;

        /// <summary>Items are arbitrated by the server in the running race.</summary>
        public static bool Active => race != null && race == OnlineRace.Current;

        // RaceLoaded must use exactly the table that handles pickups, including inactive boxes.
        internal static IReadOnlyList<ItemBox> Boxes => boxes;
        internal static IReadOnlyList<CollapsingBridge> Bridges => bridges;

        internal static string ApplyPlan(RaceLoaded plan)
        {
            var problem = StableOrder.Resolve(boxes, b => b.gameplayId, plan.boxes, b => b.id, "box", out var orderedBoxes);
            if (problem != null) return problem;
            problem = StableOrder.Resolve(bridges, b => b.gameplayId, plan.bridges, b => b.id, "bridge", out var orderedBridges);
            if (problem != null) return problem;
            // Publish both maps together. No pickup or trigger can observe a partially mapped scene.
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

        /// <summary>
        /// Starts arbitration for <paramref name="r"/> once its track and karts are loaded (call before sending RaceLoaded):
        /// collects the scene objects for plan resolution and listens to the race's pushes.
        /// </summary>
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

        /// <summary>Ends arbitration (the race ended or a new one begins).</summary>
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

        /// <summary>Ends arbitration if it runs for <paramref name="r"/> (its race object goes away).</summary>
        internal static void StopFor(OnlineRace r)
        {
            if (ReferenceEquals(race, r)) Stop();
        }

        /// <summary>
        /// The kart's item events go to the server from this client: the local racer's kart, or an AI kart while this
        /// client is the AI host. Remote racers' stand-ins and mirrored AI karts are not.
        /// </summary>
        public static bool IsReported(Kart k) => Active && k != null && !k.IsRemote && (!race.IsAiKart(k) || race.IsAiHost);

        /// <summary>
        /// An AI kart another client hosts: a stand-in following the host's states. It never takes boxes, uses items or
        /// takes hits by itself; the server's ItemGranted and ItemUsed keep its inventory, so a takeover goes on with it.
        /// </summary>
        public static bool IsMirror(Kart k) => Active && k != null && !race.IsAiHost && race.IsAiKart(k);

        static Kart LocalKart => race.KartOf(race.LocalSlot);

        // The slot field of a notify about k: none for the local kart, the AI kart's slot for a hosted one.
        static int NotifySlot(Kart k) => race.IsAiKart(k) ? race.SlotOf(k) : RaceProtocol.NoSlot;

        static ContentRegistry Content => GameRoot.Instance.Content;

        /// <summary>
        /// Velocity of <paramref name="k"/>: a remote racer's as its latest state says (its stand-in is kinematic), else
        /// its body's.
        /// </summary>
        public static Vector3 VelocityOf(Kart k)
        {
            if (k == null) return Vector3.zero;
            if (!k.IsRemote) return k.Physics.Body.linearVelocity;
            return Active && remoteVelocity.TryGetValue(race.SlotOf(k), out var v) ? v : Vector3.zero;
        }

        /// <summary>
        /// Seed of the random choices of powerup use <paramref name="usage"/> (scattered hazards): online the race seed
        /// and the use id, so every client scatters alike; offline a per-session salt and the use.
        /// </summary>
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

        // ---- Item boxes -------------------------------------------------------------------------------------------

        static ItemBox BoxOf(int id) => id >= 0 && id < boxes.Count ? boxes[id] : null;

        /// <summary>
        /// A reported kart (<see cref="IsReported"/>) touched an arbitrated item box: asks the server for an item and starts
        /// the roulette. False when the kart cannot take one now or is not reported from here (the box stays).
        /// </summary>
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

        // Drop any pre-host velocity sample and undo predictions that may never get a reply after handover.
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

        // Box state and inventory have separate clocks. A delayed grant can still
        // hide a different box without replacing a newer item in this slot.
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

        // ---- Battles and bridges ----------------------------------------------------------------------------------

        /// <summary>A reported kart is out of the battle (health below 1): tells the others who knocked it out.</summary>
        internal static void SendEliminatedSelf(Kart k)
        {
            if (!IsReported(k)) return;
            race.Notify(new EliminatedSelf
            {
                raceId = race.RaceId, attackerSlot = race.SlotOf(k.Effects.LastAttacker), tick = race.Tick, slot = NotifySlot(k),
            });
        }

        // Battles and online Last Man Standing. The server says a kart is out (its own client reported it in a battle, or
        // the server decided the lap's knockout), and it drives on as a ghost.
        static void OnEliminated(Eliminated m)
        {
            var k = race.KartOf(m.slot);
            var current = RaceManager.Current;
            if (k == null || current == null) return;
            if (current.Battle != null) current.Battle.EliminateShared(k);
            else if (current.LastManStanding != null) current.LastManStanding.EliminateShared(k);
        }

        /// <summary>The local kart set <paramref name="bridge"/> off at <paramref name="tick"/>; the server's first trigger wins.</summary>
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

    /// <summary>Per-step work of <see cref="OnlineItems"/> (projectile reports, ended uses); lives on the online race object.</summary>
    [DefaultExecutionOrder(1100)]
    sealed class OnlineItemsTicker : MonoBehaviour
    {
        internal OnlineRace race;

        void FixedUpdate() => OnlineItems.Tick();

        void OnDestroy() => OnlineItems.StopFor(race);
    }
}
