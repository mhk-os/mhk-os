using System.IO;
using System.Text;
using MHK.Editor.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor
{
    /// <summary>Helpers for project asset paths, which always use forward slashes.</summary>
    public static class AssetPaths
    {
        /// <summary>Folder of an asset path. Empty for a bare file name.</summary>
        public static string DirectoryOf(string assetPath) =>
            string.IsNullOrEmpty(assetPath) ? "" : (Path.GetDirectoryName(assetPath) ?? "").Replace('\\', '/');

        /// <summary>Folder of an asset. Empty for an object that is not saved as one.</summary>
        public static string DirectoryOf(Object asset) => DirectoryOf(AssetDatabase.GetAssetPath(asset));

        /// <summary>Creates the folder and its missing parents. Null or empty does nothing.</summary>
        public static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            folder = folder.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = DirectoryOf(folder);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        /// <summary>Replaces everything except letters, digits, '_', '-' and '.' with '_'.</summary>
        public static string SafeFileName(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (var c in name) sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' ? c : '_');
            return sb.ToString();
        }

        /// <summary>
        /// Loads the asset, or creates it with its folders. The caller gives a new definition its id and adds it to a
        /// pack. Throws an <see cref="IOException"/> when an asset of another type is at the path.
        /// </summary>
        public static T LoadOrCreate<T>(string assetPath) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null) return asset;
            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
                throw new IOException($"{assetPath} exists but is not a {typeof(T).Name}");
            EnsureFolder(DirectoryOf(assetPath));
            asset = ScriptableObject.CreateInstance<T>();
            asset.name = Path.GetFileNameWithoutExtension(assetPath);
            NewDefinitions.Paused = true;
            try
            {
                AssetDatabase.CreateAsset(asset, assetPath);
            }
            finally
            {
                NewDefinitions.Paused = false;
            }
            return asset;
        }
    }
}
