using System.Collections.Generic;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;

namespace MHK.Ghosts
{
    /// <summary>Stores time trial ghosts. The game uses the one in <see cref="GhostStores.Current"/>.</summary>
    public interface IGhostStore
    {
        /// <summary>Ghosts of every variant, lap count and engine class of a track.</summary>
        IReadOnlyList<GhostEntry> List(string trackId);
        /// <summary>The personal best, null if there is none. It can be from another version.</summary>
        GhostEntry Best(string trackId, string variant, int laps, Difficulty engineClass);
        /// <summary>Finds a stored or downloaded ghost, null if there is none. A personal best wins when several share the id.</summary>
        GhostEntry Find(string id);
        /// <summary>Reads the full ghost, null when it can't be read. Races call this on worker threads.</summary>
        GhostData Load(GhostEntry entry);
        /// <summary>Stores a finished run as the personal best if it is one, otherwise as the last run.</summary>
        GhostSaveResult SaveRun(GhostData run);
        void Delete(GhostEntry entry);
        /// <summary>Copies the ghost to the export location and returns its path.</summary>
        string Export(GhostEntry entry);
        /// <summary>Moves the ghosts from the import location into the store.</summary>
        (int imported, int failed) ImportPending();
    }

    /// <summary>Holds the ghost store the game uses.</summary>
    public static partial class GhostStores
    {
        [AutoStaticsCleanup] static IGhostStore current;

        public static IGhostStore Current
        {
            get => current ??= new LocalGhostStore(DataPaths.Ghosts);
            set => current = value;
        }
    }
}
