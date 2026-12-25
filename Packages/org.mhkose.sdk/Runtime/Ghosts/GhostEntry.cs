namespace MHK.Ghosts
{
    /// <summary>Where a stored ghost came from.</summary>
    public enum GhostKind
    {
        /// <summary>The personal best for its track variant, lap count and engine class.</summary>
        Best,
        /// <summary>The latest finished run that was not a new best.</summary>
        LastRun,
        /// <summary>A best from another version, kept after a new run replaced it.</summary>
        Saved,
        Imported,
        /// <summary>Downloaded from the server. It can be found by id but is not listed with a track's ghosts.</summary>
        Online,
    }

    /// <summary>A ghost in a store, without its frames.</summary>
    public sealed class GhostEntry
    {
        public GhostHeader header;
        public GhostKind kind;
        public GhostCompatibility compatibility;
        /// <summary>Where the store keeps it. The local store uses the file path.</summary>
        public string location;

        public string Id => header.id;
        public bool IsCurrent => compatibility == GhostCompatibility.Current;
    }

    /// <summary>Result of <see cref="IGhostStore.SaveRun"/>.</summary>
    public sealed class GhostSaveResult
    {
        /// <summary>The stored run, null when it could not be read back.</summary>
        public GhostEntry entry;
        public bool newRecord;
        /// <summary>Finish time of the record before this run, negative when there was none.</summary>
        public float previousBest = -1f;
    }
}
