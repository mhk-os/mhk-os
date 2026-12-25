using System;
using System.Globalization;
using System.IO;
using MHK.Core;
using MHK.Editor.Modding;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace MHK.Editor.Build
{
    /// <summary>
    /// Writes the commit and build code into each player build and restores the project's own values afterwards.
    /// </summary>
    public sealed class BuildStamp : IPreprocessBuildWithContext
    {
        /// <summary>
        /// Command-line option with the commit of a CI build. GITHUB_SHA or the checkout is used without it.
        /// </summary>
        public const string CommitOption = ModBundleBuilder.CommitOption;
        /// <summary>
        /// Command-line option with the build code of a CI build. The number of commits is used without it.
        /// </summary>
        public const string BuildCodeOption = "-mhkBuildCode";
        const string NumberFile = "Assets/Resources/" + BuildInfo.NumberResource + ".txt";

        static (string version, int androidCode, string macBuild, string number)? saved;

        public int callbackOrder => -100;

        public void OnPreprocessBuild(BuildCallbackContext context)
        {
            if (context.IsPlayerBuild) Apply(context.Report.summary.platform);
        }

        static void Apply(BuildTarget target)
        {
            Restore();
            var id = Commit();
            var code = BuildCode();
            saved = (PlayerSettings.bundleVersion, PlayerSettings.Android.bundleVersionCode, PlayerSettings.macOS.buildNumber, File.ReadAllText(NumberFile));
            PlayerSettings.bundleVersion = id;
            PlayerSettings.Android.bundleVersionCode = code;
            PlayerSettings.macOS.buildNumber = code.ToString(CultureInfo.InvariantCulture);
            WriteNumber(code.ToString(CultureInfo.InvariantCulture));
            Debug.Log($"[Build] Commit {id}, build code {code} ({target}).");
        }

        /// <summary>
        /// Must run after all other build callbacks have restored their values, because it saves the project settings
        /// again.
        /// </summary>
        sealed class Unstamp : IPostprocessBuildWithContext
        {
            public int callbackOrder => int.MaxValue;

            public void OnPostprocessBuild(BuildCallbackContext context)
            {
                if (!context.IsPlayerBuild || saved == null) return;
                Restore();
                AssetDatabase.SaveAssets();
            }
        }

        static void Restore()
        {
            if (saved == null) return;
            var (version, androidCode, macBuild, number) = saved.Value;
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = androidCode;
            PlayerSettings.macOS.buildNumber = macBuild;
            WriteNumber(number);
            saved = null;
        }

        static void WriteNumber(string text)
        {
            if (File.ReadAllText(NumberFile) == text) return;
            File.WriteAllText(NumberFile, text);
            AssetDatabase.ImportAsset(NumberFile, ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>Short commit of the build, or "local" without git.</summary>
        public static string Commit()
        {
            var given = CommandLine.Value(CommitOption);
            if (string.IsNullOrEmpty(given)) given = Environment.GetEnvironmentVariable("GITHUB_SHA");
            if (!string.IsNullOrEmpty(given)) return SourceCommit.Shorten(given);
            return SourceCommit.Head() ?? "local";
        }

        /// <summary>1 when there is neither an option nor a git checkout.</summary>
        public static int BuildCode()
        {
            if (CommandLine.TryInt(BuildCodeOption, out var code) && code > 0) return code;
            return int.TryParse(SourceCommit.Git("rev-list --count HEAD"), NumberStyles.None, CultureInfo.InvariantCulture, out code) && code > 0 ? code : 1;
        }
    }
}
