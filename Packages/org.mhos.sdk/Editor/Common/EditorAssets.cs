using System.Collections.Generic;
using UnityEditor;
using Object = UnityEngine.Object;

namespace MHK.Editor
{
    /// <summary>Finds project assets by type or search filter.</summary>
    public static class EditorAssets
    {
        public static IEnumerable<T> FindAll<T>(params string[] folders) where T : Object
        {
            var filter = "t:" + typeof(T).Name;
            var guids = folders is { Length: > 0 } ? AssetDatabase.FindAssetGUIDs(filter, folders) : AssetDatabase.FindAssetGUIDs(filter);
            foreach (var guid in guids)
            {
                var asset = AssetDatabase.LoadAssetByGUID<T>(guid);
                if (asset != null) yield return asset;
            }
        }

        public static IEnumerable<string> FindPaths(string filter, params string[] folders)
        {
            var guids = folders is { Length: > 0 } ? AssetDatabase.FindAssetGUIDs(filter, folders) : AssetDatabase.FindAssetGUIDs(filter);
            foreach (var guid in guids) yield return AssetDatabase.GUIDToAssetPath(guid);
        }
    }
}
