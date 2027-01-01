using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Modding;
using UnityEditor;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Finds the textures and sounds that players can replace and gives each one a path made of the pack id and its
    /// path inside the pack.
    /// </summary>
    public static class PackAssetPaths
    {
        /// <summary>Pack id for assets that belong to the game itself.</summary>
        public const string GamePackId = "game";

        /// <summary>The first matching folder wins, so more specific folders must come first.</summary>
        static readonly (string folder, string virtualFolder)[] GameRoots =
        {
            ("Assets/MHK/", ""),
            (SdkPaths.Root + "/", "SDK/"),
            ("Assets/", ""),
        };

        static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg" };
        static readonly string[] AudioExtensions = { ".wav", ".ogg", ".mp3" };

        /// <summary>Folder in a pack whose sounds always ship, even when nothing uses them.</summary>
        public const string MusicFolder = "Music";

        /// <summary>The folder path ends with a slash.</summary>
        public readonly struct PackFolder
        {
            public readonly string folder;
            public readonly string packId;

            public PackFolder(string folder, string packId)
            {
                this.folder = folder;
                this.packId = packId;
            }
        }

        /// <summary>Folders of the packs and the packs they include, with the deepest first.</summary>
        public static List<PackFolder> Folders(IEnumerable<ContentPack> packs) =>
            packs.SelectMany(p => p.SelfAndIncluded()).Distinct()
                .Select(p => new PackFolder(AssetPaths.DirectoryOf(p) + "/", p.packId.ToLowerInvariant()))
                .OrderByDescending(f => f.folder.Length).ToList();

        public static IEnumerable<string> MusicFiles(IEnumerable<PackFolder> packs)
        {
            foreach (var p in packs)
            {
                var folder = p.folder + MusicFolder;
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (var path in EditorAssets.FindPaths("t:AudioClip", folder)) yield return path;
            }
        }

        /// <summary>True for sounds and plain pictures that the game can load from their source file.</summary>
        public static bool IsReplaceable(string assetPath)
        {
            var ext = Path.GetExtension(assetPath).ToLowerInvariant();
            if (Array.IndexOf(AudioExtensions, ext) >= 0) return AssetImporter.GetAtPath(assetPath) is AudioImporter;
            if (Array.IndexOf(ImageExtensions, ext) < 0) return false;
            return AssetImporter.GetAtPath(assetPath) is TextureImporter t && IsReplaceableTexture(t);
        }

        /// <summary>
        /// Sprites and normal maps are left out, because the game cannot load them from a plain image file. The same
        /// goes for lightmaps and single channel textures.
        /// </summary>
        static bool IsReplaceableTexture(TextureImporter t) =>
            t.textureShape == TextureImporterShape.Texture2D &&
            (t.textureType == TextureImporterType.Default || t.textureType == TextureImporterType.GUI);

        /// <summary>Null for assets outside every pack and outside the game's folders.</summary>
        public static string VirtualPath(string assetPath, IReadOnlyList<PackFolder> packs)
        {
            foreach (var p in packs)
                if (assetPath.StartsWith(p.folder, StringComparison.Ordinal))
                    return p.packId + "/" + assetPath.Substring(p.folder.Length);
            return GamePath(assetPath);
        }

        /// <summary>Null for assets outside the game's folders.</summary>
        public static string GamePath(string assetPath)
        {
            foreach (var (folder, virtualFolder) in GameRoots)
            {
                if (!assetPath.StartsWith(folder, StringComparison.Ordinal)) continue;
                if (folder == "Assets/" && !SdkPaths.IsGameProject) return null;
                return GamePackId + "/" + virtualFolder + assetPath.Substring(folder.Length);
            }
            return null;
        }

        /// <summary>Null when the asset cannot be replaced.</summary>
        public static string ProjectPath(string assetPath, IReadOnlyList<PackFolder> folders) =>
            IsReplaceable(assetPath) ? VirtualPath(assetPath, folders) : null;

        /// <summary>A replaceable asset. The scenes are only filled in when nothing else uses it.</summary>
        public readonly struct Item
        {
            public readonly string assetPath;
            public readonly string path;
            public readonly string[] scenes;

            public Item(string assetPath, string path, string[] scenes)
            {
                this.assetPath = assetPath;
                this.path = path;
                this.scenes = scenes;
            }
        }

        /// <summary>
        /// Finds the replaceable assets of a build, sorted by path. When two assets have the same path, the second one
        /// is logged as an error and left out.
        /// </summary>
        public static List<Item> Collect(IEnumerable<string> sharedRoots, IEnumerable<string> scenes, IReadOnlyList<PackFolder> packs)
        {
            var shared = WithoutScenes(sharedRoots);
            var sceneUsers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var scene in scenes)
            foreach (var dep in AssetDatabase.GetDependencies(scene, true))
            {
                if (shared.Contains(dep)) continue;
                if (!sceneUsers.TryGetValue(dep, out var users)) sceneUsers.Add(dep, users = new List<string>());
                users.Add(scene);
            }
            var byPath = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            foreach (var assetPath in shared.Concat(sceneUsers.Keys))
            {
                if (!IsReplaceable(assetPath)) continue;
                var path = VirtualPath(assetPath, packs);
                if (path == null) continue;
                if (byPath.TryGetValue(path, out var other))
                    UnityEngine.Debug.LogError($"[Assets] '{assetPath}' and '{other.assetPath}' share the path {path}: '{assetPath}' stays packed.");
                else byPath.Add(path, new Item(assetPath, path, sceneUsers.TryGetValue(assetPath, out var users) ? users.ToArray() : Array.Empty<string>()));
            }
            return byPath.Values.OrderBy(e => e.path, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// Stops at scene files. Definitions refer to their scenes, and following them would make every asset of a
        /// scene count as shared.
        /// </summary>
        static HashSet<string> WithoutScenes(IEnumerable<string> roots)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var open = new Stack<string>(roots);
            while (open.Count > 0)
            {
                var path = open.Pop();
                if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || !seen.Add(path)) continue;
                foreach (var dep in AssetDatabase.GetDependencies(path, false)) open.Push(dep);
            }
            return seen;
        }
    }
}
