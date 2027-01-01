using System;
using System.Collections.Generic;
using MHK.Modding;

namespace MHK.Core
{
    /// <summary>Best lap and race of one track. Only races on the default variant with the usual laps count.</summary>
    [Serializable]
    public class TrackRecord
    {
        public string trackId;
        public float bestLap = -1;
        public float bestRace = -1;
        public string bestLapCharacter;
        public string bestRaceCharacter;
        public string bestLapKart;
        public string bestRaceKart;
    }

    /// <summary>Remembers the name of content, so that records can still show it after its mod is removed.</summary>
    [Serializable]
    public class KnownContent
    {
        public string id;
        public string name;
        /// <summary>Title of the game the content comes from.</summary>
        public string game;
    }

    /// <summary>The player's progress and records, saved as JSON. Field names are JSON keys, so never rename them.</summary>
    [Serializable]
    public class SaveData
    {
        public List<TrackRecord> records = new();
        public List<string> wonCups = new();
        public List<KnownContent> knownTracks = new();
        public List<KnownContent> knownCharacters = new();
        public List<KnownContent> knownKarts = new();

        /// <summary>Creates the record when it is missing.</summary>
        public TrackRecord GetRecord(string trackId)
        {
            var r = records.Find(x => x.trackId == trackId);
            if (r != null) return r;
            r = new TrackRecord { trackId = trackId };
            records.Add(r);
            return r;
        }

        /// <summary>Stores the names of all loaded content. Returns true when the save has to be written.</summary>
        public bool RememberContent(ContentRegistry content)
        {
            var changed = Remember(knownTracks, content.All<TrackDefinition>(), content);
            changed |= Remember(knownCharacters, content.All<CharacterDefinition>(), content);
            changed |= Remember(knownKarts, content.All<KartDefinition>(), content);
            return changed;
        }

        /// <summary>Null when the content was never loaded.</summary>
        public static KnownContent Find(List<KnownContent> list, string id) =>
            string.IsNullOrEmpty(id) ? null : list.Find(k => k.id == id);

        static bool Remember<T>(List<KnownContent> list, IReadOnlyList<T> defs, ContentRegistry content) where T : ContentDefinition
        {
            var changed = false;
            foreach (var def in defs)
            {
                var game = GameTitle(content, def.SourceGame);
                var known = Find(list, def.Id);
                if (known == null) list.Add(known = new KnownContent { id = def.Id });
                else if (known.name == def.DisplayName && known.game == game) continue;
                known.name = def.DisplayName;
                known.game = game;
                changed = true;
            }
            return changed;
        }

        static string GameTitle(ContentRegistry content, string sourceGame)
        {
            foreach (var p in content.Packs)
                if (string.Equals(p.packId, sourceGame, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(p.title))
                    return p.title;
            return sourceGame;
        }
    }
}
