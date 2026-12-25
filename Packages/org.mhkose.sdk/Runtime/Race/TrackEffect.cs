using MHK.Core;
using MHK.Modding;

namespace MHK.Race
{
    /// <summary>Looks up the status effects named by track components.</summary>
    static class TrackEffect
    {
        /// <summary>Returns null when the ID is empty or unknown, or when no game is running.</summary>
        public static StatusEffectDefinition Resolve(string effectId) =>
            string.IsNullOrEmpty(effectId) || GameRoot.Instance == null ? null : GameRoot.Instance.Content.Get<StatusEffectDefinition>(effectId);
    }
}
