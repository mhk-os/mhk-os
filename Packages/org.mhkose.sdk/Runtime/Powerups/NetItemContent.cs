using MHK.Core;
using MHK.Modding;
using MHK.Online;
using MHK.Race;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Powerups
{
    /// <summary>
    /// The item part of an online race's <see cref="RaceLoaded"/>: what this client's track and content make of the
    /// item boxes, the item pool, the character specials and the item rules. The server draws from the agreed table.
    /// </summary>
    public static class NetItemContent
    {
        internal const float WeightStep = 1f / (RaceProtocol.PoolWeights - 1);
        const float MsPerSecond = 1000f;

        /// <summary>
        /// Declares scene objects and item rules after <see cref="OnlineItems.Begin"/> collects the loaded objects.
        /// </summary>
        public static void Fill(RaceLoaded loaded, RaceManager race)
        {
            var content = GameRoot.Instance.Content;
            var config = GameRoot.Instance.Config;
            var packs = OnlineLobby.Current != null ? OnlineLobby.Current.settings.packs : null;

            loaded.boxes.Clear();
            foreach (var b in OnlineItems.Boxes)
            {
                if (!StableOrder.ValidId(b.gameplayId))
                {
                    loaded.problem = $"Update or rebuild the track pack. Missing or invalid box ID '{b.gameplayId}' on {b.name}.";
                    return;
                }
                var id = b.fixedPowerupId ?? "";
                if (b.FixedPickup && packs != null)
                {
                    // A local status pickup would otherwise still apply even if the server denied the box.
                    var def = content.Get<ContentDefinition>(id);
                    var pack = ContentManifests.PackOf(id);
                    if (def is not (PowerupDefinition or StatusEffectDefinition) &&
                        (pack == ContentManifests.GamePackId || packs.Contains(pack)))
                    {
                        loaded.problem = $"Missing fixed pickup {id} on box {b.gameplayId}";
                        return;
                    }
                    if (def is not (PowerupDefinition or StatusEffectDefinition) || !ContentManifests.IsLobbyContent(content, def, packs))
                    {
                        b.gameObject.SetActive(false);
                        id = "@disabled";
                    }
                }
                loaded.boxes.Add(new ItemBoxInfo
                {
                    id = b.gameplayId,
                    pos = b.transform.position,
                    respawnTenths = b.RespawnTenths,
                    fixedContent = id,
                });
            }

            loaded.bridges.Clear();
            foreach (var b in OnlineItems.Bridges)
            {
                if (!StableOrder.ValidId(b.gameplayId) || b.gates.Count < 2)
                {
                    loaded.problem = $"Update or rebuild the track pack. Missing or invalid bridge ID or gates '{b.gameplayId}' on {b.name}.";
                    return;
                }
                loaded.bridges.Add(new BridgeInfo
                {
                    id = b.gameplayId,
                    start = Centre(b.gates[0]),
                    end = Centre(b.gates[^1]),
                    triggerMs = Milliseconds(b.triggerWait),
                    dropMs = Milliseconds(b.dropWait),
                });
                Vector3 Centre(CollapsingBridge.Gate gate) => b.transform.TransformPoint((gate.left + gate.right) * 0.5f);
            }

            // A cross-pack special resolves only on clients with that pack installed.
            loaded.specials.Clear();
            var online = OnlineRace.Current;
            if (online != null)
                // A stand-in or an already despawned kart must not change a grid slot's special.
                foreach (var slot in online.Setup.grid)
                {
                    var character = content.Get<CharacterDefinition>(slot.characterId);
                    var special = character != null ? character.specialPowerup : null;
                    if (!ItemOdds.Allows(special, race.Session)) continue;
                    if (packs != null && !ContentManifests.IsLobbyContent(content, special, packs)) continue;
                    loaded.specials.Add(new SpecialEntry { slot = slot.slot, powerupId = special.Id });
                }
            loaded.specials.Sort((a, b) => a.slot.CompareTo(b.slot));

            // Every driver's special of the lobby's content, whoever races, for the server's draw of a random special.
            loaded.specialPool.Clear();
            loaded.randomSpecials.Clear();
            using var _ = ListPool<PowerupDefinition>.Get(out var specials);
            RandomSpecialPowerup.CollectPool(content, packs, race.Session, specials);
            foreach (var s in specials) loaded.specialPool.Add(s.Id);
            foreach (var c in content.All<CharacterDefinition>())
            {
                var special = c.specialPowerup;
                if (!RandomSpecialPowerup.IsRandomSpecial(special) || loaded.randomSpecials.Contains(special.Id)) continue;
                if (!ItemOdds.Allows(special, race.Session)) continue;
                if (packs != null && (!ContentManifests.IsLobbyContent(content, c, packs)
                                      || !ContentManifests.IsLobbyContent(content, special, packs))) continue;
                loaded.randomSpecials.Add(special.Id);
            }
            loaded.randomSpecials.Sort(string.CompareOrdinal);
            FillPool(loaded, content, race.Session);

            loaded.battleLoadMs = Milliseconds(config.battleItemLoadSeconds);
            loaded.rules = new ItemRules
            {
                replacesHeld = config.itemBoxReplacesHeld,
                rouletteMs = Mathf.RoundToInt(config.itemRouletteSeconds * MsPerSecond),
            };
        }

        /// <summary>Samples the enabled curves for the server and supplies charges for non-random pickups.</summary>
        public static void FillPool(RaceLoaded loaded, ContentRegistry content, GameSession session)
        {
            loaded.pool.Clear();
            using var _ = ListPool<ItemPoolEntry>.Get(out var pool);
            ItemOdds.BuildPool(content, session, pool);
            foreach (var item in pool)
            {
                var entry = Entry(item.powerup);
                for (var i = 0; i < entry.weights.Length; i++) entry.weights[i] = item.WeightAt(i * WeightStep);
                loaded.pool.Add(entry);
            }

            // The server also looks up special and fixed charges here. Leave their draw weights at zero.
            foreach (var id in loaded.specialPool) AddCharges(id);
            foreach (var id in loaded.randomSpecials) AddCharges(id);
            foreach (var slot in loaded.specials) AddCharges(slot.powerupId);
            if (session.mode != GameMode.Battle)
                foreach (var box in loaded.boxes)
                    if (!string.IsNullOrEmpty(box.fixedContent) && box.fixedContent != ItemBox.CharacterSpecialId)
                        AddCharges(box.fixedContent);
            loaded.pool.Sort((a, b) => string.CompareOrdinal(a.powerupId, b.powerupId));

            void AddCharges(string id)
            {
                var p = content.Get<PowerupDefinition>(id);
                if (p == null || (p.charges <= 1 && p.battleCharges <= 1) || !ItemOdds.Allows(p, session)) return;
                if (OnlineLobby.Current != null && !ContentManifests.IsLobbyContent(content, p, OnlineLobby.Current.settings.packs)) return;
                foreach (var entry in loaded.pool)
                    if (entry.powerupId == p.Id) return;
                loaded.pool.Add(Entry(p));
            }
        }

        static int Milliseconds(float seconds) => Mathf.Clamp(Mathf.RoundToInt(seconds * MsPerSecond), 0, ushort.MaxValue);

        static PoolEntry Entry(PowerupDefinition p)
        {
            var cooldown = p.useCooldown;
            if (p.usePrefab != null && p.usePrefab.TryGetComponent<HammerSwingPowerup>(out var hammer))
                cooldown = Mathf.Min(cooldown, hammer.MissCooldown);
            return new PoolEntry
            {
                powerupId = p.Id, charges = p.charges, battleCharges = p.battleCharges, cooldownMs = Milliseconds(cooldown),
            };
        }
    }
}
