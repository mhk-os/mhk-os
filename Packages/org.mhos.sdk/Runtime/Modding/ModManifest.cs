using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Contents of a mod's mod.json, found in its release and in its installed folder. An <c>sdkApi</c> of 0 means the
    /// mod was built before API levels existed.
    /// </summary>
    [Serializable]
    sealed class ModManifest
    {
        public string packId, title, description, commit, sdkCommit;
        public int sdkBuild, sdkApi;
        public ModTargets targets;

        static readonly Regex PackIdPattern = new("^[a-z0-9][a-z0-9_.-]*$", RegexOptions.CultureInvariant);

        /// <summary>Returns null if the JSON is unreadable or has no valid pack id or commit.</summary>
        public static ModManifest Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            ModManifest m;
            try
            {
                m = JsonUtility.FromJson<ModManifest>(json);
            }
            catch (ArgumentException)
            {
                return null;
            }
            if (m == null || string.IsNullOrEmpty(m.commit) || m.packId == null) return null;
            return PackIdPattern.IsMatch(m.packId) && !m.packId.Contains("..") ? m : null;
        }
    }

    /// <summary>File name of the zip for each Unity build target. A target the release doesn't support is left out.</summary>
    [Serializable]
    sealed class ModTargets
    {
        public string StandaloneOSX, StandaloneWindows64, StandaloneLinux64, Android, iOS;

        public string For(string buildTarget) => buildTarget switch
        {
            nameof(StandaloneOSX) => StandaloneOSX,
            nameof(StandaloneWindows64) => StandaloneWindows64,
            nameof(StandaloneLinux64) => StandaloneLinux64,
            nameof(Android) => Android,
            nameof(iOS) => iOS,
            _ => null,
        };
    }

    /// <summary>Contents of an asset pack's pack.json. The commit is optional.</summary>
    [Serializable]
    sealed class PackManifest
    {
        public string id, title, description, author, commit;

        static readonly Regex IdPattern = new("^[A-Za-z0-9][A-Za-z0-9_.-]*$", RegexOptions.CultureInvariant);

        /// <summary>Returns null if the JSON is unreadable or the id can't be used as a folder name.</summary>
        public static PackManifest Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            PackManifest m;
            try
            {
                m = JsonUtility.FromJson<PackManifest>(json);
            }
            catch (ArgumentException)
            {
                return null;
            }
            if (m == null || m.id == null) return null;
            m.id = m.id.Trim();
            if (string.IsNullOrEmpty(m.commit)) m.commit = null;
            return IdPattern.IsMatch(m.id) && !m.id.Contains("..") ? m : null;
        }
    }

    /// <summary>Contents of the source.json that the game writes into every mod and asset pack folder it installs.</summary>
    [Serializable]
    sealed class ModSourceRecord
    {
        public string repo, tag, installed;
    }
}
