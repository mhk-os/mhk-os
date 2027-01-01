using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Modding;
using MHK.Race;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    public enum SceneSave
    {
        Never,
        IfDirty,
        /// <summary>Leaves scenes alone that were already open, because they may hold unsaved changes of the user.</summary>
        IfDirtyAndOpenedHere,
        Always,
    }

    /// <summary>Finds track scenes and runs editor tools on them.</summary>
    public static class TrackScenes
    {
        public static IEnumerable<TrackDefinition> AllTracks() => EditorAssets.FindAll<TrackDefinition>();

        public static List<string> AllPaths() =>
            AllTracks().Where(t => t.scene.IsSet).Select(t => t.scene.Path).Distinct().OrderBy(p => p).ToList();

        /// <summary>Null when the scene has no track.</summary>
        public static TrackRuntime FindRuntime(Scene scene) => TrackSceneLoader.Find(scene);

        /// <summary>Loaded scenes that contain a track.</summary>
        public static IEnumerable<Scene> Loaded()
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && FindRuntime(scene) != null) yield return scene;
            }
        }

        /// <summary>Marks each scene as changed and logs the result unless it is null. The scenes stay unsaved.</summary>
        public static List<T> ForEachLoaded<T>(Func<Scene, T> action)
        {
            var results = new List<T>();
            foreach (var scene in Loaded().ToList())
            {
                var result = action(scene);
                if (result == null) continue;
                EditorSceneManager.MarkSceneDirty(scene);
                Debug.Log(result);
                results.Add(result);
            }
            AssetDatabase.SaveAssets();
            return results;
        }

        /// <summary>Opens the scene next to the others if it is not loaded and closes it again afterwards.</summary>
        public static T WithAdditive<T>(string path, Func<Scene, T> action, SceneSave save)
        {
            var scene = SceneManager.GetSceneByPath(path);
            var openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var result = action(scene);
                if (ShouldSave(scene, save, openedHere)) EditorSceneManager.SaveScene(scene);
                return result;
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// Opens each scene alone and restores the open scenes from disk at the end. Unsaved changes are lost, so ask
        /// the user to save first. After a cancel, only the results so far are returned.
        /// </summary>
        public static List<T> RunSingle<T>(IList<string> paths, string title, Func<Scene, T> action, SceneSave save = SceneSave.Never)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var results = new List<T>();
            try
            {
                using var progress = new EditorProgressScope(title);
                for (var i = 0; i < paths.Count; i++)
                {
                    if (progress.Step(i, paths.Count, paths[i])) break;
                    var scene = EditorSceneManager.OpenScene(paths[i], OpenSceneMode.Single);
                    results.Add(action(scene));
                    if (ShouldSave(scene, save, true)) EditorSceneManager.SaveScene(scene);
                }
            }
            finally
            {
                if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            return results;
        }

        public static void WithActive(Scene scene, Action action)
        {
            var active = SceneManager.GetActiveScene();
            if (active != scene) SceneManager.SetActiveScene(scene);
            try
            {
                action();
            }
            finally
            {
                if (active != scene && active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
            }
        }

        /// <summary>Sets a scene field without undo. An empty path clears it.</summary>
        public static void AssignScene(UnityEngine.Object owner, string field, string scenePath)
        {
            var so = new SerializedObject(owner);
            var scene = so.FindProperty(field);
            scene.FindPropertyRelative("asset").objectReferenceValue =
                string.IsNullOrEmpty(scenePath) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
            scene.FindPropertyRelative("path").stringValue = scenePath ?? "";
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static bool ShouldSave(Scene scene, SceneSave save, bool openedHere) => save switch
        {
            SceneSave.Always => true,
            SceneSave.IfDirty => scene.isDirty,
            SceneSave.IfDirtyAndOpenedHere => openedHere && scene.isDirty,
            _ => false,
        };
    }
}
