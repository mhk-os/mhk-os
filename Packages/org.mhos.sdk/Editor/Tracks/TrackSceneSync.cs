using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Modding;
using UnityEditor;

namespace MHK.Editor.Tracks
{
    /// <summary>
    /// Updates the scene paths of tracks and overlays when scenes are moved or renamed. It also keeps their scenes out
    /// of the build scene list, because they ship in the bundle of their mod.
    /// </summary>
    public class TrackSceneSync : AssetPostprocessor
    {
        /// <summary>
        /// Updates the stored scene paths of all tracks and overlays and removes their scenes from the build scene
        /// list. This also runs by itself when assets change.
        /// </summary>
        [MenuItem("MHK/Tracks/Sync Track Scenes")]
        public static void Sync()
        {
            var trackScenes = TrackScenePaths();
            var scenes = EditorBuildSettings.scenes
                .Where(s => !trackScenes.Contains(s.path) && AssetDatabase.LoadAssetAtPath<SceneAsset>(s.path) != null)
                .ToArray();
            if (!scenes.Select(s => s.path).SequenceEqual(EditorBuildSettings.scenes.Select(s => s.path)))
                EditorBuildSettings.scenes = scenes;
        }

        /// <summary>Updates the stored paths first, then returns them.</summary>
        public static HashSet<string> TrackScenePaths()
        {
            var paths = new HashSet<string>();
            foreach (var track in TrackScenes.AllTracks())
            {
                if (track.scene.Sync()) EditorUtility.SetDirty(track);
                if (track.scene.IsSet) paths.Add(track.scene.Path);
            }
            foreach (var overlay in EditorAssets.FindAll<TrackOverlayDefinition>())
            {
                if (overlay.scene.Sync()) EditorUtility.SetDirty(overlay);
                if (overlay.scene.IsSet) paths.Add(overlay.scene.Path);
            }
            return paths;
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!imported.Concat(deleted).Concat(moved).Any(Relevant)) return;
            EditorApplication.delayCall -= Sync;
            EditorApplication.delayCall += Sync;
        }

        static bool Relevant(string path)
        {
            if (path.EndsWith(".unity", StringComparison.Ordinal)) return true;
            var type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type == typeof(TrackDefinition) || type == typeof(TrackOverlayDefinition) || (type != null && typeof(ContentPack).IsAssignableFrom(type));
        }
    }
}
