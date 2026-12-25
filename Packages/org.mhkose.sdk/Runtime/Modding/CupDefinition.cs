using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>A championship made of several tracks that are raced one after another.</summary>
    [CreateAssetMenu(menuName = "MHK/Content/Cup", fileName = "Cup")]
    public class CupDefinition : ContentDefinition
    {
        [Tooltip("Tracks of the cup in race order.")]
        public List<TrackDefinition> tracks = new();
        [Tooltip("Track options for each race, in the same order as Tracks. Join several option ids with +, for example " +
                 "core.reverse+core.night. Leave an entry empty for the track's defaults.")]
        public List<string> variants = new();
        [Tooltip("Laps in every race of the cup. 0 uses the default of each track.")]
        public int lapsOverride;
        [Tooltip("Position in menus. Cups with lower numbers come first.")]
        public int order;

        /// <summary>The entry in <see cref="variants"/> for a race, or "" if there is none.</summary>
        public string VariantKeyAt(int index) => index >= 0 && index < variants.Count ? variants[index] ?? "" : "";

        /// <summary>
        /// The variant a race runs in. Falls back to the track's default if the key names an option that isn't loaded.
        /// Null if the track is missing.
        /// </summary>
        public TrackVariant VariantAt(int index)
        {
            var track = index >= 0 && index < tracks.Count ? tracks[index] : null;
            var set = track != null ? TrackVariants.Of(track) : null;
            return set?.ForMode(set.Resolve(VariantKeyAt(index)) ?? set.Default, false);
        }
    }
}
