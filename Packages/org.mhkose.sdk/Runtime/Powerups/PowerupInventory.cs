using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Holds the kart's powerup and uses it when the driver fires.</summary>
    [RequireComponent(typeof(Kart))]
    public partial class PowerupInventory : MonoBehaviour
    {
        const int NoBox = -1;
        const float GrantTimeout = 5f;

        public PowerupDefinition Held { get; private set; }
        public int Charges { get; private set; }
        /// <summary>True until the new item is revealed. Online that includes the wait for the server's answer.</summary>
        public bool Rolling => RaceClock.Ticks < rollUntilTick || pendingBox != NoBox;
        /// <summary>True once the item is revealed, even while it can't be used yet.</summary>
        public bool HasItem => Held != null && !Rolling;
        public bool CoolingDown => Held != null && RaceClock.Ticks < cooldownUntilTick;
        /// <summary>True while a revealed item can't be used yet. Items only load in battles.</summary>
        public bool Loading => HasItem && RaceClock.Ticks < loadUntilTick;
        /// <summary>Loading progress from 0 to 1, smooth between physics steps. 1 when the item is not loading.</summary>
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
        /// <summary>Whether a box can give this kart an item. In battles a held item must have loaded before a box replaces it.</summary>
        public bool CanReceive => pendingBox == NoBox &&
                                  (Held == null || (Config.itemBoxReplacesHeld && !(PowerupRoller.Battle && (Rolling || Loading))));
        /// <summary>The model of the held item. Null while it is hidden.</summary>
        public Transform HeldVisual => heldVisual != null && heldVisual.activeInHierarchy ? heldVisual.transform : null;
        /// <summary>Number of items received so far. It also changes when a box gives the same item again.</summary>
        public int Received { get; private set; }

        Kart kart;
        bool lastFire;
        int rollUntilTick;
        int loadFromTick;
        int loadUntilTick;
        int cooldownUntilTick;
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
        /// <summary>Runs ahead of <see cref="ConfirmedRevision"/>, because several charges can be used before the server answers.</summary>
        internal uint ExpectedRevision { get; private set; }

        [AutoStaticsCleanup] static int lastUsage;

        static GameConfig Config => GameRoot.Instance.Config;

        void Awake() => kart = GetComponent<Kart>();

        /// <summary>
        /// Starts the roulette for an item. Does nothing if the kart can't receive one. Set <paramref name="loads"/> to
        /// false to skip the loading in battles.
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

        static int StepsOf(float seconds) => seconds > 0f ? Mathf.CeilToInt(seconds / Time.fixedDeltaTime - StepRounding) : 0;

        const float StepRounding = 1e-3f;

        void Reveal()
        {
            revealPending = false;
            ShowHeld();
        }

        /// <summary>Waits for the server's answer to a pickup. The held item is only hidden, because a refused pickup must not cost it.</summary>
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

        /// <summary>Takes over the server's state. Must not count as another pickup in <see cref="Received"/>.</summary>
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
                cooldownUntilTick = predictedCharge ? Mathf.Max(cooldownUntilTick, readyAt) : readyAt;
            }
            revealPending = Rolling;
            if (Rolling) DestroyHeldVisual();
            else Reveal();
        }

        /// <summary>Makes the next charge ready at most this many seconds after the last use.</summary>
        public void ShortenCooldown(float seconds)
        {
            if (Held == null) return;
            cooldownUntilTick = Mathf.Min(cooldownUntilTick, usedAtTick + StepsOf(seconds));
        }

        static int ChargesOf(PowerupDefinition def)
        {
            var race = Race.RaceManager.Current;
            return def.battleCharges > 0 && race != null && race.IsBattle ? def.battleCharges : def.charges;
        }

        /// <summary>Must never return 0, which means no use.</summary>
        static int NextUsage() => lastUsage = lastUsage == int.MaxValue ? 1 : lastUsage + 1;

        /// <summary>Drops the held item without using it. A pickup that waits for the server stays pending.</summary>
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

        /// <summary>Must clear the field at once, because Destroy only takes effect at the end of the frame.</summary>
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

        /// <summary>Hides the model of the held item for a while, so that a use prefab can show its own copy.</summary>
        public void HideHeldVisual(float seconds)
        {
            heldHiddenUntil = Time.time + seconds;
            if (heldVisual != null) heldVisual.SetActive(false);
        }

        /// <summary>Uses the item when the fire button goes down. A press while the item can't be used is ignored.</summary>
        public void HandleInput(in KartInput input)
        {
            if (input.fire && !lastFire) TryUse(input.lookBack);
            lastFire = input.fire;
        }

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
