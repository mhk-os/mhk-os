namespace MHK.Core
{
    /// <summary>Version of the race rules that all tracks and karts share.</summary>
    public static class RulesVersion
    {
        /// <summary>
        /// Raise it when a change to the physics or race rules alters lap times. Ghosts from other versions then stop
        /// counting as records. Changes to a single track or kart raise its own content version.
        /// </summary>
        public const int Current = 1;
    }
}
