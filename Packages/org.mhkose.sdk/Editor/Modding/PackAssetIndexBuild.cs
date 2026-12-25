using System.Collections.Generic;
using MHK.Assets;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding
{
    /// <summary>Creates the temporary asset index of a build. It is deleted after the build.</summary>
    public static class PackAssetIndexBuild
    {
        public const string TempFolder = "Assets/MHKBuildIndex";

        /// <summary>
        /// Assets that only scenes use are stored by name in a bundle, so loading the pack does not load the textures
        /// of every track.
        /// </summary>
        public static PackAssetIndex Create(string assetPath, string packId, bool loose, IReadOnlyList<PackAssetPaths.Item> items,
                                            bool bundle, BuildRestoreJournal journal)
        {
            var folder = AssetPaths.DirectoryOf(assetPath);
            if (!AssetDatabase.IsValidFolder(folder))
            {
                journal.Save(folder);
                AssetPaths.EnsureFolder(folder);
            }
            journal.Save(assetPath);
            journal.Save(assetPath + ".meta");
            var index = ScriptableObject.CreateInstance<PackAssetIndex>();
            index.packId = packId;
            index.loose = loose;
            foreach (var item in items)
            {
                var named = bundle && item.scenes.Length > 0;
                index.entries.Add(new PackAssetIndex.Entry
                {
                    asset = named ? null : AssetDatabase.LoadMainAssetAtPath(item.assetPath),
                    path = item.path,
                    scenes = item.scenes,
                    bundleAsset = named ? item.assetPath : "",
                });
            }
            AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(index, assetPath);
            return index;
        }
    }
}
