using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Editor.Modding.Import;
using MHK.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    /// <summary>Finds, creates and deletes the overlay definitions of a track and their scenes.</summary>
    public static class TrackOverlayAssets
    {
        public const string VariantsFolder = "Variants";

        /// <summary>The option id without its pack prefix.</summary>
        public static string ShortName(string optionId) => ExportJson.ShortName(optionId);

        public static string Id(TrackDefinition track, string optionId) => track.Id + "." + ShortName(optionId);

        /// <summary>Folder of the track's scene, or of its definition when it has no scene.</summary>
        public static string TrackFolder(TrackDefinition track) =>
            track.scene.IsSet ? AssetPaths.DirectoryOf(track.scene.Path) : AssetPaths.DirectoryOf(track);

        public static string DefinitionPath(string trackFolder, string id) => $"{trackFolder}/{VariantsFolder}/{AssetPaths.SafeFileName(id)}.asset";

        /// <summary>Path of an overlay scene next to the track scene.</summary>
        public static string ScenePath(string trackScenePath, string optionId) =>
            $"{AssetPaths.DirectoryOf(trackScenePath)}/{Path.GetFileNameWithoutExtension(trackScenePath)}.{AssetPaths.SafeFileName(ShortName(optionId))}.unity";

        public static List<TrackOverlayDefinition> ForTrack(TrackDefinition track) =>
            EditorAssets.FindAll<TrackOverlayDefinition>().Where(o => string.Equals(o.trackId, track.Id, StringComparison.OrdinalIgnoreCase)).ToList();

        public static List<TrackOptionDefinition> AllOptions()
        {
            var orders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in EditorAssets.FindAll<TrackModifierDefinition>()) orders.TryAdd(m.Id, m.order);
            return EditorAssets.FindAll<TrackOptionDefinition>().GroupBy(o => o.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .OrderBy(o => o.modifierId != null && orders.TryGetValue(o.modifierId, out var order) ? order : int.MaxValue)
                .ThenBy(o => o.modifierId, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.order).ToList();
        }

        /// <summary>Null when the project has no such modifier.</summary>
        public static TrackModifierDefinition Modifier(string modifierId) =>
            EditorAssets.FindAll<TrackModifierDefinition>().FirstOrDefault(m => string.Equals(m.Id, modifierId, StringComparison.OrdinalIgnoreCase));

        /// <summary>Null when the project has no such option.</summary>
        public static TrackOptionDefinition Option(string optionId) =>
            EditorAssets.FindAll<TrackOptionDefinition>().FirstOrDefault(o => string.Equals(o.Id, optionId, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Updates the overlay that the pack already has for this option or creates one in the track's folder, and adds
        /// it to the pack.
        /// </summary>
        public static TrackOverlayDefinition CreateOrUpdate(TrackDefinition track, TrackOptionDefinition option, bool isDefault, string trackFolder, ContentPack pack)
        {
            var id = Id(track, option.Id);
            var scope = (pack != null ? AssetPaths.DirectoryOf(pack) : trackFolder) + "/";
            var def = ForTrack(track).FirstOrDefault(o => string.Equals(o.optionId, option.Id, StringComparison.OrdinalIgnoreCase)
                                                        && AssetDatabase.GetAssetPath(o).StartsWith(scope, StringComparison.Ordinal))
                      ?? AssetPaths.LoadOrCreate<TrackOverlayDefinition>(DefinitionPath(trackFolder, id));
            ImportAssets.SetIdentity(def, string.IsNullOrEmpty(def.trackId) ? id : def.Id, $"{track.DisplayName}: {option.DisplayName}", track.SourceGame);
            def.trackId = track.Id;
            def.optionId = option.Id;
            def.isDefault = isDefault;
            EditorUtility.SetDirty(def);
            if (pack != null) ImportAssets.AddToPack(pack, def);
            return def;
        }

        /// <summary>
        /// Opens the overlay scene next to the track scene and creates it when it is missing. A new scene copies the
        /// track's light, fog and skybox for editing, but races never use an overlay scene's own lighting settings.
        /// </summary>
        public static Scene OpenOrCreateScene(TrackOverlayDefinition def, Scene trackScene)
        {
            var defaultPath = ScenePath(trackScene.path, def.optionId);
            var defFolder = AssetPaths.DirectoryOf(def);
            var path = def.scene.IsSet ? def.scene.Path
                : defFolder.StartsWith(AssetPaths.DirectoryOf(trackScene.path) + "/", StringComparison.Ordinal) ? defaultPath
                : $"{defFolder}/{Path.GetFileName(defaultPath)}";
            var scene = SceneManager.GetSceneByPath(path);
            if (!scene.isLoaded)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                else scene = CreateScene(path, trackScene);
            }
            TrackSceneLayout.EnsureOverlayLayout(scene);
            if (!def.scene.IsSet || def.scene.Path != path)
            {
                TrackScenes.AssignScene(def, "scene", path);
                EditorUtility.SetDirty(def);
            }
            return scene;
        }

        /// <summary>
        /// Clears the overlay's scene and deletes the scene file if it is inside the given folder. Returns the deleted
        /// paths.
        /// </summary>
        public static List<string> RemoveScene(TrackOverlayDefinition def, string trackScenePath, string scope)
        {
            var paths = new List<string> { ScenePath(trackScenePath, def.optionId) };
            if (def.scene.IsSet)
            {
                paths.Add(def.scene.Path);
                TrackScenes.AssignScene(def, "scene", "");
                EditorUtility.SetDirty(def);
            }
            var deleted = new List<string>();
            foreach (var path in paths.Distinct())
                if (DeleteScene(path, scope)) deleted.Add(path);
            return deleted;
        }

        /// <summary>
        /// Closes the scene and deletes it if it is inside the given folder. Returns whether it was deleted.
        /// </summary>
        public static bool DeleteScene(string path, string scope)
        {
            if (!path.StartsWith(scope + "/", StringComparison.Ordinal) || AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) return false;
            var loaded = SceneManager.GetSceneByPath(path);
            if (loaded.isLoaded) EditorSceneManager.CloseScene(loaded, true);
            return AssetDatabase.DeleteAsset(path);
        }

        /// <summary>
        /// Deletes the overlay with its scenes and removes it from the pack. Scenes outside the pack's folder are kept.
        /// </summary>
        public static void Delete(TrackOverlayDefinition def, ContentPack pack, string trackScenePath)
        {
            RemoveScene(def, trackScenePath, AssetPaths.DirectoryOf(pack));
            if (pack.content.Remove(def)) EditorUtility.SetDirty(pack);
            AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(def));
        }

        static Scene CreateScene(string path, Scene trackScene)
        {
            var look = SceneLook.Of(trackScene);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            look.ApplyTo(scene);
            TrackSceneLayout.EnsureOverlayLayout(scene);
            AssetPaths.EnsureFolder(AssetPaths.DirectoryOf(path));
            if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException("cannot save " + path);
            return scene;
        }
    }
}
