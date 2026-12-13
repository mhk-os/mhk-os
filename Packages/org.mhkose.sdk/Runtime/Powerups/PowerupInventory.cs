using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Holds the kart's current powerup and fires it on input. Items with several charges wait
    /// <see cref="PowerupDefinition.useCooldown"/> between uses. Fire presses during the wait do nothing. Each use gets
    /// its own <see cref="PowerupContext.usage"/> id. In a battle a new item first loads for
    /// <see cref="GameConfig.battleItemLoadSeconds"/> after the roulette stops (<see cref="Loading"/>), and the kart
    /// drives through boxes until it has loaded. The roulette, the loading and the cooldown run in physics steps. Online the server
    /// decides what a box gives: the roulette spins until its <see cref="Grant"/> (or <see cref="Deny"/>) arrives.
    /// </summary>
    [RequireComponent(typeof(Kart))]
    public partial class PowerupInventory : MonoBehaviour
    {
        const int NoBox = -1;
        // Online a random special's roulette spins until the server answers. It stops empty after this long (s) without
        // an answer, e.g. when the server rejected the use.
        const float UseGrantTimeout = 5f;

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
        int pendingTick;
        int predictedUse;
        PowerupDefinition predictedItem;

        [AutoStaticsCleanup] static int lastUsage;

        static GameConfig Config => GameRoot.Instance.Config;

        void Awake() => kart = GetComponent<Kart>();

        /// <summary>Starts the roulette for <paramref name="def"/> if the kart can receive an item.</summary>
        public void Give(PowerupDefinition def)
        {
            if (def == null || !CanReceive) return;
            Take(def, Mathf.Max(1, ChargesOf(def)), RaceClock.Ticks);
        }

        void Take(PowerupDefinition def, int charges, int tick)
        {
            DestroyHeldVisual();
            predictedItem = null;
            Held = def;
            Received++;
            Charges = charges;
            cooldownUntilTick = 0;
            heldHiddenUntil = 0f;
            var roulette = Config.itemRouletteSeconds;
            var load = PowerupRoller.Battle ? Config.battleItemLoadSeconds : 0f;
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
        public void BeginPending(int boxId)
        {
            DestroyHeldVisual();
            pendingBox = boxId;
            pendingTick = RaceClock.Ticks;
        }

        /// <summary>
        /// Online: the server gave <paramref name="def"/> with <paramref name="charges"/> for box <paramref name="boxId"/>.
        /// The roulette stops no earlier than <see cref="GameConfig.itemRouletteSeconds"/> after the pickup, and a battle's
        /// loading counts from that moment too.
        /// </summary>
        public void Grant(int boxId, PowerupDefinition def, int charges, int tick)
        {
            if (boxId == pendingBox) pendingBox = NoBox;
            if (def != null) Take(def, Mathf.Max(1, charges), tick);
            else Clear();
        }

        /// <summary>The request failed. Reveal any previous item still held.</summary>
        public void Deny(int boxId)
        {
            if (!IsPending(boxId)) return;
            pendingBox = NoBox;
            if (HasItem) Reveal();
        }

        /// <summary>Online: this kart asked the server for box <paramref name="boxId"/> and waits for the answer.</summary>
        public bool IsPending(int boxId) => pendingBox != NoBox && pendingBox == boxId;

        /// <summary>Cancel an unanswered request when another client takes over this kart.</summary>
        internal int CancelPending()
        {
            var box = pendingBox;
            Deny(box);
            return box;
        }

        // Never restore a charge over a later use, a replacement grant or an item dropped by a hit.
        internal void RejectUse(int useId, int reason)
        {
            if (predictedItem == null || useId != predictedUse) return;
            if (pendingBox == Online.RaceProtocol.UseGrantBox) pendingBox = NoBox;
            if (reason != Online.ItemUseRejected.Cooldown)
            {
                Clear();
                return;
            }
            Held = predictedItem;
            predictedItem = null;
            Charges++;
            cooldownUntilTick = 0;
            heldHiddenUntil = 0f;
            if (!Rolling) Reveal();
        }

        /// <summary>A mirrored AI kart's cooldown counts from the host's use tick, not its arrival.</summary>
        public void SpendShared(int tick)
        {
            if (Held == null) return;
            if (Config.usingItemCancelsBuffs) kart.Effects.EndExclusiveBuffs();
            Charges--;
            usedAtTick = tick;
            if (Charges <= 0) Clear();
            else cooldownUntilTick = tick + StepsOf(Held.useCooldown);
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
            predictedItem = null;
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
            if (pendingBox == Online.RaceProtocol.UseGrantBox && RaceClock.Ticks - pendingTick > StepsOf(UseGrantTimeout)) CancelPending();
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
            Achievements.RaceAchievements.ItemUsed(kart, def, usage);
            transform.GetPositionAndRotation(out var position, out var rotation);
            GameObject spawned = null;
            if (def.usePrefab != null)
                spawned = PowerupFx.SpawnAndLaunch(def.usePrefab, position, rotation, new PowerupContext(kart, def, backwards, usage));
            else Debug.LogWarning($"[Powerups] '{def.Id}' has no use prefab.");
            if (online) OnlineItems.SendUse(kart, usage, position, rotation, backwards, spawned);
            Audio.AudioManager.PlaySfx(def.useSound, transform);
            Charges--;
            usedAtTick = RaceClock.Ticks;
            if (Charges <= 0) Clear();
            else cooldownUntilTick = RaceClock.Ticks + StepsOf(def.useCooldown);
            if (online)
            {
                predictedUse = usage;
                predictedItem = def;
            }
        }
    }
}
