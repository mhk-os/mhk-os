using System;
using System.Collections.Generic;
using MHK.Powerups;
using MHK.Race;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    /// <summary>
    /// Gives item boxes and collapsing bridges the permanent ids that online races need. The ids stay the same when
    /// objects are moved or reordered.
    /// </summary>
    [BuildCallbackVersion(1)]
    public sealed class TrackObjectIds : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        /// <summary>
        /// Works on the build's temporary copy of the scene, which must never be saved. Unity also calls this in play
        /// mode, where the ids cannot be created.
        /// </summary>
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || string.IsNullOrEmpty(scene.path)) return;
            try { Assign(scene, false); }
            catch (InvalidOperationException e) { throw new BuildFailedException(e.Message); }
        }

        /// <summary>
        /// Gives every item box and collapsing bridge in the active scene a permanent id for online races and saves the
        /// scene. Save your own changes first.
        /// </summary>
        [MenuItem("MHK/Tracks/Bake Online IDs in Active Scene")]
        static void BakeActive()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.isDirty || string.IsNullOrEmpty(scene.path))
                throw new InvalidOperationException("Save the active scene before baking online IDs.");
            if (Bake(scene) && !EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException($"Could not save online IDs in {scene.path}.");
        }

        public static bool Bake(Scene scene) => Assign(scene, true);

        static bool Assign(Scene scene, bool persist)
        {
            var ids = new Dictionary<string, Component>(StringComparer.Ordinal);
            var missing = new List<Component>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var box in root.GetComponentsInChildren<ItemBox>(true)) Collect(box, box.gameplayId);
                foreach (var bridge in root.GetComponentsInChildren<CollapsingBridge>(true)) Collect(bridge, bridge.gameplayId);
            }
            if (missing.Count == 0) return false;
            var keys = new GlobalObjectId[missing.Count];
            GlobalObjectId.GetGlobalObjectIdsSlow(missing.ToArray(), keys);
            var generated = new string[missing.Count];
            for (var i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                if (key.identifierType != 2 || key.targetObjectId == 0)
                    throw new InvalidOperationException($"{scene.path}: save the scene before baking online IDs for {missing[i].name}.");
                generated[i] = $"{key.assetGUID}.{key.targetObjectId:x}.{key.targetPrefabId:x}";
                Collect(missing[i], generated[i]);
            }
            for (var i = 0; i < missing.Count; i++)
            {
                var component = missing[i];
                if (component is ItemBox box) box.gameplayId = generated[i];
                else ((CollapsingBridge)component).gameplayId = generated[i];
                if (!persist) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                EditorUtility.SetDirty(component);
            }
            if (persist) EditorSceneManager.MarkSceneDirty(scene);
            return true;

            void Collect(Component component, string id)
            {
                if (string.IsNullOrEmpty(id))
                {
                    missing.Add(component);
                    return;
                }
                if (!StableOrder.ValidId(id))
                    throw new InvalidOperationException($"{scene.path}: invalid online ID '{id}' on {component.name}.");
                if (ids.TryGetValue(id, out var other))
                    throw new InvalidOperationException($"{scene.path}: duplicate online ID '{id}' on {component.name} and {other.name}. Clear the ID on the copy and bake again.");
                ids.Add(id, component);
            }
        }
    }
}
