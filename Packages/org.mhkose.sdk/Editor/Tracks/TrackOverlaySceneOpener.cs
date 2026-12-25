using System.Linq;
using MHK.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    /// <summary>
    /// Starts editing in the Track Variants window when an overlay scene is opened on its own, so the track is visible
    /// behind it.
    /// </summary>
    [InitializeOnLoad]
    internal static class TrackOverlaySceneOpener
    {
        static TrackOverlaySceneOpener() => EditorSceneManager.sceneOpened += OnSceneOpened;

        static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (mode != OpenSceneMode.Single || TrackVariantsWindow.Switching || Application.isBatchMode ||
                EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            var path = scene.path;
            if (string.IsNullOrEmpty(path)) return;
            var overlay = EditorAssets.FindAll<TrackOverlayDefinition>().FirstOrDefault(d => d.scene.IsSet && d.scene.Path == path);
            if (overlay == null) return;
            EditorApplication.delayCall += () =>
            {
                if (SceneManager.sceneCount != 1 || SceneManager.GetSceneAt(0).path != path) return;
                TrackVariantsWindow.EditOverlay(overlay);
            };
        }
    }
}
