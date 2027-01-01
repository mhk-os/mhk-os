using System;
using MHK.Core;
using MHK.Modding;

namespace MHK.Ghosts
{
    /// <summary>Whether a ghost was driven with the same rules and content versions that this game has now.</summary>
    public enum GhostCompatibility
    {
        /// <summary>All versions match, so the ghost counts as a record.</summary>
        Current,
        /// <summary>At least one version differs. The ghost can be raced but does not count as a record.</summary>
        OtherVersion,
        /// <summary>The track, track variant or kart is not installed, or the lap count is invalid.</summary>
        OtherContent,
    }

    /// <summary>Decides <see cref="GhostCompatibility"/>.</summary>
    public static class GhostCompatibilityRules
    {
        public static GhostCompatibility Evaluate(GhostHeader h)
        {
            var content = GameRoot.Instance.Content;
            var track = content.Get<TrackDefinition>(h.trackId);
            var kart = content.Get<KartDefinition>(h.kartId);
            var variant = track != null ? TrackVariants.Resolve(track, h.variant) : null;
            if (variant == null || kart == null || h.laps < 1) return GhostCompatibility.OtherContent;
            return h.rulesVersion == RulesVersion.Current && h.trackVersion == variant.ContentVersion && h.kartVersion == kart.contentVersion
                ? GhostCompatibility.Current
                : GhostCompatibility.OtherVersion;
        }

        public static bool Matches(GhostHeader h, string variantKey, int laps) =>
            string.Equals(h.variant ?? "", variantKey ?? "", StringComparison.Ordinal) && h.laps == laps;
    }
}
