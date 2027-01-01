using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Builds mods from the command line for the active platform, with <c>-executeMethod
    /// MHK.Editor.Modding.ModBuildCli.Build -mhkPacks &lt;pack asset paths&gt; -mhkOut &lt;folder&gt;</c>. In batch
    /// mode it exits with a non-zero code on failure.
    /// </summary>
    public static class ModBuildCli
    {
        public const string PacksOption = "-mhkPacks";
        public const string OutOption = "-mhkOut";
        /// <summary>
        /// Command-line option. "false" puts textures and sounds into the bundles on desktop platforms too.
        /// </summary>
        public const string LooseOption = "-mhkLoose";
        const string DefaultOut = "Builds/Mods";
        const int FailureExitCode = 1;

        public static void Build()
        {
            var ok = false;
            try
            {
                var args = Environment.GetCommandLineArgs();
                var outRoot = OptionValues(args, OutOption).FirstOrDefault() ?? DefaultOut;
                var commit = OptionValues(args, ModBundleBuilder.CommitOption).FirstOrDefault();
                var sdkCommit = OptionValues(args, ModBundleBuilder.SdkCommitOption).FirstOrDefault();
                var loose = OptionValues(args, LooseOption).FirstOrDefault() != "false";
                ok = Run(OptionValues(args, PacksOption), outRoot, commit, sdkCommit, loose) != null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : FailureExitCode);
        }

        /// <summary>
        /// Builds the packs and returns the output folder, or null on failure. An entry can hold several paths
        /// separated by commas or semicolons. Commits that are null are read from git.
        /// </summary>
        public static string Run(IEnumerable<string> packPaths, string outRoot, string commit = null, string sdkCommit = null, bool loose = true)
        {
            var paths = packPaths.SelectMany(p => p.Split(',', ';')).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            if (paths.Count == 0)
            {
                Debug.LogError($"[Mods] {PacksOption}: no pack asset paths given.");
                return null;
            }
            var packs = new List<ContentPack>();
            foreach (var path in paths)
            {
                var pack = AssetDatabase.LoadAssetAtPath<ContentPack>(path);
                if (pack == null)
                {
                    Debug.LogError($"[Mods] {PacksOption}: '{path}' is not a ContentPack asset.");
                    return null;
                }
                packs.Add(pack);
            }
            var target = EditorUserBuildSettings.activeBuildTarget;
            return ModBundleBuilder.Build(packs, target, Path.Combine(outRoot, target.ToString()), commit, sdkCommit, loose);
        }

        static IEnumerable<string> OptionValues(string[] args, string option)
        {
            var i = Array.IndexOf(args, option);
            if (i < 0) yield break;
            for (i++; i < args.Length && !args[i].StartsWith("-", StringComparison.Ordinal); i++) yield return args[i];
        }
    }
}
