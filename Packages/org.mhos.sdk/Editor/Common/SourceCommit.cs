using System;
using System.Diagnostics;
using UnityEditor.PackageManager;

namespace MHK.Editor
{
    /// <summary>
    /// Finds the git commit that a build is made from. A commit ends in "-dirty" when tracked files have uncommitted
    /// changes.
    /// </summary>
    public static class SourceCommit
    {
        public const int ShortLength = 7;
        const string DirtySuffix = "-dirty";
        const int GitTimeoutMs = 20000;

        /// <summary>Shortens the commit and keeps "-dirty". Empty when there is no commit.</summary>
        public static string Shorten(string sha)
        {
            if (string.IsNullOrWhiteSpace(sha)) return "";
            sha = sha.Trim();
            var dirty = sha.EndsWith(DirtySuffix, StringComparison.Ordinal);
            var hex = dirty ? sha.Substring(0, sha.Length - DirtySuffix.Length) : sha;
            if (hex.Length > ShortLength) hex = hex.Substring(0, ShortLength);
            return dirty ? hex + DirtySuffix : hex;
        }

        /// <summary>
        /// Commit of the git checkout that holds the folder, or of the project when the folder is null. Null without
        /// git.
        /// </summary>
        public static string Head(string folder = null)
        {
            var head = Git("rev-parse --short=" + ShortLength + " HEAD", folder);
            if (string.IsNullOrEmpty(head)) return null;
            return string.IsNullOrEmpty(Git("status --porcelain --untracked-files=no", folder)) ? head : head + DirtySuffix;
        }

        /// <summary>
        /// Commit of the SDK package, or null when it is unknown. A package in the package cache has no commit of its
        /// own unless it came from git, because the checkout around it is the mod project's.
        /// </summary>
        public static string Sdk()
        {
            var info = SdkPaths.Info;
            if (info == null) return null;
            if (info.source == PackageSource.Git) return string.IsNullOrEmpty(info.git?.hash) ? null : Shorten(info.git.hash);
            return info.source is PackageSource.Embedded or PackageSource.Local ? Head(info.resolvedPath) : null;
        }

        /// <summary>
        /// Runs git in the folder and returns its trimmed output. Null when git is missing, fails or hangs.
        /// </summary>
        public static string Git(string arguments, string folder = null)
        {
            try
            {
                using var git = Process.Start(new ProcessStartInfo("git", arguments)
                {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                    WorkingDirectory = folder ?? "",
                });
                if (git == null) return null;
                var output = git.StandardOutput.ReadToEndAsync();
                git.StandardError.ReadToEndAsync();
                if (!git.WaitForExit(GitTimeoutMs) || git.ExitCode != 0) return null;
                return output.Result.Trim();
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                return null;
            }
        }
    }
}
