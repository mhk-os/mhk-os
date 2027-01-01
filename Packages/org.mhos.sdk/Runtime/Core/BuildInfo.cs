using UnityEngine;

namespace MHK.Core
{
    /// <summary>Commit and build number of the running game.</summary>
    public static class BuildInfo
    {
        public const string EditorCommit = "dev";
        /// <summary>Text asset the player build writes the build number into.</summary>
        public const string NumberResource = "BuildNumber";

        /// <summary>Short commit hash, or "dev" in the editor. It ends in "-dirty" when the build had local changes.</summary>
        public static string Commit
        {
            get
            {
#if UNITY_EDITOR
                return EditorCommit;
#else
                return Application.version;
#endif
            }
        }

        /// <summary>Number from the release title, which mods use to name the SDK build they need. 0 in the editor.</summary>
        public static int Number
        {
            get
            {
                var text = Resources.Load<TextAsset>(NumberResource);
                return text != null && int.TryParse(text.text.Trim(), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LogBuild() =>
            Debug.Log($"[Build] Moorhuhn: Open Source, commit {Commit}, build {Number}, Unity {Application.unityVersion}, {Application.platform}.");
    }
}
