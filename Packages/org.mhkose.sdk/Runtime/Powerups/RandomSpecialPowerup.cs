using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Swaps the item for the special powerup of another driver, picked at random. If there is none to pick, the kart gets
    /// a random powerup.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Random Special Powerup")]
    public partial class RandomSpecialPowerup : PowerupBehaviour
    {
        [Tooltip("Played at the kart when the item is used.")]
        [SerializeField] AudioClip revealSound;

        [AutoStaticsCleanup] static readonly List<PowerupDefinition> pool = new();

        protected override void OnLaunch()
        {
            if (Owner == null || (Owner.Inventory.Held == Context.definition && Owner.Inventory.Charges > 1))
            {
                Remove();
                return;
            }
            if (revealSound != null) PlaySfx(revealSound, Owner.transform);
            if (!OnlineItems.Active) return;
            if (OnlineItems.IsReported(Owner)) Owner.Inventory.BeginPending(RaceProtocol.UseGrantBox, (uint)Usage);
            Remove();
        }

        /// <summary>The inventory clears the used item right after the launch, so the new one can only be given here.</summary>
        protected override void Step(float dt)
        {
            if (Owner != null && !Owner.Eliminated && !Owner.IsRemote)
            {
                var pick = Draw();
                Owner.Inventory.Give(pick != null ? pick : PowerupRoller.Roll(Owner), loads: false);
            }
            Remove();
        }

        PowerupDefinition Draw()
        {
            CollectPool(GameRoot.Instance.Content, null, PowerupRoller.RaceSession, pool);
            if (Owner.Character != null) pool.Remove(Owner.Character.specialPowerup);
            PowerupDefinition pick = null;
            if (pool.Count > 0)
                pick = pool[Mathf.Min(pool.Count - 1, (int)(RaceClock.Value01(OnlineItems.SeedOf(Usage), 0) * pool.Count))];
            pool.Clear();
            return pick;
        }

        /// <summary>
        /// Collects the specials that can be picked, sorted by id. With <paramref name="lobbyPacks"/> only the content of
        /// those packs counts.
        /// </summary>
        public static void CollectPool(ContentRegistry content, IReadOnlyList<string> lobbyPacks, GameSession session, List<PowerupDefinition> into)
        {
            into.Clear();
            var characters = content.All<CharacterDefinition>();
            for (var i = 0; i < characters.Count; i++)
            {
                var special = characters[i].specialPowerup;
                if (!ItemOdds.Allows(special, session) || into.Contains(special) || IsRandomSpecial(special)) continue;
                if (lobbyPacks != null && (!ContentManifests.IsLobbyContent(content, characters[i], lobbyPacks)
                                           || !ContentManifests.IsLobbyContent(content, special, lobbyPacks))) continue;
                into.Add(special);
            }
            into.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        }

        public static bool IsRandomSpecial(PowerupDefinition def) =>
            def != null && def.usePrefab != null && def.usePrefab.GetComponent<RandomSpecialPowerup>() != null;
    }
}
