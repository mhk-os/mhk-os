using System.Collections.Generic;
using MHK.Powerups;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;

namespace MHK.AI
{
    /// <summary>Finds the item boxes a computer driver can reach in a battle.</summary>
    internal static partial class AIBattleBoxes
    {
        const float GroundAbove = 0.5f, GroundBelow = 3f;

        [AutoStaticsCleanup] static readonly Dictionary<ItemBox, bool> reachable = new();
        [AutoStaticsCleanup] static TrackRuntime cacheTrack;

        /// <summary>False for a box without ground under it.</summary>
        public static bool Reachable(ItemBox box)
        {
            if (cacheTrack != TrackRuntime.Current)
            {
                reachable.Clear();
                cacheTrack = TrackRuntime.Current;
            }
            if (reachable.TryGetValue(box, out var r)) return r;
            var track = TrackRuntime.Current;
            r = track == null || GroundProbe.Down(box.transform.position, GroundAbove, GroundBelow, track.ObstacleMask, out _);
            reachable[box] = r;
            return r;
        }
    }
}
