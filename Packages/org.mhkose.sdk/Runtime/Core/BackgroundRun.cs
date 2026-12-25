using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>
    /// Keeps the game running without focus while any feature needs it. Set Application.runInBackground through this
    /// class, so that features don't undo each other's setting.
    /// </summary>
    public static partial class BackgroundRun
    {
        [AutoStaticsCleanup] static readonly HashSet<object> holders = new();
        [AutoStaticsCleanup] static bool before;

        /// <summary>Can be called every frame. The original setting returns when the last holder lets go.</summary>
        public static void Keep(object holder, bool keep)
        {
            if (keep)
            {
                if (!holders.Add(holder) || holders.Count > 1) return;
                before = Application.runInBackground;
                Application.runInBackground = true;
            }
            else if (holders.Remove(holder) && holders.Count == 0)
                Application.runInBackground = before;
        }
    }
}
