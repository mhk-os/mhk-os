using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Where something is attached to the kart. The sides are those of the kart's box collider.</summary>
    public enum HeldMount
    {
        [Tooltip("On top of the kart.")] Top,
        [Tooltip("At the front of the kart.")] Front,
        [Tooltip("At the back of the kart.")] Back,
        [Tooltip("At the kart's origin. Only the prefab's position moves it.")] Origin,
    }
}
