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
    /// Gives a powerup to a kart that drives through it and comes back after a while. Add an <see cref="ItemBoxLook"/> as
    /// a child to show the box.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Item Box")]
    public partial class ItemBox : MonoBehaviour
    {
        public const string CharacterSpecialId = "@special";

        [Tooltip("Id of the box for online races, unique in the track. Leave it empty and it is filled in when the scene is baked.")]
        public string gameplayId;

        [Tooltip("Id of the powerup or status effect the box always gives. '@special' gives the driver's own special. " +
                 "Leave it empty for a random powerup.")]
        public string fixedPowerupId;
        [Tooltip("Distance in metres at which a kart picks up the box.")]
        [SerializeField] float radius = 1.4f;
        [Tooltip("Seconds until the box comes back. 0 or less uses the game's normal time. Battles can take longer.")]
        [SerializeField] float respawnSeconds = -1f;
        [Tooltip("Child that shows the box, usually one with an Item Box Look. It is hidden until the box comes back.")]
        [SerializeField] GameObject visual;
        [Tooltip("Effect prefab spawned when the box is picked up.")]
        [SerializeField] GameObject pickupVfx;
        [Tooltip("Played when the box is picked up. If empty, the sound from the content pack is used.")]
        [SerializeField] AudioClip pickupSound;

        float hiddenTimer;
        PowerupInventory predictedBy;
        int respawnTick;
        int lastTakenTick = -1;
        const int TenthsPerSecond = 10;
        internal int RespawnTenths => Mathf.Clamp(Mathf.RoundToInt(RespawnSeconds * TenthsPerSecond), 1, ushort.MaxValue);
        AudioClip resolvedPickupSound;

        [AutoStaticsCleanup] static readonly List<ItemBox> active = new();
        /// <summary>All enabled item boxes in the scene, including those waiting to come back.</summary>
        public static IReadOnlyList<ItemBox> Active => active;

        public bool Available => hiddenTimer <= 0f && respawnTick == 0;
        /// <summary>Index in the plan of the online race. -1 until it is mapped.</summary>
        public int NetId { get; internal set; } = -1;
        /// <summary>Respawn delay with the default and the battle minimum applied.</summary>
        public float RespawnSeconds
        {
            get
            {
                var config = GameRoot.Instance.Config;
                var seconds = respawnSeconds > 0 ? respawnSeconds : config.itemBoxRespawnSeconds;
                return PowerupRoller.Battle ? Mathf.Max(seconds, config.battleItemBoxRespawnSeconds) : seconds;
            }
        }

        /// <summary>True for a box with a fixed powerup or status effect. The driver's special does not count. Battles remove these boxes.</summary>
        public bool FixedPickup => !string.IsNullOrEmpty(fixedPowerupId) && fixedPowerupId != CharacterSpecialId;

        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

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

        /// <summary>False for a box that gives a status effect.</summary>
        public bool GivesPowerups() =>
            string.IsNullOrEmpty(fixedPowerupId) || fixedPowerupId == CharacterSpecialId ||
            GameRoot.Instance.Content.Get<StatusEffectDefinition>(fixedPowerupId) == null;

        /// <summary>False for a special box when the driver has no usable special and gets a random powerup.</summary>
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
            var race = Race.RaceManager.Current;
            if (race != null && (!race.ClockRunning || (race.IsOnline && !OnlineItems.Active))) return;
            var p = transform.position;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                var d = k.transform.position - p;
                if (d.sqrMagnitude > radius * radius || k.Effects.Hidden || k.IsRemote) continue;
                if (k.Eliminated && !(k.IsGhost && PowerupRoller.GhostItems)) continue;
                if (!TryGive(k)) continue;
                Collect(k.Inventory.IsPending(NetId) ? k.Inventory : null);
                break;
            }
        }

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

        /// <summary>Takes over the server's state. Must not play the pickup effects again.</summary>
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

        /// <summary>Undoes the picker's own prediction. A confirmed pickup or a newer one by another kart must stay.</summary>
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
