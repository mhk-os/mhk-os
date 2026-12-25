using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Creates content packs and tells the game's own packs, the shipped base content and other mods apart.
    /// </summary>
    public static class ContentPackAssets
    {
        public const int DefaultModLoadOrder = 100;

        /// <summary>Packs in this folder ship with the game as mods.</summary>
        public const string ShippedFolder = "Assets/Content";

        /// <summary>Creates a pack asset with its file name as the title.</summary>
        public static ContentPack Create(string path, string packId)
        {
            AssetPaths.EnsureFolder(AssetPaths.DirectoryOf(path));
            var pack = ScriptableObject.CreateInstance<ContentPack>();
            pack.packId = packId;
            pack.title = Path.GetFileNameWithoutExtension(path);
            pack.loadOrder = DefaultModLoadOrder;
            AssetDatabase.CreateAsset(pack, path);
            return pack;
        }

        /// <summary>The packs that are part of the game itself or of the SDK, with the packs they include.</summary>
        public static List<ContentPack> BuiltinPacks()
        {
            var catalog = Resources.Load<BuiltinContentCatalog>(ModLoader.BuiltinCatalogResource);
            var roots = catalog != null ? catalog.RootPacks() : Enumerable.Empty<ContentPack>();
            return roots.Concat(EditorAssets.FindAll<ContentPack>(SdkPaths.Root)).SelectMany(p => p.SelfAndIncluded()).Distinct().ToList();
        }

        /// <summary>The base content that ships with the game. Empty in mod projects.</summary>
        public static List<ContentPack> ShippedPacks() =>
            AssetDatabase.IsValidFolder(ShippedFolder)
                ? TopLevel(EditorAssets.FindAll<ContentPack>(ShippedFolder).Except(BuiltinPacks()))
                : new List<ContentPack>();

        /// <summary>The packs that no other pack in the list includes, sorted by load order.</summary>
        public static List<ContentPack> TopLevel(IEnumerable<ContentPack> packs)
        {
            var list = packs.Where(p => p != null).Distinct().ToList();
            var included = new HashSet<ContentPack>(list.SelectMany(p => p.SelfAndIncluded().Where(x => x != p)));
            return list.Where(p => !included.Contains(p)).OrderBy(p => p.loadOrder).ToList();
        }
    }
}
