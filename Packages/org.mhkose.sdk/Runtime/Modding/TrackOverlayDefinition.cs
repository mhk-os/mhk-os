using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Offers an option such as night or reverse on a track, with an extra scene if the option needs one. You can add
    /// overlays to tracks from other mods.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Content/Track Overlay", fileName = "TrackOverlay")]
    public class TrackOverlayDefinition : ContentDefinition
    {
        public const string AllTracks = "*";

        [Tooltip("Id of the track that gets the option. Use * to offer it on every track, without a scene.")]
        public string trackId;
        public bool IsGlobal => trackId == AllTracks;
        [Tooltip("Id of the Track Option to offer.")]
        public string optionId;
        [Tooltip("The track uses this option unless the player picks another one. If no overlay is the default, the first " +
                 "option of the modifier is.")]
        public bool isDefault;
        [Tooltip("Karts keep their headlights off, even if the option turns them on. Use it for tracks that are lit well enough.")]
        public bool noHeadlights;
        [Tooltip("Scene loaded on top of the track while the option is selected. It needs a root object named Overlay with " +
                 "a Track Overlay component. Leave it empty if the option only changes rules.")]
        public SceneReference scene = new();
        [Tooltip("Raise this when you change something in the overlay that affects lap times. Records with this option " +
                 "then start over.")]
        [Min(1)] public int contentVersion = 1;

#if UNITY_EDITOR
        /// <summary>
        /// Only syncs project assets. A definition loaded from a mod bundle has no scene asset, so syncing would clear its path.
        /// </summary>
        void OnValidate()
        {
            if (!string.IsNullOrEmpty(UnityEditor.AssetDatabase.GetAssetPath(this))) scene.Sync();
        }
#endif
    }
}
