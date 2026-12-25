using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Assets
{
    /// <summary>Lists the textures and sounds of a mod or the game that asset packs can replace. The build creates it.</summary>
    public sealed class PackAssetIndex : ScriptableObject
    {
        /// <summary>Name of the game's index in Resources.</summary>
        public const string GameResource = "GameAssetIndex";

        [Tooltip("Id of the pack the assets belong to. The game's index uses game.")]
        public string packId;
        [Tooltip("The bundle only has placeholders. The real files are in the Assets folder of the mod.")]
        public bool loose;
        public List<Entry> entries = new();

        /// <summary>An asset and its virtual path, which is the pack id followed by the path inside the pack.</summary>
        [Serializable]
        public struct Entry
        {
            [Tooltip("The asset. It is empty if only scenes use it, and Bundle Asset names it then.")]
            public UnityEngine.Object asset;
            public string path;
            [Tooltip("Paths of the scenes that use the asset. Empty if something other than a scene uses it too.")]
            public string[] scenes;
            [Tooltip("Name to load the asset by from the bundle. Only set if Asset is empty.")]
            public string bundleAsset;
        }
    }
}
