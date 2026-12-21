using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Pickup placed on the track that gives a random powerup (<see cref="PowerupRoller"/>) and respawns after a delay
    /// (counted in physics steps, in battles at least <see cref="GameConfig.battleItemBoxRespawnSeconds"/>). A fixed id
    /// gives that powerup, applies that status effect on contact, or gives the character special
    /// (<see cref="CharacterSpecialId"/>). Boxes that give powerups are removed from races without items, fixed pickups
    /// (<see cref="FixedPickup"/>) from battles, where random boxes give health instead. Online the server decides what a
    /// box gives and who got it (<see cref="OnlineItems"/>). Status effects stay local.
    /// A ghost kart (<see cref="Kart.IsGhost"/>) gets a light powerup from any powerup box
    /// (<see cref="PowerupRoller.RollGhost"/>) and skips status effect boxes. Without <see cref="PowerupRoller.GhostItems"/>
    /// it drives through every box and leaves it in place.
    /// </summary>
    public partial class ItemBox : MonoBehaviour
    {
        public const string CharacterSpecialId = "@special";

        [Tooltip("Unique online ID in this track, including its overlays. Leave blank for the scene baker to assign once.")]
        public string gameplayId;

        [Tooltip("Optional fixed powerup / effect id, or '@special'. Empty = random roll.")]
        public string fixedPowerupId;
        [SerializeField] float radius = 1.4f;
        [Tooltip("Respawn delay (s). <= 0 uses GameConfig.itemBoxRespawnSeconds. Battles wait at least " +
                 "GameConfig.battleItemBoxRespawnSeconds.")]
        [SerializeField] float respawnSeconds = -1f;
        [Tooltip("Visual root hidden while collected (its ItemBoxLook shows and animates the box).")]
        [SerializeField] GameObject visual;
        [SerializeField] GameObject pickupVfx;
        [SerializeField] AudioClip pickupSound;

        float hiddenTimer;
        PowerupInventory predictedBy;
        int respawnTick;
        int lastTakenTick = -1;
        const int TenthsPerSecond = 10;
        internal int RespawnTenths => Mathf.Clamp(Mathf.RoundToInt(RespawnSeconds * TenthsPerSecond), 1, ushort.MaxValue);
        AudioClip resolvedPickupSound;

        [AutoStaticsCleanup] static readonly List<ItemBox> active = new();
        /// <summary>All item boxes currently enabled in the scene (computer drivers plan their pickups from it).</summary>
        public static IReadOnlyList<ItemBox> Active => active;

        /// <summary>Can be collected now (not waiting to reappear).</summary>
        public bool Available => hiddenTimer <= 0f && respawnTick == 0;
        /// <summary>Index in the agreed race plan, -1 until mapped.</summary>
        public int NetId { get; internal set; } = -1;
        /// <summary>Respawn delay in seconds, at least <see cref="GameConfig.battleItemBoxRespawnSeconds"/> in battles.</summary>
        public float RespawnSeconds
        {
            get
            {
                var config = GameRoot.Instance.Config;
                var seconds = respawnSeconds > 0 ? respawnSeconds : config.itemBoxRespawnSeconds;
                return PowerupRoller.Battle ? Mathf.Max(seconds, config.battleItemBoxRespawnSeconds) : seconds;
            }
        }

        /// <summary>
        /// A fixed powerup or status effect, not a random roll or the character special. Battles have none and random
        /// boxes give health there.
        /// </summary>
        public bool FixedPickup => !string.IsNullOrEmpty(fixedPowerupId) && fixedPowerupId != CharacterSpecialId;

        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

        // Status effect pickups stay in races when items are off, as they did before.
        void Start()
        {
            if (FixedPickup && PowerupRoller.Battle)
            {
                gameObject.SetActive(false);
                return;
            }
            if (!GivesPowerups()) return;
            if (!PowerupRoller.ItemsEnabled || (FixedPickup && !ItemOdds.Allows(
                    GameRoot.Instance.Content.Get<PowerupDefinition>(fixedPowerupId), PowerupRoller.RaceSession)))
                gameObject.SetActive(false);
        }

        /// <summary>The box gives a powerup (random, fixed or the character special), not a status effect.</summary>
        public bool GivesPowerups() =>
            string.IsNullOrEmpty(fixedPowerupId) || fixedPowerupId == CharacterSpecialId ||
            GameRoot.Instance.Content.Get<StatusEffectDefinition>(fixedPowerupId) == null;

        /// <summary>The box gives <paramref name="k"/> its character's special (a '@special' box, not its random fallback).</summary>
        public bool GivesSpecial(Kart k) => fixedPowerupId == CharacterSpecialId && SpecialFor(k, GameRoot.Instance.Content) != null;

        void FixedUpdate()
        {
            if (respawnTick != 0)
            {
                if (Race.RaceClock.Ticks < respawnTick) return;
                respawnTick = 0;
                Show(true);
            }
            if (hiddenTimer > 0f)
            {
                hiddenTimer -= Time.fixedDeltaTime;
                if (hiddenTimer <= 0f) Show(true);
                return;
            }
            // The grid spawns over several frames, before online arbitration even starts. A kart already inside
            // the radius gets its first chance on GO, without having to leave and re-enter.
            var race = Race.RaceManager.Current;
            if (race != null && (!race.ClockRunning || (race.IsOnline && !OnlineItems.Active))) return;
            var p = transform.position;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                var d = k.transform.position - p;
                if (d.sqrMagnitude > radius * radius || k.Effects.Hidden || k.IsRemote) continue;
                // Eliminated karts take nothing, ghosts only when the race lets them.
                if (k.Eliminated && !(k.IsGhost && PowerupRoller.GhostItems)) continue;
                if (!TryGive(k)) continue;
                Collect(k.Inventory.IsPending(NetId) ? k.Inventory : null);
                break;
            }
        }

        // Confirm predictions and remote takes on the same timeline, without replaying local pickup effects.
        internal bool HideTaken(int tick, bool playEffects = true)
        {
            if (tick <= lastTakenTick) return false;
            lastTakenTick = tick;
            var until = tick + RespawnTenths * (RaceProtocol.TickRate / TenthsPerSecond);
            if (until <= Race.RaceClock.Ticks) return true;
            if (Available)
            {
                if (playEffects) Collect(null);
                else Show(false);
            }
            predictedBy = null;
            hiddenTimer = 0f;
            respawnTick = until;
            return true;
        }

        // A recovery snapshot must not replay the pickup sound or resurrect an expired take.
        internal void RestoreDeadline(uint freeAtTick)
        {
            hiddenTimer = 0f;
            predictedBy = null;
            respawnTick = freeAtTick > Race.RaceClock.Ticks ? (int)freeAtTick : 0;
            if (respawnTick > 0)
                lastTakenTick = respawnTick - RespawnTenths * (RaceProtocol.TickRate / TenthsPerSecond);
            Show(respawnTick == 0);
        }

        internal void ConfirmDeadline(uint freeAtTick)
        {
            if (freeAtTick <= Race.RaceClock.Ticks || freeAtTick <= respawnTick) return;
            RestoreDeadline(freeAtTick);
        }

        // A confirmed take or a newer prediction by a different kart survives a late refusal or timeout.
        internal void Restore(PowerupInventory picker)
        {
            if (predictedBy != picker) return;
            hiddenTimer = 0f;
            Show(true);
        }

        void Show(bool on)
        {
            if (on) predictedBy = null;
            if (visual != null) visual.SetActive(on);
        }

        bool TryGive(Kart k)
        {
            var content = GameRoot.Instance.Content;
            if (k.IsGhost) return TryGiveGhost(k);
            if (FixedPickup)
            {
                var effect = content.Get<StatusEffectDefinition>(fixedPowerupId);
                if (effect != null) return k.Effects.Apply(effect, k);
            }
            if (!k.Inventory.CanReceive || !PowerupRoller.ItemsEnabled) return false;
            if (OnlineItems.Active) return OnlineItems.RequestPickup(this, k);
            var def = PowerupFor(k, content);
            if (def == null) return false;
            k.Inventory.Give(def);
            return true;
        }

        // A ghost kart takes no status effect pickups and gets a light powerup instead of what the box holds. Online the
        // server picks it.
        bool TryGiveGhost(Kart k)
        {
            if (!GivesPowerups() || !PowerupRoller.GhostItems || !k.Inventory.CanReceive || !PowerupRoller.ItemsEnabled) return false;
            if (OnlineItems.Active) return OnlineItems.RequestPickup(this, k);
            var def = PowerupRoller.RollGhost();
            if (def == null) return false;
            k.Inventory.Give(def);
            return true;
        }

        PowerupDefinition PowerupFor(Kart k, ContentRegistry content)
        {
            if (string.IsNullOrEmpty(fixedPowerupId)) return PowerupRoller.Roll(k);
            if (fixedPowerupId != CharacterSpecialId) return content.Get<PowerupDefinition>(fixedPowerupId);
            var special = SpecialFor(k, content);
            return special != null ? special : PowerupRoller.Roll(k);
        }

        static PowerupDefinition SpecialFor(Kart k, ContentRegistry content)
        {
            var special = k.Character != null ? k.Character.specialPowerup : null;
            // Online only a special that is lobby content, like RaceLoaded.specials.
            if (!ItemOdds.Allows(special, PowerupRoller.RaceSession)) return null;
            if (OnlineRace.Current != null && OnlineLobby.Current != null
                && !ContentManifests.IsLobbyContent(content, special, OnlineLobby.Current.settings.packs)) return null;
            return special;
        }

        void Collect(PowerupInventory prediction)
        {
            predictedBy = prediction;
            if (resolvedPickupSound == null) resolvedPickupSound = pickupSound != null ? pickupSound : PackPickupSound();
            hiddenTimer = RespawnSeconds;
            Show(false);
            PowerupFx.Spawn(pickupVfx, transform.position, resolvedPickupSound);
        }

        static AudioClip PackPickupSound() =>
            ContentPack.Find(GameRoot.Instance.Content.Packs, p => p.itemPickupSound,
                Race.RaceManager.Current != null ? Race.RaceManager.Current.Track.OwnerPack : null);
    }
}
