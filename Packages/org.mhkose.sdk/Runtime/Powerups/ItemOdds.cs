using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>A powerup that random item boxes can give, with a weight that depends on the race position.</summary>
    public readonly struct ItemPoolEntry
    {
        public readonly PowerupDefinition powerup;

        public ItemPoolEntry(PowerupDefinition powerup) => this.powerup = powerup;

        public float WeightAt(float positionFraction) => powerup.WeightFor(positionFraction);
    }

    /// <summary>Decides which powerups can appear in a race. Players switch them on and off, and packs set how likely they are.</summary>
    public static class ItemOdds
    {
        public static bool Eligible(PowerupDefinition p) => p != null && !p.excludeFromItemBoxes;

        static bool Gives(ContentRegistry content, PowerupDefinition p, IReadOnlyList<string> lobbyPacks) =>
            Eligible(p) && (lobbyPacks == null || ContentManifests.IsLobbyContent(content, p, lobbyPacks));

        /// <summary>Lists every box item in the selected packs. Items missing from <paramref name="custom"/> are on.</summary>
        public static void Resolve(ContentRegistry content, IReadOnlyList<string> lobbyPacks, IReadOnlyList<PowerupOdds> custom, List<PowerupOdds> into)
        {
            into.Clear();
            var all = content.All<PowerupDefinition>();
            for (var i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (Gives(content, p, lobbyPacks)) into.Add(new PowerupOdds(p.Id, Enabled(custom, p.Id, true)));
            }
        }

        /// <summary>Returns whether the player has saved a selection of their own.</summary>
        public static bool PlayerOdds(ContentRegistry content, UserSettings settings, List<PowerupOdds> into)
        {
            Resolve(content, null, settings.ownItemOdds, into);
            return settings.ownItemOdds.Count > 0;
        }

        static bool Enabled(IReadOnlyList<PowerupOdds> odds, string id, bool whenMissing)
        {
            if (odds == null || odds.Count == 0) return true;
            for (var i = 0; i < odds.Count; i++)
                if (string.Equals(odds[i].id, id, StringComparison.OrdinalIgnoreCase)) return odds[i].Enabled;
            return whenMissing;
        }

        /// <summary>0 when every listed item is off.</summary>
        public static float Total(IReadOnlyList<PowerupOdds> odds)
        {
            var sum = 0f;
            for (var i = 0; i < odds.Count; i++) sum += Mathf.Max(0f, odds[i].percent);
            return sum;
        }

        public static bool AnyEnabled(ContentRegistry content, IReadOnlyList<PowerupOdds> resolved, bool battle)
        {
            for (var i = 0; i < resolved.Count; i++)
            {
                if (!resolved[i].Enabled) continue;
                var p = content.Get<PowerupDefinition>(resolved[i].id);
                if (Eligible(p) && (battle || !p.battleOnly)) return true;
            }
            return false;
        }

        /// <summary>Fixed and special powerups need no place in the random pool, but the player can still switch them off.</summary>
        internal static bool Allows(PowerupDefinition p, GameSession session, bool random = false)
        {
            if (p == null || (p.battleOnly && session?.mode != GameMode.Battle)) return false;
            if (session == null) return true;
            if (!session.powerupsEnabled) return false;
            return Enabled(session.powerupOdds, p.Id, !random || !session.online);
        }

        /// <summary>Lists the powerups that random item boxes can give in this session. The server gets its weights from the same list.</summary>
        public static void BuildPool(ContentRegistry content, GameSession session, List<ItemPoolEntry> into)
        {
            into.Clear();
            var packs = session != null && session.online && OnlineLobby.Current != null ? OnlineLobby.Current.settings.packs : null;
            var all = content.All<PowerupDefinition>();
            for (var i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (Gives(content, p, packs) && Allows(p, session, random: true)) into.Add(new ItemPoolEntry(p));
            }
        }
    }
}
