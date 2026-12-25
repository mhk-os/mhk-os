using System.Collections.Generic;
using System.Linq;
using MHK.Race;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    /// <summary>
    /// The object layout of track and overlay scenes. A track scene has a root called Shared with the children Track
    /// and Environment. An overlay scene has a root called Overlay with the same two children.
    /// </summary>
    public static class TrackSceneLayout
    {
        public const string SharedName = "Shared";
        public const string TrackName = "Track";
        public const string EnvironmentName = "Environment";
        public const string LightingName = "Lighting";

        const string MenuRoot = "MHK/Tracks/Scene Layout/";
        const string UndoLabel = "Track scene layout";

        /// <summary>
        /// Moves the objects of the open track scenes into the Shared layout with the groups Track and Environment.
        /// Nothing moves in the world, and the scenes stay unsaved.
        /// </summary>
        [MenuItem(MenuRoot + "Migrate Open Track Scenes")]
        static void MigrateOpen() =>
            TrackScenes.ForEachLoaded(scene => Migrate(scene) ? $"[Tracks] {scene.path}: moved into the Shared/Track/Environment layout." : null);

        /// <summary>
        /// Moves the objects of every track scene in the project into the Shared layout and saves the changed scenes.
        /// </summary>
        [MenuItem(MenuRoot + "Migrate All Track Scenes")]
        static void MigrateAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var changed = TrackScenes.RunSingle(TrackScenes.AllPaths(), "Migrate track scene layout", scene => Migrate(scene), SceneSave.IfDirty).Count(c => c);
            Debug.Log($"[Tracks] Track scene layout: {changed} scenes migrated, the others already had it.");
        }

        /// <summary>
        /// Moves the objects into the layout without changing their place in the world. Supports undo and leaves the
        /// scene unsaved. Returns false when nothing changed or the scene has no track.
        /// </summary>
        public static bool Migrate(Scene scene)
        {
            var runtime = TrackScenes.FindRuntime(scene);
            if (runtime == null)
            {
                Debug.LogWarning($"[Tracks] {scene.path}: no TrackRuntime, the scene layout is left as it is.");
                return false;
            }
            var changed = false;
            var shared = FindShared(scene);
            if (shared == null)
            {
                shared = CreateRoot(scene, SharedName);
                changed = true;
            }
            var environment = shared.Find(EnvironmentName);
            if (environment == null)
            {
                environment = CreateChild(shared, EnvironmentName);
                changed = true;
            }
            var track = runtime.transform;
            if (track.parent != shared)
            {
                Undo.SetTransformParent(track, shared, UndoLabel);
                changed = true;
            }
            if (track.name != TrackName)
            {
                Undo.RecordObject(track.gameObject, UndoLabel);
                track.name = TrackName;
                changed = true;
            }
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.transform == shared) continue;
                Undo.SetTransformParent(root.transform, environment, UndoLabel);
                changed = true;
            }
            changed |= SetSiblingIndex(track, 0);
            changed |= SetSiblingIndex(environment, 1);
            if (changed) EditorSceneManager.MarkSceneDirty(scene);
            return changed;
        }

        /// <summary>Null when the scene does not use the layout.</summary>
        public static Transform FindShared(Scene scene) =>
            scene.GetRootGameObjects().Where(g => g.name == SharedName && !g.TryGetComponent<TrackRuntime>(out _))
                .Select(g => g.transform).FirstOrDefault();

        /// <summary>Null when the scene does not use the layout.</summary>
        public static Transform FindEnvironment(Scene scene)
        {
            var shared = FindShared(scene);
            return shared != null ? shared.Find(EnvironmentName) : null;
        }

        /// <summary>Null when the scene has no lighting object.</summary>
        public static Transform FindLighting(Scene scene)
        {
            var environment = FindEnvironment(scene);
            return environment != null ? environment.Find(LightingName) : null;
        }

        /// <summary>
        /// The track and all environment objects, or the root objects of a scene that does not use the layout.
        /// </summary>
        public static List<GameObject> ContentObjects(Scene scene)
        {
            var result = new List<GameObject>();
            var shared = FindShared(scene);
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.transform != shared)
                {
                    result.Add(root);
                    continue;
                }
                foreach (Transform child in shared)
                {
                    if (child.name != EnvironmentName)
                    {
                        result.Add(child.gameObject);
                        continue;
                    }
                    foreach (Transform item in child) result.Add(item.gameObject);
                }
            }
            return result;
        }

        /// <summary>Null when the scene has no overlay.</summary>
        public static TrackOverlay FindOverlay(Scene scene) =>
            scene.GetRootGameObjects().Select(g => g.GetComponent<TrackOverlay>()).FirstOrDefault(o => o != null);

        /// <summary>Creates the missing parts of the overlay layout with undo support.</summary>
        public static TrackOverlay EnsureOverlayLayout(Scene scene)
        {
            var overlay = FindOverlay(scene);
            if (overlay == null)
            {
                var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == TrackOverlay.RootName)?.transform
                           ?? CreateRoot(scene, TrackOverlay.RootName);
                overlay = Undo.AddComponent<TrackOverlay>(root.gameObject);
            }
            if (overlay.transform.Find(EnvironmentName) == null) CreateChild(overlay.transform, EnvironmentName);
            if (overlay.transform.Find(TrackName) == null) CreateChild(overlay.transform, TrackName);
            SetSiblingIndex(overlay.transform.Find(EnvironmentName), 0);
            SetSiblingIndex(overlay.transform.Find(TrackName), 1);
            return overlay;
        }

        static Transform CreateRoot(Scene scene, string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            Undo.RegisterCreatedObjectUndo(go, UndoLabel);
            return go.transform;
        }

        static Transform CreateChild(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(t.gameObject, UndoLabel);
            return t;
        }

        static bool SetSiblingIndex(Transform t, int index)
        {
            if (t.GetSiblingIndex() == index) return false;
            Undo.SetSiblingIndex(t, index, UndoLabel);
            return true;
        }
    }
}
