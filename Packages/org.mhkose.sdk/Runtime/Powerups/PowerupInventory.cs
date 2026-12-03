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
        // Online: the box whose item the server has not answered yet, and how long the roulette has run for it (s).
        int pendingBox = NoBox;
        float pendingTime;

        [AutoStaticsCleanup] static int lastUsage;

        static GameConfig Config => GameRoot.Instance.Config;

        void Awake() => kart = GetComponent<Kart>();

        /// <summary>Starts the roulette for <paramref name="def"/> if the kart can receive an item.</summary>
        public void Give(PowerupDefinition def)
        {
            if (def == null || !CanReceive) return;
            Take(def, Mathf.Max(1, ChargesOf(def)), 0f);
        }

        // elapsed: seconds since the pickup, already spent waiting for the server or on the AI host. The roulette and the
        // battle loading run for the rest of their usual time.
        void Take(PowerupDefinition def, int charges, float elapsed)
        {
            DestroyHeldVisual();
            Held = def;
            Received++;
            Charges = charges;
            cooldownUntilTick = 0;
            heldHiddenUntil = 0f;
            var roulette = Config.itemRouletteSeconds;
            var load = PowerupRoller.Battle ? Config.battleItemLoadSeconds : 0f;
            rollUntilTick = RaceClock.Ticks + StepsOf(roulette - elapsed);
            loadUntilTick = RaceClock.Ticks + StepsOf(roulette + load - elapsed);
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

        /// <summary>
        /// Online: the kart touched item box <paramref name="boxId"/> and asked the server for its item. The held item
        /// goes (a box replaces it, as offline) and the roulette spins until <see cref="Grant"/> or <see cref="Deny"/>.
        /// </summary>
        public void BeginPending(int boxId)
        {
            Clear();
            pendingBox = boxId;
            pendingTime = 0f;
        }

        /// <summary>
        /// Online: the server gave <paramref name="def"/> with <paramref name="charges"/> for box <paramref name="boxId"/>.
        /// The roulette stops no earlier than <see cref="GameConfig.itemRouletteSeconds"/> after the pickup, and a battle's
        /// loading counts from that moment too.
        /// </summary>
        public void Grant(int boxId, PowerupDefinition def, int charges)
        {
            if (boxId != pendingBox) return;
            pendingBox = NoBox;
            if (def != null) Take(def, Mathf.Max(1, charges), pendingTime);
        }

        /// <summary>Online: the server refused box <paramref name="boxId"/>: the roulette stops empty.</summary>
        public void Deny(int boxId)
        {
            if (boxId == pendingBox) pendingBox = NoBox;
        }

        /// <summary>Online: this kart asked the server for box <paramref name="boxId"/> and waits for the answer.</summary>
        public bool IsPending(int boxId) => pendingBox != NoBox && pendingBox == boxId;

        /// <summary>
        /// Online: a mirrored AI kart (<see cref="OnlineItems.IsMirror"/>) got <paramref name="def"/> from the server, its AI
        /// host's pickup <paramref name="elapsed"/> seconds ago: its roulette (and battle loading) runs for the rest of the
        /// usual time.
        /// </summary>
        public void ReceiveShared(PowerupDefinition def, int charges, float elapsed)
        {
            if (def != null) Take(def, Mathf.Max(1, charges), elapsed);
        }

        /// <summary>Online: a mirrored AI kart's use came from the server (its use is replayed): one charge goes.</summary>
        public void SpendShared()
        {
            if (Held == null) return;
            if (Config.usingItemCancelsBuffs) kart.Effects.EndExclusiveBuffs();
            Charges--;
            usedAtTick = RaceClock.Ticks;
            if (Charges <= 0) Clear();
            else cooldownUntilTick = RaceClock.Ticks + StepsOf(Held.useCooldown);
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
            if (pendingBox != NoBox) pendingTime += Time.fixedDeltaTime;
            if (pendingBox == Online.RaceProtocol.UseGrantBox && pendingTime > UseGrantTimeout) pendingBox = NoBox;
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
        }
    }
}
