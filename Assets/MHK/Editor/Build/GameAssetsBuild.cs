using System;
using System.IO;
using System.Linq;
using MHK.Assets;
using MHK.Editor.Modding;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace MHK.Editor.Build
{
    /// <summary>
    /// Adds the index of the game's own replaceable textures and sounds to a player build. Desktop builds with separate
    /// files also get the files themselves. This runs after the shipped mods are built.
    /// </summary>
    sealed class GameAssetsBuild : BuildPlayerProcessor
    {
        public const string IndexPath = "Assets/Resources/" + PackAssetIndex.GameResource + ".asset";
        /// <summary>The game's separate files are stored in the folder of the base content.</summary>
        public const string LooseModId = MHK.Modding.ModLoader.CorePackId;

        static BuildRestoreJournal journal;
        static PlaceholderImportScope placeholders;

        public override int callbackOrder => 20;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            Finish();
            var options = context.BuildPlayerOptions;
            if ((options.options & BuildOptions.BuildScriptsOnly) != 0) return;
            var loose = ShippedModsBuild.Loose && ModBundleBuilder.IsDesktop(options.target);
            var items = PackAssetPaths.Collect(PlayerRoots(), options.scenes, PackAssetPaths.Folders(ContentPackAssets.ShippedPacks()));
            if (loose)
            {
                var folder = Path.Combine(ShippedModsBuild.ModsFolder(options.locationPathName), LooseModId, ModBundleBuilder.LooseFolder);
                LooseAssetExport.Export(items, options.target, folder, false);
            }
            journal = new BuildRestoreJournal();
            try
            {
                if (loose) placeholders = new PlaceholderImportScope(items.Select(i => i.assetPath), options.target);
                PackAssetIndexBuild.Create(IndexPath, PackAssetPaths.GamePackId, loose, items, false, journal);
            }
            catch
            {
                Finish();
                throw;
            }
            Debug.Log($"[Build] Player assets: {items.Count} replaceable ({(loose ? "loose" : "packed")}), index {IndexPath}.");
        }

        /// <summary>
        /// Unity only calls this after a successful build. After a failed one, the next build or <see cref="CiBuild"/>
        /// cleans up.
        /// </summary>
        sealed class Cleanup : IPostprocessBuildWithContext
        {
            public int callbackOrder => 0;

            public void OnPostprocessBuild(BuildCallbackContext context)
            {
                if (context.IsPlayerBuild) Finish();
            }
        }

        /// <summary>Restores what the last build changed, even if it failed.</summary>
        public static void Finish()
        {
            placeholders?.Dispose();
            placeholders = null;
            journal?.Dispose();
            journal = null;
        }

        static string[] PlayerRoots() =>
            AssetDatabase.GetAllAssetPaths()
                .Where(p => p.Contains("/Resources/", StringComparison.Ordinal) && !p.Contains("/Editor/", StringComparison.Ordinal) &&
                            !AssetDatabase.IsValidFolder(p) && p != IndexPath)
                .Concat(PlayerSettings.GetPreloadedAssets().Where(a => a != null).Select(AssetDatabase.GetAssetPath))
                .Where(p => !string.IsNullOrEmpty(p)).Distinct().ToArray();
    }
}
