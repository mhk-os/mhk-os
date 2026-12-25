using UnityEngine;

namespace MHK.Modding
{
    /// <summary>What kind of track it is.</summary>
    public enum TrackLayout
    {
        [Tooltip("A closed race track with a start and finish line.")]
        Circuit,
        [Tooltip("A battle arena. It can also host races if it offers a Track Option with Circuit turned on.")]
        Arena,
    }
}
