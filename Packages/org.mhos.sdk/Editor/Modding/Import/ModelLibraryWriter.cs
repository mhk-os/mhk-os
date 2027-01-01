using System;
using System.Collections.Generic;
using MHK.Modding;
using UnityEditor;
using Object = UnityEngine.Object;

namespace MHK.Editor.Modding.Import
{
    /// <summary>
    /// Stores imported meshes and clips in a model library. Objects with the same name and type are updated in place,
    /// so references to them stay valid.
    /// </summary>
    public sealed class ModelLibraryWriter
    {
        readonly Dictionary<(Type type, string name), Object> existing = new();

        public ModelLibrary Library { get; }

        public ModelLibraryWriter(ModelLibrary library)
        {
            Library = library;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(library)))
                if (asset != null && asset != library) existing.TryAdd((asset.GetType(), asset.name), asset);
        }

        /// <summary>Creates the library when it is missing.</summary>
        public static ModelLibraryWriter Open(string assetPath) => new(AssetPaths.LoadOrCreate<ModelLibrary>(assetPath));

        /// <summary>
        /// Returns the stored object. If one with the same name exists, it is overwritten and the given object is
        /// destroyed.
        /// </summary>
        public T Store<T>(T obj) where T : Object
        {
            if (obj == null || EditorUtility.IsPersistent(obj)) return obj;
            var key = (obj.GetType(), obj.name);
            if (existing.TryGetValue(key, out var stored) && stored != null)
            {
                EditorUtility.CopySerialized(obj, stored);
                stored.name = key.name;
                Object.DestroyImmediate(obj);
                EditorUtility.SetDirty(stored);
                return (T)stored;
            }
            AssetDatabase.AddObjectToAsset(obj, Library);
            existing[key] = obj;
            EditorUtility.SetDirty(Library);
            return obj;
        }

        public void Save() => AssetDatabase.SaveAssetIfDirty(Library);
    }
}
