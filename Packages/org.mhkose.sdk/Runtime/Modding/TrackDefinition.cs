using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>A track with its scene, laps and music. Add a Track Overlay for each option it offers, such as reverse or night.</summary>
    [CreateAssetMenu(menuName = "MHK/Content/Track", fileName = "Track")]
    public class TrackDefinition : ContentDefinition
    {
        [Tooltip("Scene of the track. It needs one Track Runtime with the racing line and the start grid.")]
        public SceneReference scene = new();
        [Tooltip("Whether the track is a race circuit or a battle arena.")]
        public TrackLayout layout = TrackLayout.Circuit;
        [Tooltip("Number of laps when the player doesn't choose one.")]
        [Min(1)] public int defaultLaps = 3;
        [Tooltip("Music played during the race.")]
        public AudioClip music;
        [Tooltip("Volume of the Music.")]
        [Range(0, 1)] public float musicVolume = 0.7f;
        [Tooltip("Picture of the track in menus and on the loading screen. Leave it empty to use the icon.")]
        public Texture2D previewImage;
        [Tooltip("Raise this when you change something that affects lap times, such as the road or the racing line. Older " +
                 "records on the track then stop counting.")]
        [Min(1)] public int contentVersion = 1;
        [Tooltip("Gravity on this track in m/s². 0 uses the game's default.")]
        public float gravity;
        [Tooltip("How gravity acts on karts on slopes.")]
        public TrackPhysicsSettings physics = new();

        /// <summary>The preview image, or the icon if there is none.</summary>
        public Texture2D Picture => previewImage != null ? previewImage : Icon;

        /// <summary>True for circuits and for arenas with an option that turns them into a circuit.</summary>
        public bool HostsRaces => layout == TrackLayout.Circuit || (TrackVariants.Of(this)?.OffersCircuit ?? false);

        public bool HostsBattles => layout == TrackLayout.Arena;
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
