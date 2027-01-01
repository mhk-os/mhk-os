using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>Folders and files of the player's data.</summary>
    public static partial class DataPaths
    {
        public const string GhostsFolder = "Ghosts";
        public const string ModsFolder = "Mods";
        public const string AssetPacksFolder = "AssetPacks";
        public const string ScreenshotsFolder = "Screenshots";

        public static string Root => root ??= FindRoot();

        [NoAutoStaticsCleanup] static string root;

        static string FindRoot()
        {
            var folder = Application.persistentDataPath;
#if UNITY_STANDALONE && !UNITY_EDITOR
            OldData.MoveTo(folder);
#endif
            return folder;
        }

        public static string File(string name) => Path.Combine(Root, name);

        public static string Ghosts => File(GhostsFolder);
        public static string Mods => File(ModsFolder);
        public static string AssetPacks => File(AssetPacksFolder);
        public static string Screenshots => File(ScreenshotsFolder);

        /// <summary>Folder that holds the game, or the project folder in the editor. Null on Android.</summary>
        public static string InstallRoot => installRoot ??= FindInstallRoot();

        [NoAutoStaticsCleanup] static string installRoot;

        static string FindInstallRoot()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return null;
#elif UNITY_STANDALONE_OSX && !UNITY_EDITOR
            var app = Path.GetDirectoryName(Path.GetFullPath(Application.dataPath));
            return Path.GetDirectoryName(MacAppTranslocation.Original(app));
#else
            return Path.GetDirectoryName(Path.GetFullPath(Application.dataPath));
#endif
        }
    }
}
