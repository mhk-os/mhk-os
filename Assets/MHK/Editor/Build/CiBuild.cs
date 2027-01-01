using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MHK.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MHK.Editor.Build
{
    /// <summary>
    /// Builds the game for a release platform from the command line with <c>-executeMethod
    /// MHK.Editor.Build.CiBuild.Build -mhkTarget macos-arm64 -mhkOut build/macos-arm64</c>. The exit code is 0 on
    /// success.
    /// </summary>
    public static class CiBuild
    {
        public const string TargetOption = "-mhkTarget";
        public const string OutOption = "-mhkOut";
        /// <summary>
        /// Command-line option. "false" packs the textures and sounds of a desktop build into the bundles.
        /// </summary>
        public const string LooseOption = "-mhkLoose";
        public const string ExecutableName = "MoorhuhnOpenSource";

        /// <summary>A release platform. The architecture is null when the platform has only one.</summary>
        public readonly struct Target
        {
            public readonly string name;
            public readonly BuildTarget buildTarget;
            public readonly OSArchitecture? architecture;
            public readonly string extension;

            public Target(string name, BuildTarget buildTarget, OSArchitecture? architecture, string extension)
            {
                this.name = name;
                this.buildTarget = buildTarget;
                this.architecture = architecture;
                this.extension = extension;
            }
        }

        /// <summary>
        /// Desktop players have to use Mono, because ghosts rely on it giving the same results every time. The backend
        /// is set in the Player Settings.
        /// </summary>
        public static readonly Target[] Targets =
        {
            new("android", BuildTarget.Android, null, ".apk"),
            new("macos-arm64", BuildTarget.StandaloneOSX, OSArchitecture.ARM64, ".app"),
            new("macos-x64", BuildTarget.StandaloneOSX, OSArchitecture.x64, ".app"),
            new("linux-x64", BuildTarget.StandaloneLinux64, null, ".x86_64"),
            new("windows-x64", BuildTarget.StandaloneWindows64, OSArchitecture.x64, ".exe"),
            new("windows-arm64", BuildTarget.StandaloneWindows64, OSArchitecture.ARM64, ".exe"),
        };

        /// <summary>Entry point for the command line. Quits the editor when it is done.</summary>
        public static void Build()
        {
            var ok = false;
            try
            {
                ok = Run(CommandLine.Value(TargetOption), CommandLine.Value(OutOption), CommandLine.Value(LooseOption) != "false",
                         CommandLine.Value(ShippedModsBuild.ExtraModsOption));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>
        /// Builds one platform and returns whether it worked. Changed project files are restored, but the editor stays
        /// on the platform it built for.
        /// </summary>
        public static bool Run(string targetName, string outFolder, bool loose = true, string extraMods = null)
        {
            var target = Targets.FirstOrDefault(t => t.name == targetName);
            if (target.name == null)
            {
                Debug.LogError($"[Build] Unknown target '{targetName}' ({TargetOption}), use one of: {string.Join(", ", Targets.Select(t => t.name))}.");
                return false;
            }
            var architecture = ArchitectureSetting(target.buildTarget);
            if (target.architecture != null && architecture == null)
            {
                Debug.LogError($"[Build] {target.name}: the {target.buildTarget} build support module is not installed.");
                return false;
            }
            var previous = target.architecture != null ? architecture.GetValue(null) : null;
            if (target.buildTarget == BuildTarget.Android && !AndroidSigning.Apply()) return false;
            try
            {
                if (previous != null) architecture.SetValue(null, target.architecture.Value);
                ShippedModsBuild.Loose = loose;
                ShippedModsBuild.ExtraMods = extraMods;
                return BuildPlayer(target, Path.GetFullPath(string.IsNullOrEmpty(outFolder) ? Path.Combine("Builds", target.name) : outFolder));
            }
            finally
            {
                GameAssetsBuild.Finish();
                ShippedModsBuild.Loose = false;
                ShippedModsBuild.ExtraMods = null;
                if (previous != null) architecture.SetValue(null, previous);
                AndroidSigning.Restore();
            }
        }

        static bool BuildPlayer(Target target, string outFolder)
        {
            Directory.CreateDirectory(outFolder);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                target = target.buildTarget,
                targetGroup = BuildPipeline.GetBuildTargetGroup(target.buildTarget),
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Path.Combine(outFolder, ExecutableName + target.extension),
            });
            var summary = report.summary;
            Debug.Log($"[Build] {target.name}: {summary.result} in {summary.totalTime.TotalSeconds:0} s, {summary.totalSize / 1048576f:0} MB, " +
                      $"{summary.totalErrors} errors, into {outFolder}.");
            return summary.result == BuildResult.Succeeded;
        }

        static PropertyInfo ArchitectureSetting(BuildTarget target)
        {
            var typeName = target switch
            {
                BuildTarget.StandaloneOSX => "UnityEditor.OSXStandalone.UserBuildSettings",
                BuildTarget.StandaloneWindows64 => "UnityEditor.WindowsStandalone.UserBuildSettings",
                _ => null,
            };
            if (typeName == null) return null;
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(typeName)).FirstOrDefault(t => t != null);
            return type?.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static);
        }
    }
}
