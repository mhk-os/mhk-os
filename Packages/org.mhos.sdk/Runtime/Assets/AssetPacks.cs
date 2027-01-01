using System;
using System.Collections.Generic;
using System.IO;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Assets
{
    /// <summary>
    /// Finds the player's asset packs, which replace textures and sounds and can add music. A pack is a folder or zip with a
    /// pack.json and an Assets folder. If several packs replace a file, the first one wins.
    /// </summary>
    public static partial class AssetPacks
    {
        public sealed class Info
        {
            public string id, title, description, author, location;
            public Texture2D icon;
            public bool enabled;
            /// <summary>The folder with pack.json. For a zip it is inside <see cref="CacheFolder"/>.</summary>
            public string folder;
            /// <summary>Virtual paths of songs to add to the default main menu playlist.</summary>
            public string[] menuMusic;
        }

        [Serializable]
        sealed class PackJson
        {
            public string id, title, description, author;
            public string[] menuMusic;
        }

        const string PackFile = "pack.json";
        const string IconFile = "icon.png";
        const string AssetsFolder = "Assets";
        const string ZipExtension = ".zip";
        const string MusicFolder = "Music/";

        [AutoStaticsCleanup] static readonly List<Info> available = new();
        [AutoStaticsCleanup] static readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
        [AutoStaticsCleanup] static readonly List<string> added = new();

        /// <summary>Every installed asset pack, disabled ones included. The first has the highest priority.</summary>
        public static IReadOnlyList<Info> Available => available;

        public static string UserFolder => DataPaths.AssetPacks;

        /// <summary>Where zipped asset packs are extracted.</summary>
        public static string CacheFolder => Path.Combine(DataPaths.Root, "Cache", DataPaths.AssetPacksFolder);

        internal static void Refresh(UserSettings settings)
        {
            DestroyIcons();
            available.Clear();
            files.Clear();
            added.Clear();
            var found = Scan();
            Order(found, settings != null ? settings.assetPackOrder : null);
            foreach (var info in found)
            {
                info.enabled = settings == null || settings.disabledAssetPacks == null || !settings.disabledAssetPacks.Contains(info.id);
                available.Add(info);
                if (info.enabled) CollectFiles(info);
            }
            if (available.Count > 0)
                Debug.Log($"[Assets] {available.Count} asset packs ({files.Count} files from the enabled ones): {string.Join(", ", Describe())}.");
        }

        static IEnumerable<string> Describe()
        {
            foreach (var p in available) yield return p.enabled ? p.id : p.id + " (off)";
        }

        internal static bool HasFiles => files.Count > 0;

        /// <summary>
        /// The file that replaces a virtual path, null if no enabled pack has one. The extension may differ, for example a jpg for
        /// a png.
        /// </summary>
        internal static string FileFor(string path)
        {
            if (files.Count == 0 || !files.TryGetValue(GameAssets.WithoutExtension(path), out var file)) return null;
            return GameAssets.KindOf(file) == GameAssets.KindOf(path) ? file : null;
        }

        /// <summary>Virtual paths of music in enabled packs that doesn't replace anything.</summary>
        internal static IEnumerable<string> AddedPaths()
        {
            foreach (var path in added)
                if (!Catalog.TryFind(path, out _)) yield return path;
        }

        static List<Info> Scan()
        {
            var found = new List<Info>();
            var root = UserFolder;
            var keep = new List<string>();
            try
            {
                if (!Directory.Exists(root)) Directory.CreateDirectory(root);
                foreach (var dir in Directory.GetDirectories(root))
                    if (!Path.GetFileName(dir).StartsWith(".", StringComparison.Ordinal)) AddPack(found, dir, dir);
                foreach (var zip in Directory.GetFiles(root, "*" + ZipExtension))
                {
                    var dir = ZipCache.Extract(zip, CacheFolder);
                    if (dir == null) continue;
                    keep.Add(dir);
                    AddPack(found, PackRoot(dir), zip);
                }
                ZipCache.Prune(CacheFolder, keep);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Assets] Cannot scan asset packs in '{root}': {e.Message}");
            }
            return found;
        }

        /// <summary>Goes one folder down if the zip was made from the pack folder and has it at the top.</summary>
        static string PackRoot(string dir)
        {
            if (File.Exists(Path.Combine(dir, PackFile)) || Directory.Exists(Path.Combine(dir, AssetsFolder))) return dir;
            var subs = Directory.GetDirectories(dir);
            return subs.Length == 1 ? subs[0] : dir;
        }

        static void AddPack(List<Info> found, string folder, string location)
        {
            var json = ReadJson(Path.Combine(folder, PackFile));
            var id = json != null && !string.IsNullOrWhiteSpace(json.id) ? json.id.Trim() : Path.GetFileNameWithoutExtension(location);
            if (found.Exists(p => string.Equals(p.id, id, StringComparison.OrdinalIgnoreCase)))
            {
                Debug.LogWarning($"[Assets] Asset pack '{id}' exists twice: '{location}' is ignored.");
                return;
            }
            found.Add(new Info
            {
                id = id,
                title = json != null && !string.IsNullOrWhiteSpace(json.title) ? json.title : id,
                description = json != null ? json.description ?? "" : "",
                author = json != null ? json.author ?? "" : "",
                location = location,
                folder = folder,
                icon = LoadIcon(Path.Combine(folder, IconFile), id),
                menuMusic = json?.menuMusic ?? Array.Empty<string>(),
            });
        }

        static PackJson ReadJson(string file)
        {
            if (!File.Exists(file)) return null;
            try
            {
                return JsonUtility.FromJson<PackJson>(File.ReadAllText(file));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Assets] Unreadable '{file}': {e.Message}");
                return null;
            }
        }

        static Texture2D LoadIcon(string file, string id)
        {
            if (!File.Exists(file)) return null;
            var icon = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = id + " icon", hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (icon.LoadImage(File.ReadAllBytes(file), true)) return icon;
            UnityEngine.Object.Destroy(icon);
            return null;
        }

        static void DestroyIcons()
        {
            foreach (var p in available)
                if (p.icon != null) UnityEngine.Object.Destroy(p.icon);
        }

        static void Order(List<Info> found, List<string> order)
        {
            found.Sort((a, b) =>
            {
                var ia = order != null ? order.IndexOf(a.id) : -1;
                var ib = order != null ? order.IndexOf(b.id) : -1;
                if (ia >= 0 && ib >= 0) return ia.CompareTo(ib);
                if (ia >= 0 || ib >= 0) return ia >= 0 ? -1 : 1;
                return string.Compare(a.id, b.id, StringComparison.OrdinalIgnoreCase);
            });
        }

        static void CollectFiles(Info info)
        {
            var root = Path.Combine(info.folder, AssetsFolder);
            if (!Directory.Exists(root)) return;
            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                var path = file.Substring(root.Length + 1).Replace('\\', '/');
                if (GameAssets.KindOf(path) == null || path.IndexOf('/') <= 0) continue;
                var key = GameAssets.WithoutExtension(path);
                if (files.ContainsKey(key)) continue;
                files[key] = file;
                if (IsMusic(path)) added.Add(path);
            }
        }

        static bool IsMusic(string path)
        {
            var slash = path.IndexOf('/');
            return GameAssets.KindOf(path) == GameAssetKind.Audio &&
                   string.Compare(path, slash + 1, MusicFolder, 0, MusicFolder.Length, StringComparison.OrdinalIgnoreCase) == 0;
        }
    }
}
