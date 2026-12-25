using System.IO;
using MHK.Core;
using MHK.Editor.Modding;
using MHK.Modding;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace MHK.Editor.Build
{
    /// <summary>
    /// Builds the base content as mods and adds them to a player build. Desktop players get a Mods folder next to the
    /// game, and Android players get the bundles inside the app.
    /// </summary>
    sealed class ShippedModsBuild : BuildPlayerProcessor
    {
        /// <summary>Command-line option with a folder of built mods that ship too.</summary>
        public const string ExtraModsOption = "-mhkExtraMods";

        /// <summary>Must be outside Library, because Unity does not build asset bundles into it.</summary>
        const string CacheRoot = "Builds/Cache/ShippedMods";

        /// <summary>
        /// Ships the textures and sounds of a desktop build as separate files. <see cref="CiBuild"/> sets it.
        /// </summary>
        public static bool Loose { get; set; }

        /// <summary>Null when no other mods ship.</summary>
        public static string ExtraMods { get; set; }

        public override int callbackOrder => 10;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var options = context.BuildPlayerOptions;
            if ((options.options & BuildOptions.BuildScriptsOnly) != 0) return;
            var packs = ContentPackAssets.ShippedPacks();
            if (packs.Count == 0) Debug.LogWarning($"[Build] No shipped mods under {ContentPackAssets.ShippedFolder}: the build has no base content.");
            var desktop = ModBundleBuilder.IsDesktop(options.target);
            var mods = desktop ? ModsFolder(options.locationPathName) : Path.Combine(CacheRoot, options.target.ToString());
            if (!desktop && Directory.Exists(mods)) Directory.Delete(mods, true);
            var commit = BuildStamp.Commit();
            if (packs.Count > 0 && ModBundleBuilder.Build(packs, options.target, mods, commit, commit, Loose && desktop) == null)
                throw new BuildFailedException("Building the shipped mods failed (see the errors above).");
            var extra = ExtraMods ?? CommandLine.Value(ExtraModsOption);
            if (!string.IsNullOrEmpty(extra)) CopyExtraMods(extra, mods, desktop);
            if (desktop) return;
            var stage = Flatten(mods);
            context.AddAdditionalPathToStreamingAssets(stage, DataPaths.ModsFolder);
            Debug.Log($"[Build] Shipped mods added to StreamingAssets/{DataPaths.ModsFolder}: {string.Join(", ", Directory.GetFiles(stage))}.");
        }

        public static string ModsFolder(string locationPathName) =>
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(locationPathName)), DataPaths.ModsFolder);

        static void CopyExtraMods(string from, string mods, bool desktop)
        {
            if (!Directory.Exists(from)) throw new BuildFailedException($"{ExtraModsOption}: folder '{from}' does not exist.");
            foreach (var source in Directory.GetDirectories(from))
            {
                var target = Path.Combine(mods, Path.GetFileName(source));
                if (Directory.Exists(target)) Directory.Delete(target, true);
                if (desktop) CopyFolder(source, target);
                else foreach (var file in Directory.GetFiles(source, "*" + ModLoader.ModFileExtension)) CopyFile(file, Path.Combine(target, Path.GetFileName(file)));
                Debug.Log($"[Build] Extra shipped mod '{Path.GetFileName(source)}' from {Path.GetFullPath(source)}.");
            }
        }

        static void CopyFolder(string from, string to)
        {
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                CopyFile(file, Path.Combine(to, Path.GetRelativePath(from, file)));
        }

        static void CopyFile(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to, true);
        }

        /// <summary>
        /// Copies all bundles into one folder, because the game does not look into subfolders inside an Android app.
        /// </summary>
        static string Flatten(string mods)
        {
            var stage = mods + "_ship";
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            Directory.CreateDirectory(stage);
            Directory.CreateDirectory(mods);
            foreach (var file in Directory.GetFiles(mods, "*" + ModLoader.ModFileExtension, SearchOption.AllDirectories))
                File.Copy(file, Path.Combine(stage, Path.GetFileName(file)), true);
            return stage;
        }
    }
}
