using System.Collections.Generic;

namespace MHK.Online
{
    /// <summary>A kind of public lobby with a fixed mode and set of packs.</summary>
    public sealed class LobbyCategory
    {
        public readonly int id;
        public readonly RoomMode mode;
        public readonly string[] packs;
        /// <summary>Whether AI karts fill the places that no player takes.</summary>
        public readonly bool ai;

        public LobbyCategory(int id, RoomMode mode, bool ai, params string[] packs)
        {
            this.id = id;
            this.mode = mode;
            this.ai = ai;
            this.packs = packs;
        }
    }

    /// <summary>The categories of public lobbies, which have to match the server.</summary>
    public static class LobbyCategories
    {
        /// <summary>Added to a category's id to get the id of the same category with AI.</summary>
        public const int AiOffset = 5;

        static readonly string[] Base = { "mhk2", "mhk3", "mhke", "mhkt" };
        static readonly string[] WithTincan = { "mhk2", "mhk3", "mhke", "mhkt", "tincan" };
        static readonly string[] Classic = { "mhk2" };

        static readonly (RoomMode mode, string[] packs)[] Kinds =
        {
            (RoomMode.RaceSet, Base),
            (RoomMode.RaceSet, WithTincan),
            (RoomMode.BattleSet, Base),
            (RoomMode.BattleSet, WithTincan),
            (RoomMode.RaceSet, Classic),
        };

        /// <summary>All categories ordered by id.</summary>
        public static readonly IReadOnlyList<LobbyCategory> All = Build();

        static LobbyCategory[] Build()
        {
            var all = new LobbyCategory[Kinds.Length * 2];
            for (var i = 0; i < Kinds.Length; i++)
            {
                var (mode, packs) = Kinds[i];
                all[i] = new LobbyCategory(i + 1, mode, false, packs);
                all[i + AiOffset] = new LobbyCategory(i + 1 + AiOffset, mode, true, packs);
            }
            return all;
        }
    }
}
