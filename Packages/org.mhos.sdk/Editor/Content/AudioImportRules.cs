using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Content
{
    /// <summary>
    /// Sets how sounds are loaded. Music streams, long sounds stay compressed in memory and short effects are unpacked
    /// when they load.
    /// </summary>
    public static class AudioImportRules
    {
        public enum Kind
        {
            Effect,
            Ambience,
            Music,
        }

        /// <summary>Length in seconds from which a clip that is not music counts as <see cref="Kind.Ambience"/>.</summary>
        public const float AmbienceMinSeconds = 5f;

        /// <summary>
        /// Sets the load type of every sound in the project. Clips that already stream count as music, and the length
        /// of the others decides.
        /// </summary>
        [MenuItem("MHK/Content/Apply Audio Import Rules")]
        static void ApplyAllMenu()
        {
            var changed = ApplyAll();
            Debug.Log($"[AudioImportRules] {changed} clips reimported");
        }

        /// <summary>
        /// Applies the rules to the folders, or to the whole project when none are given. Returns the number of
        /// reimported clips.
        /// </summary>
        public static int ApplyAll(params string[] folders) =>
            EditorAssets.FindPaths("t:AudioClip", folders)
                .Select(path => AssetImporter.GetAtPath(path) as AudioImporter)
                .Count(importer => importer != null && Apply(importer, KindOf(importer)));

        /// <summary>A streaming clip counts as music. The length decides for the others.</summary>
        public static Kind KindOf(AudioImporter importer)
        {
            if (importer.defaultSampleSettings.loadType == AudioClipLoadType.Streaming) return Kind.Music;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(importer.assetPath);
            return clip != null && clip.length >= AmbienceMinSeconds ? Kind.Ambience : Kind.Effect;
        }

        /// <summary>Returns true when the clip had to be reimported.</summary>
        public static bool Apply(AudioImporter importer, Kind kind)
        {
            var settings = importer.defaultSampleSettings;
            var loadType = kind switch
            {
                Kind.Music => AudioClipLoadType.Streaming,
                Kind.Ambience => AudioClipLoadType.CompressedInMemory,
                _ => AudioClipLoadType.DecompressOnLoad,
            };
            var preload = kind != Kind.Music;
            var background = kind == Kind.Music;
            if (settings.loadType == loadType && settings.preloadAudioData == preload && importer.loadInBackground == background) return false;
            settings.loadType = loadType;
            settings.preloadAudioData = preload;
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = background;
            importer.SaveAndReimport();
            return true;
        }
    }
}
