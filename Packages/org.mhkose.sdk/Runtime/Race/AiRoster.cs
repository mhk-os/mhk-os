using System.Collections.Generic;
using MHK.Modding;
using MHK.Online;

namespace MHK.Race
{
    /// <summary>
    /// Picks karts for computer drivers. The kart lists must keep the registry's order, so that online players draw the same
    /// karts from the same seed.
    /// </summary>
    public static class AiRoster
    {
        /// <summary>All karts, or only those of the lobby's packs when they are given.</summary>
        public static List<KartDefinition> Karts(ContentRegistry content, IReadOnlyList<string> lobbyPacks = null) =>
            lobbyPacks != null ? ContentManifests.LobbyContent<KartDefinition>(content, lobbyPacks) : new List<KartDefinition>(content.All<KartDefinition>());

        /// <summary>Returns null when there are no karts.</summary>
        public static KartDefinition RandomKart(IReadOnlyList<KartDefinition> karts, System.Random rng) =>
            karts == null || karts.Count == 0 ? null : karts[rng.Next(karts.Count)];

        /// <summary>Uses Unity's random state. Returns null when there are no karts.</summary>
        public static KartDefinition RandomKart(IReadOnlyList<KartDefinition> karts) =>
            karts == null || karts.Count == 0 ? null : karts[UnityEngine.Random.Range(0, karts.Count)];

        /// <summary>A random kart, or the default one for a character that races without a kart.</summary>
        public static KartDefinition KartFor(ContentRegistry content, CharacterDefinition c, IReadOnlyList<KartDefinition> karts, System.Random rng) =>
            c != null && c.racesWithoutKart ? content.DefaultKart(c) : RandomKart(karts, rng);

        /// <summary>Uses Unity's random state.</summary>
        public static KartDefinition KartFor(ContentRegistry content, CharacterDefinition c, IReadOnlyList<KartDefinition> karts) =>
            c != null && c.racesWithoutKart ? content.DefaultKart(c) : RandomKart(karts);
    }
}
