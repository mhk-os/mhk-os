using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// A setting that tracks can vary, such as the time of day. Add a Track Option for each choice and a Track Overlay for
    /// each track that offers it.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Content/Track Modifier", fileName = "TrackModifier")]
    public class TrackModifierDefinition : ContentDefinition
    {
        [Tooltip("Position in menus, lowest first. Overlay scenes are applied in the same order.")]
        public int order;
    }
}
