using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using MHK.UI;
using Unity.Scripting.LifecycleManagement;

namespace MHK.Validation
{
    /// <summary>
    /// Finds stand-ins for characters and karts of online racers that are not installed here. The player gets a notice, and
    /// the server is told once per racer.
    /// </summary>
    public static partial class UnknownContentGuard
    {
        [AutoStaticsCleanup] static long raceId;
        [AutoStaticsCleanup] static readonly HashSet<(int slot, string id)> sent = new();
        [AutoStaticsCleanup] static readonly HashSet<string> unknownCharacters = new(), unknownKarts = new();

        /// <summary>
        /// Returns false when the character or kart is not installed and a stand-in is used. An empty kart ID is fine and gives
        /// the character's default kart.
        /// </summary>
        public static bool Resolve(int slot, string characterId, string kartId, out CharacterDefinition character, out KartDefinition kart)
        {
            var race = OnlineRace.Current;
            BeginRace(race != null ? race.RaceId : 0);
            var content = GameRoot.Instance.Content;
            var known = true;
            character = content.Get<CharacterDefinition>(characterId);
            if (character == null)
            {
                known = false;
                unknownCharacters.Add(characterId ?? "");
                Report(race, slot, ContentKind.Character, characterId);
                var all = content.All<CharacterDefinition>();
                character = all.Count > 0 ? all[0] : null;
            }
            kart = content.Get<KartDefinition>(kartId);
            if (kart == null)
            {
                if (!string.IsNullOrEmpty(kartId))
                {
                    known = false;
                    unknownKarts.Add(kartId);
                    Report(race, slot, ContentKind.Kart, kartId);
                }
                kart = content.ResolveKart(kartId, character);
            }
            return known;
        }

        /// <summary>Whether the racer is shown with a stand-in, which gets a question mark sign.</summary>
        public static bool IsPlaceholder(RacerSetup setup)
        {
            if (setup == null || (unknownCharacters.Count == 0 && unknownKarts.Count == 0)) return false;
            var content = GameRoot.Instance.Content;
            return (setup.characterId != null && unknownCharacters.Contains(setup.characterId) && content.Get<CharacterDefinition>(setup.characterId) == null)
                   || (setup.kartId != null && unknownKarts.Contains(setup.kartId) && content.Get<KartDefinition>(setup.kartId) == null);
        }

        static void BeginRace(long id)
        {
            if (id == raceId) return;
            raceId = id;
            sent.Clear();
            unknownCharacters.Clear();
            unknownKarts.Clear();
        }

        static void Report(OnlineRace race, int slot, ContentKind kind, string id)
        {
            id ??= "";
            if (!sent.Add((slot, id))) return;
            if (race == null) return;
            race.Notify(new UnknownContent { raceId = race.RaceId, slot = slot, kind = (int)kind, id = id });
            var name = NameOf(race, slot);
            OnlineNotices.Post(kind == ContentKind.Character
                ? $"{name} drives a character you don't have ({id}): shown as '?'"
                : $"{name} drives a kart you don't have ({id}): shown as '?'", NoticeKind.Info);
        }

        static string NameOf(OnlineRace race, int slot)
        {
            var grid = race.Setup != null ? race.Setup.grid : null;
            if (grid != null)
                foreach (var s in grid)
                    if (s.slot == slot && !string.IsNullOrEmpty(s.username)) return s.username;
            return $"Racer {slot + 1}";
        }
    }
}
