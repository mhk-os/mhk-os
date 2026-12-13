using System.Collections.Generic;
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
    /// item boxes, the item pool, the character specials and the item rules. The server takes the racers' majority and
    /// draws items from it, so every value here must be the same on every client with the same content.
    /// </summary>
    public static class NetItemContent
    {
        internal const float WeightStep = 1f / (RaceProtocol.PoolWeights - 1);
        const float TenthsPerSecond = 10f;
        const float MsPerSecond = 1000f;

        /// <summary>
        /// Fills <paramref name="loaded"/> with boxes in <see cref="StableOrder"/>, the pool, specials per grid slot
        /// and rules for <paramref name="race"/> once its track and karts are loaded.
        /// </summary>
        public static void Fill(RaceLoaded loaded, RaceManager race)
        {
            var content = GameRoot.Instance.Content;
            var config = GameRoot.Instance.Config;

            loaded.boxes.Clear();
            var boxes = new List<ItemBox>();
            StableOrder.Collect(boxes);
            foreach (var b in boxes)
                loaded.boxes.Add(new ItemBoxInfo
                {
                    pos = b.transform.position,
                    respawnTenths = Mathf.RoundToInt(b.RespawnSeconds * TenthsPerSecond),
                    fixedContent = b.fixedPowerupId ?? "",
                });

            // A cross-pack special resolves only on clients with that pack installed.
            loaded.specials.Clear();
            var online = OnlineRace.Current;
            var packs = OnlineLobby.Current != null ? OnlineLobby.Current.settings.packs : null;
            if (online != null)
                foreach (var k in race.Karts)
                {
                    var slot = online.SlotOf(k);
                    var special = k.Character != null ? k.Character.specialPowerup : null;
                    if (slot < 0 || !ItemOdds.Allows(special, race.Session)) continue;
                    if (packs != null && !ContentManifests.IsLobbyContent(content, special, packs)) continue;
                    loaded.specials.Add(new SpecialEntry { slot = slot, powerupId = special.Id });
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

        static PoolEntry Entry(PowerupDefinition p) => new() { powerupId = p.Id, charges = p.charges, battleCharges = p.battleCharges };
    }
}
