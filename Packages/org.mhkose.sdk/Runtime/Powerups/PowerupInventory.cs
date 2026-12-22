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
    /// Holds the kart's current powerup and fires it on input. Items with several charges wait
    /// <see cref="PowerupDefinition.useCooldown"/> between uses. Fire presses during the wait do nothing. Each use gets
    /// its own <see cref="PowerupContext.usage"/> id. In a battle an item from a box first loads for
    /// <see cref="GameConfig.battleItemLoadSeconds"/> after the roulette stops (<see cref="Loading"/>), and the kart
    /// drives through boxes until it has loaded. The special a random special turns into does not load again. All timers
    /// run in physics steps. Online the server decides what a box gives. The roulette stops on the server's reply or a
    /// timeout.
    /// </summary>
    [RequireComponent(typeof(Kart))]
    public partial class PowerupInventory : MonoBehaviour
    {
        const int NoBox = -1;
        // Neither a box nor a random special may lock the inventory for the rest of the race if no reply comes.
        const float GrantTimeout = 5f;

        public PowerupDefinition Held { get; private set; }
        public int Charges { get; private set; }
        /// <summary>The roulette runs: an item was given and is not revealed yet, or online the server's answer is awaited.</summary>
        public bool Rolling => RaceClock.Ticks < rollUntilTick || pendingBox != NoBox;
        /// <summary>An item is held (the roulette has stopped). It may still be cooling down (<see cref="CoolingDown"/>).</summary>
        public bool HasItem => Held != null && !Rolling;
        /// <summary>The held item was just used and its next charge is not ready yet.</summary>
        public bool CoolingDown => Held != null && RaceClock.Ticks < cooldownUntilTick;
        /// <summary>Battles: the revealed item is still loading and cannot be used yet (<see cref="LoadProgress01"/>).</summary>
        public bool Loading => HasItem && RaceClock.Ticks < loadUntilTick;
        /// <summary>
        /// How far the held item has loaded, 0 at the reveal to 1 when it can be used, at the race time of the picture
        /// drawn now (smooth between physics steps). 1 when it is not loading.
        /// </summary>
        public float LoadProgress01
        {
            get
            {
                if (!Loading) return 1f;
                var start = RaceClock.SecondsAt(loadFromTick);
                var span = RaceClock.SecondsAt(loadUntilTick) - start;
                return span > 0d ? Mathf.Clamp01((float)((RaceClock.RenderSeconds - start) / span)) : 1f;
            }
        }
        /// <summary>
        /// MHK2: a box replaces the held item, in a battle only once the item has loaded (a kart whose item still rolls or
        /// loads drives through). Otherwise only empty karts collect. Never while a pickup waits for the server.
        /// </summary>
        public bool CanReceive => pendingBox == NoBox &&
                                  (Held == null || (Config.itemBoxReplacesHeld && !(PowerupRoller.Battle && (Rolling || Loading))));
        /// <summary>The held item's visual (<see cref="PowerupDefinition.heldPrefab"/>) while it is shown, else null.</summary>
        public Transform HeldVisual => heldVisual != null && heldVisual.activeInHierarchy ? heldVisual.transform : null;
        /// <summary>Items received so far: changes with every pickup, also when a box gives the item already held.</summary>
        public int Received { get; private set; }

        Kart kart;
        bool lastFire;
        // Race ticks (RaceClock.Ticks, counted before every kart and item steps) at which the roulette, the battle loading
        // and the cooldown end, and at which the loading began (the reveal).
        int rollUntilTick;
        int loadFromTick;
        int loadUntilTick;
        int cooldownUntilTick;
        // Race tick of the last use, which a shortened cooldown counts from.
        int usedAtTick;
        bool revealPending;
        GameObject heldVisual;
        float heldHiddenUntil;
        int pendingBox = NoBox;
        int pendingUntilTick;
        uint lastRequest;
        uint pendingRequest;
        uint predictedUse;
        int useDeadline;
        uint recoveryRequest;
        int recoveryBox;
        int retryTick;

        internal uint NextPickupRequest => lastRequest + 1;
        internal uint ConfirmedRevision { get; private set; }
        // Several charges can be fired within one RTT. Each use expects the revision after the previous one.
        internal uint ExpectedRevision { get; private set; }

        [AutoStaticsCleanup] static int lastUsage;

        static GameConfig Config => GameRoot.Instance.Config;

        void Awake() => kart = GetComponent<Kart>();

        /// <summary>
        /// Starts the roulette for <paramref name="def"/> if the kart can receive an item. <paramref name="loads"/> = false
        /// skips the battle loading (the special from a random special).
        /// </summary>
        public void Give(PowerupDefinition def, bool loads = true)
        {
            if (def == null || !CanReceive) return;
            Take(def, Mathf.Max(1, ChargesOf(def)), RaceClock.Ticks, loads);
        }

        void Take(PowerupDefinition def, int charges, int tick, bool loads)
        {
            DestroyHeldVisual();
            Held = def;
            Received++;
            Charges = charges;
            cooldownUntilTick = 0;
            heldHiddenUntil = 0f;
            var roulette = Config.itemRouletteSeconds;
            var load = loads && PowerupRoller.Battle ? Config.battleItemLoadSeconds : 0f;
            rollUntilTick = tick + StepsOf(roulette);
            loadUntilTick = tick + StepsOf(roulette + load);
            loadFromTick = loadUntilTick - StepsOf(load);
            revealPending = true;
            if (!Rolling) Reveal();
        }

        // Whole physics steps of a duration: a cooldown or roulette ends on the same step at any frame rate.
        static int StepsOf(float seconds) => seconds > 0f ? Mathf.CeilToInt(seconds / Time.fixedDeltaTime - StepRounding) : 0;

        const float StepRounding = 1e-3f;

        void Reveal()
        {
            revealPending = false;
            ShowHeld();
        }

        /// <summary>Hide a replacement until the server confirms the swap. A contested pickup must not cost a charge.</summary>
        public void BeginPending(int boxId, uint useId = 0)
        {
            DestroyHeldVisual();
            pendingBox = boxId;
            pendingRequest = boxId == RaceProtocol.UseGrantBox ? useId : ++lastRequest;
            pendingUntilTick = RaceClock.Ticks + StepsOf(GrantTimeout);
        }

        public bool IsPending(int boxId) => pendingBox != NoBox && pendingBox == boxId;

        internal bool Awaiting(int boxId, uint requestId) =>
            requestId != 0 && requestId == pendingRequest && IsPending(boxId);

        internal int CancelPending(bool reveal = true)
        {
            var box = pendingBox;
            if (box == NoBox) return box;
            pendingBox = NoBox;
            pendingRequest = 0;
            if (reveal && HasItem) Reveal();
            return box;
        }

        internal void StopPredicting()
        {
            recoveryRequest = predictedUse = 0;
            ExpectedRevision = ConfirmedRevision;
        }

        internal void Grant(ItemGranted m, PowerupDefinition def)
        {
            if (Awaiting(m.boxId, m.requestId)) CancelPending(m.revision <= ConfirmedRevision);
            if (m.boxId == recoveryBox && m.requestId == recoveryRequest) recoveryRequest = 0;
            if (m.revision <= ConfirmedRevision) return;
            if (m.boxId != RaceProtocol.UseGrantBox) lastRequest = System.Math.Max(lastRequest, m.requestId);
            ConfirmedRevision = ExpectedRevision = m.revision;
            predictedUse = 0;
            if (def == null || m.charges == 0)
            {
                Clear();
                return;
            }
            Take(def, m.charges, m.tick, m.boxId != RaceProtocol.UseGrantBox);
            loadUntilTick = (int)m.usableAtTick;
        }

        // Match timeout replies to the exact prediction, including a retry on the same box.
        // Never undo a later predicted charge while its acknowledgement is still in flight.
        internal bool AcceptCorrection(Inventory m)
        {
            if (m.requestId != 0)
            {
                if (m.requestId != recoveryRequest || m.boxId != recoveryBox) return false;
                recoveryRequest = 0;
            }
            else if (m.revision == ConfirmedRevision) return false;
            return m.revision >= ConfirmedRevision && m.lastUseId >= predictedUse;
        }

        // Corrections don't award another pickup.
        internal void Reconcile(PowerupDefinition def, int charges, uint usableAtTick, uint lastPickup, uint revision)
        {
            var predictedCharge = predictedUse != 0 && Held == def && Charges == charges;
            lastRequest = System.Math.Max(lastRequest, lastPickup);
            ConfirmedRevision = ExpectedRevision = revision;
            predictedUse = 0;
            if (def == null || charges == 0)
            {
                Clear();
                return;
            }
            var sameItem = Held == def;
            if (!sameItem)
            {
                DestroyHeldVisual();
                heldHiddenUntil = 0f;
            }
            Held = def;
            Charges = charges;
            var readyAt = (int)usableAtTick;
            if (charges == Mathf.Max(1, ChargesOf(def)))
            {
                // An item this only confirms keeps its timers, which know whether it loads after its roulette.
                if (!sameItem || loadUntilTick != readyAt)
                {
                    var load = PowerupRoller.Battle ? StepsOf(Config.battleItemLoadSeconds) : 0;
                    rollUntilTick = loadFromTick = readyAt - load;
                    loadUntilTick = readyAt;
                }
                cooldownUntilTick = 0;
            }
            else
            {
                rollUntilTick = loadUntilTick = 0;
                // The server enforces the shortest legal cooldown. A successful hammer swing can take longer.
                cooldownUntilTick = predictedCharge ? Mathf.Max(cooldownUntilTick, readyAt) : readyAt;
            }
            revealPending = Rolling;
            if (Rolling) DestroyHeldVisual();
            else Reveal();
        }

        /// <summary>
        /// Lets the held item's next charge come sooner, <paramref name="seconds"/> after the last use at the latest (a
        /// hammer swing that bashed nobody).
        /// </summary>
        public void ShortenCooldown(float seconds)
        {
            if (Held == null) return;
            cooldownUntilTick = Mathf.Min(cooldownUntilTick, usedAtTick + StepsOf(seconds));
        }

        // Battles may give fewer charges (PowerupDefinition.battleCharges, MHK Extra hammer: 1 instead of 3).
        static int ChargesOf(PowerupDefinition def)
        {
            var race = Race.RaceManager.Current;
            return def.battleCharges > 0 && race != null && race.IsBattle ? def.battleCharges : def.charges;
        }

        // Never 0 (= no use): wraps to 1 after int.MaxValue uses.
        static int NextUsage() => lastUsage = lastUsage == int.MaxValue ? 1 : lastUsage + 1;

        /// <summary>Drops the held item without using it (a pickup waiting for the server stays pending).</summary>
        public void Clear()
        {
            Held = null;
            Charges = 0;
            rollUntilTick = 0;
            loadUntilTick = 0;
            cooldownUntilTick = 0;
            revealPending = false;
            DestroyHeldVisual();
        }

        // Nulled at once: Destroy only takes effect at the end of the frame, and ShowHeld must not see the old one.
        void DestroyHeldVisual()
        {
            if (heldVisual != null) Destroy(heldVisual);
            heldVisual = null;
        }

        void FixedUpdate()
        {
            var tick = RaceClock.Ticks;
            if (pendingBox != NoBox && tick >= pendingUntilTick)
            {
                recoveryBox = pendingBox;
                recoveryRequest = pendingRequest;
                retryTick = tick;
                OnlineItems.CancelPickup(this);
            }
            if (predictedUse != 0 && tick >= useDeadline && recoveryRequest == 0)
            {
                recoveryBox = RaceProtocol.UseGrantBox;
                recoveryRequest = predictedUse;
                retryTick = tick;
            }
            if (recoveryRequest != 0 && tick >= retryTick)
            {
                OnlineItems.RequestInventory(kart, recoveryBox, recoveryRequest);
                retryTick = tick + StepsOf(GrantTimeout);
            }
            if (revealPending && !Rolling) Reveal();
        }

        // The held visual is presentation: it hides on frame time.
        void Update()
        {
            if (heldVisual != null && !heldVisual.activeSelf && Time.time >= heldHiddenUntil) heldVisual.SetActive(true);
        }

        void ShowHeld()
        {
            if (Held == null || Held.heldPrefab == null || heldVisual != null) return;
            heldVisual = Instantiate(Held.heldPrefab, KartMounts.Parent(kart));
            heldVisual.transform.localPosition += KartMounts.Point(kart, Held.heldMount);
            if (Time.time < heldHiddenUntil) heldVisual.SetActive(false);
        }

        /// <summary>
        /// Hides the held-item visual for <paramref name="seconds"/>, e.g. while a use prefab animates its own copy of
        /// it (hammer swing). It reappears afterwards if charges are left.
        /// </summary>
        public void HideHeldVisual(float seconds)
        {
            heldHiddenUntil = Time.time + seconds;
            if (heldVisual != null) heldVisual.SetActive(false);
        }

        /// <summary>Edge-triggered use, aimed backwards while "look back" is held. A press while the item loads or cools down is ignored.</summary>
        public void HandleInput(in KartInput input)
        {
            if (input.fire && !lastFire) TryUse(input.lookBack);
            lastFire = input.fire;
        }

        // Online the use gets its network id and is announced with the pose it spawned from and the target it chose. A
        // mirrored AI kart never uses items by itself: its uses come from its AI host (ItemUsed).
        void TryUse(bool backwards)
        {
            if (!HasItem || Loading || CoolingDown || kart.IsRemote || OnlineItems.IsMirror(kart)) return;
            var def = Held;
            if (Config.usingItemCancelsBuffs) kart.Effects.EndExclusiveBuffs();
            var online = OnlineItems.IsReported(kart);
            var usage = online ? OnlineItems.NextUseId(kart) : NextUsage();
            RaceManager.ItemUsed(kart, def, usage);
            transform.GetPositionAndRotation(out var position, out var rotation);
            GameObject spawned = null;
            if (def.usePrefab != null)
                spawned = PowerupFx.SpawnAndLaunch(def.usePrefab, position, rotation, new PowerupContext(kart, def, backwards, usage));
            else Debug.LogWarning($"[Powerups] '{def.Id}' has no use prefab.");
            if (online && !OnlineItems.SendUse(kart, usage, position, rotation, backwards, spawned)) return;
            Audio.AudioManager.PlaySfx(def.useSound, transform);
            Charges--;
            usedAtTick = RaceClock.Ticks;
            if (Charges <= 0) Clear();
            else cooldownUntilTick = RaceClock.Ticks + StepsOf(def.useCooldown);
            if (online)
            {
                predictedUse = (uint)usage;
                ExpectedRevision++;
                useDeadline = RaceClock.Ticks + StepsOf(GrantTimeout);
            }
        }
    }
}
