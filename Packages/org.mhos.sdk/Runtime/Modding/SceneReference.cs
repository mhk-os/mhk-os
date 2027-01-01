using System;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>A scene chosen in the Inspector. The path is stored with it, so the game can load the scene without the asset.</summary>
    [Serializable]
    public class SceneReference
    {
#if UNITY_EDITOR
        [Tooltip("The scene file.")]
        [SerializeField] UnityEditor.SceneAsset asset;
#endif
        [Tooltip("Project path of the scene. It is filled in from the scene file.")]
        [SerializeField] string path = "";

        /// <summary>Project path of the scene, empty when none is set.</summary>
        public string Path => path;
        public bool IsSet => !string.IsNullOrEmpty(path);

#if UNITY_EDITOR
        /// <summary>Updates <see cref="Path"/> from the asset. Returns true if it changed.</summary>
        public bool Sync()
        {
            var p = asset != null ? UnityEditor.AssetDatabase.GetAssetPath(asset) : "";
            if (p == path) return false;
            path = p;
            return true;
        }
#endif
    }
}
