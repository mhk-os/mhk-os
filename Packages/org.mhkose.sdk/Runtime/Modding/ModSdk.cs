using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Checks whether a mod was built with an SDK this game understands.</summary>
    public static class ModSdk
    {
        /// <summary>
        /// Mod API level of this SDK. Raise it when mods get a new component or field, so older games don't load mods that need it.
        /// </summary>
        public const int ApiLevel = 7;

        /// <summary>
        /// Oldest mod API level this game still loads. Raise it to <see cref="ApiLevel"/> only when a change breaks mods that are already built.
        /// </summary>
        public const int OldestApiLevel = 7;

        const int FirstLevel = 1;

        /// <summary>The level of a build stamp. Mods built before levels existed have stamp 0 and count as level 1.</summary>
        public static int Level(int stamp) => stamp > 0 ? stamp : FirstLevel;

        public static bool IsCompatible(int stamp) => Level(stamp) is >= OldestApiLevel and <= ApiLevel;

        /// <summary>Name of the Unity build target whose bundles this game loads.</summary>
        public static string CurrentBuildTarget
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.EditorUserBuildSettings.activeBuildTarget.ToString();
#else
                return Application.platform switch
                {
                    RuntimePlatform.OSXPlayer => "StandaloneOSX",
                    RuntimePlatform.WindowsPlayer => "StandaloneWindows64",
                    RuntimePlatform.LinuxPlayer => "StandaloneLinux64",
                    RuntimePlatform.Android => "Android",
                    RuntimePlatform.IPhonePlayer => "iOS",
                    _ => Application.platform.ToString(),
                };
#endif
            }
        }

        /// <summary>Logs which SDK built the mod and warns if its Unity version or platform differs from the game's.</summary>
        public static void LogStamp(ContentPack pack, string file)
        {
            if (string.IsNullOrEmpty(pack.unityVersion))
            {
                Debug.Log($"[Mods] '{pack.packId}' ({file}) has no build stamp: built before the stamp existed.");
                return;
            }
            var sdk = string.IsNullOrEmpty(pack.sdkVersion) ? "of unknown commit" : pack.sdkVersion;
            Debug.Log($"[Mods] '{pack.packId}' built with SDK {sdk} (mod API level {Level(pack.sdkApi)}), Unity {pack.unityVersion}, for {pack.buildTarget}.");
            if (pack.unityVersion != Application.unityVersion)
                Debug.LogWarning($"[Mods] '{pack.packId}' was built with Unity {pack.unityVersion}, the game runs Unity {Application.unityVersion}.");
            if (pack.buildTarget != CurrentBuildTarget)
                Debug.LogWarning($"[Mods] '{pack.packId}' was built for {pack.buildTarget}, this is {CurrentBuildTarget}: use the mod files of this platform.");
        }
    }
}
