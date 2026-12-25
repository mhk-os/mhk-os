using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>Shows an object as a dot on the minimap while it is enabled. Don't add it to karts, which have their own dots.</summary>
    [AddComponentMenu("MHK/Track/Minimap Blip")]
    public partial class MinimapBlip : MonoBehaviour
    {
        [Tooltip("Colour of the dot.")]
        public Color color = Color.white;
        [Tooltip("Size of the dot, where 1 is the size of a kart's dot.")]
        public float size = 1f;
        [Tooltip("Draws a ring with a faint fill.")]
        public bool ring;

        [AutoStaticsCleanup] static readonly List<MinimapBlip> all = new();
        /// <summary>All enabled blips.</summary>
        public static IReadOnlyList<MinimapBlip> All => all;

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);
    }
}
