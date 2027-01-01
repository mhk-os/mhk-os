using System;
using System.Collections.Generic;
using MHK.Modding;

namespace MHK.Core
{
    /// <summary>Track options and laps of one race in a custom championship. Field names are JSON keys, so never rename them.</summary>
    [Serializable]
    public class CustomRaceSetup
    {
        /// <summary>Most laps any race can have.</summary>
        public const int MaxLaps = 100;

        /// <summary>Ids of the options the player fixed. Every other modifier gets a random option.</summary>
        public List<string> options = new();
        /// <summary>0 for the track's default laps.</summary>
        public int laps;

        public CustomRaceSetup Clone() => new() { options = new List<string>(options), laps = laps };

        /// <summary>Index of the fixed option, or -1 when it is random.</summary>
        public int PickOf(TrackModifierChoice modifier)
        {
            foreach (var id in options)
            {
                var index = modifier.IndexOf(id);
                if (index >= 0) return index;
            }
            return -1;
        }

        /// <summary>An index of -1 makes the modifier random.</summary>
        public void SetPick(TrackModifierChoice modifier, int index)
        {
            options.RemoveAll(id => modifier.IndexOf(id) >= 0);
            if (index >= 0 && index < modifier.Options.Count) options.Add(modifier.Options[index].Id);
        }

        /// <summary>Picks random options for everything the player didn't fix. Null when the track has no variants.</summary>
        public TrackVariant Roll(TrackDefinition track, System.Random rng)
        {
            var set = TrackVariants.Of(track);
            if (set == null) return null;
            var variant = set.Random(rng);
            for (var m = 0; m < set.Modifiers.Count; m++)
            {
                if (!set.Modifiers[m].IsChoice) continue;
                var pick = PickOf(set.Modifiers[m]);
                if (pick >= 0) variant = set.With(variant, m, pick);
            }
            return variant;
        }
    }
}
