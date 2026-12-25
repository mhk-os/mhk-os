using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Modding
{
    public static partial class ModLoader
    {
        const string AssetsFolder = "Assets";
        const string ZipExtension = ".zip";

        [AutoStaticsCleanup] static readonly Dictionary<ContentPack, string> folderOf = new();
        [AutoStaticsCleanup] static readonly Dictionary<ContentPack, AssetBundle> bundleOf = new();

        /// <summary>
        /// Command-line option for extra mod folders, which are searched first. Join several with the system's path separator.
        /// </summary>
        public const string ModsOption = "-mods";

        /// <summary>Folder where players put their mods, as folders, zips or single <c>.mhkmod</c> files.</summary>
        public static string UserFolder => DataPaths.Mods;

        /// <summary>
        /// Folder of the mods that ship with the game. It is inside StreamingAssets on Android and in the editor, and next to
        /// the game elsewhere.
        /// </summary>
        public static string ShippedFolder
        {
            get
            {
#if UNITY_EDITOR || UNITY_ANDROID
                return Path.Combine(Application.streamingAssetsPath, DataPaths.ModsFolder);
#else
                return Path.Combine(DataPaths.InstallRoot, DataPaths.ModsFolder);
#endif
            }
        }

        /// <summary>Where mod zips are extracted.</summary>
        public static string CacheFolder => Path.Combine(DataPaths.Root, "Cache", DataPaths.ModsFolder);

        /// <summary>
        /// The folder a mod was loaded from, inside <see cref="CacheFolder"/> for a zip. Null for disabled mods and for packs
        /// that don't come from a bundle.
        /// </summary>
        public static string FolderOf(ContentPack root) => root != null && folderOf.TryGetValue(root, out var f) ? f : null;

        /// <summary>The bundle a mod was loaded from. Null for disabled mods and for packs that don't come from a bundle.</summary>
        public static AssetBundle BundleOf(ContentPack root) => root != null && bundleOf.TryGetValue(root, out var b) ? b : null;

        static IEnumerable<string> SearchFolders
        {
            get
            {
                var option = CommandLine.Value(ModsOption);
                if (!string.IsNullOrEmpty(option))
                    foreach (var folder in option.Split(Path.PathSeparator))
                        if (folder.Length > 0) yield return PlatformFolder(folder);
                var editorFolders = EditorModFolders?.Invoke();
                if (editorFolders != null)
                    foreach (var folder in editorFolders) yield return PlatformFolder(folder);
                yield return UserFolder;
                yield return ShippedFolder;
            }
        }

        /// <summary>The subfolder for this platform if there is one, as in the output of a mod build.</summary>
        static string PlatformFolder(string folder)
        {
            var platform = Path.Combine(folder, ModSdk.CurrentBuildTarget);
            return Directory.Exists(platform) ? platform : folder;
        }

        static List<string> AllModFiles()
        {
            var files = new List<string>();
            var extracted = new List<string>();
            foreach (var folder in SearchFolders) files.AddRange(ModFiles(folder, extracted));
            ZipCache.Prune(CacheFolder, extracted);
            return files;
        }

        static IEnumerable<string> ModFiles(string folder, List<string> extracted)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (folder == ShippedFolder) return ApkModFiles(folder);
#endif
            try
            {
                if (!Directory.Exists(folder)) return Array.Empty<string>();
                var files = new List<string>();
                CollectBundles(folder, files);
                foreach (var zip in Directory.GetFiles(folder, "*" + ZipExtension).OrderBy(f => f, StringComparer.Ordinal))
                {
                    var dir = Path.GetFileName(zip).StartsWith("._", StringComparison.Ordinal) ? null : ZipCache.Extract(zip, CacheFolder);
                    if (dir == null) continue;
                    extracted.Add(dir);
                    CollectBundles(dir, files);
                }
                files.Sort(StringComparer.Ordinal);
                return files;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Mods] Cannot scan '{folder}': {e.Message}");
                return Array.Empty<string>();
            }
        }

        /// <summary>Skips hidden folders, because mods that are still being installed are kept in them.</summary>
        static void CollectBundles(string folder, List<string> files)
        {
            foreach (var f in Directory.GetFiles(folder, "*" + ModFileExtension))
                if (!Path.GetFileName(f).StartsWith("._", StringComparison.Ordinal)) files.Add(f);
            foreach (var sub in Directory.GetDirectories(folder))
            {
                var name = Path.GetFileName(sub);
                if (!string.Equals(name, AssetsFolder, StringComparison.OrdinalIgnoreCase) && name != "__MACOSX" &&
                    !name.StartsWith(".", StringComparison.Ordinal)) CollectBundles(sub, files);
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static IEnumerable<string> ApkModFiles(string folder)
        {
            try
            {
                using var assets = UnityEngine.Android.AndroidApplication.currentContext.Call<AndroidJavaObject>("getAssets");
                var files = new List<string>();
                ApkList(assets, DataPaths.ModsFolder, folder, files);
                foreach (var sub in assets.Call<string[]>("list", DataPaths.ModsFolder) ?? Array.Empty<string>())
                    if (!sub.EndsWith(ModFileExtension, StringComparison.OrdinalIgnoreCase))
                        ApkList(assets, DataPaths.ModsFolder + "/" + sub, folder + "/" + sub, files);
                files.Sort(StringComparer.Ordinal);
                return files;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Mods] Cannot list '{folder}': {e.Message}");
                return Array.Empty<string>();
            }
        }

        static void ApkList(AndroidJavaObject assets, string assetFolder, string folder, List<string> files)
        {
            foreach (var n in assets.Call<string[]>("list", assetFolder) ?? Array.Empty<string>())
                if (n.EndsWith(ModFileExtension, StringComparison.OrdinalIgnoreCase)) files.Add(folder + "/" + n);
        }
#endif
    }
}
