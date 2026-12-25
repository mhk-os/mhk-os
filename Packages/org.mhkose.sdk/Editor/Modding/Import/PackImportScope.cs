using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MHK.Editor.Content;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding.Import
{
    /// <summary>
    /// Tracks what one import adds to a pack, so files the pack already has are reused. Files in the folders that the
    /// importers write to are never reused, because the same import may still overwrite them.
    /// </summary>
    public sealed class PackImportScope : IDisposable
    {
        const string MetaExtension = ".meta";

        /// <summary>Null when no import is running.</summary>
        public static PackImportScope Current { get; private set; }

        readonly string folder;
        readonly IReadOnlyCollection<string> importerFolders;
        readonly Dictionary<string, (long length, DateTime time)> before;
        readonly Dictionary<long, List<string>> reusableBySize = new();
        Dictionary<string, List<Material>> reusableMaterials;
        readonly Dictionary<string, (string key, Material material)> claims = new(StringComparer.Ordinal);

        public PackImportScope(string packFolder, IReadOnlyCollection<string> importerFolders)
        {
            folder = packFolder;
            this.importerFolders = importerFolders;
            before = Stamps(packFolder);
            foreach (var (path, (length, _)) in before.Where(f => !f.Key.EndsWith(MetaExtension) && IsReusable(f.Key)).OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                if (!reusableBySize.TryGetValue(length, out var list)) reusableBySize[length] = list = new List<string>();
                list.Add(path);
            }
            Current = this;
        }

        public void Dispose()
        {
            if (Current == this) Current = null;
        }

        /// <summary>Path in the form that <see cref="Written"/> and <see cref="Created"/> use.</summary>
        public static string Key(string path) => path.Replace('\\', '/').Normalize(NormalizationForm.FormC);

        /// <summary>False for files in the folders that the importers write to.</summary>
        public bool IsReusable(string path) => !importerFolders.Any(f => path.StartsWith(f + "/", StringComparison.Ordinal));

        /// <summary>Files that the import created or changed.</summary>
        public HashSet<string> Written()
        {
            var written = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (path, stamp) in Stamps(folder))
                if (!before.TryGetValue(path, out var old) || old != stamp)
                    written.Add(path.EndsWith(MetaExtension) ? path[..^MetaExtension.Length] : path);
            return written;
        }

        /// <summary>Files that the import added.</summary>
        public HashSet<string> Created() =>
            Stamps(folder).Keys.Where(p => !p.EndsWith(MetaExtension) && !before.ContainsKey(p)).ToHashSet(StringComparer.Ordinal);

        /// <summary>Null when no reusable file matches.</summary>
        public string FindFile(string extension, Func<string, bool> accept) =>
            reusableBySize.Values.SelectMany(p => p)
                .Where(p => p.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .FirstOrDefault(accept);

        /// <summary>
        /// Finds a reusable file with the same content and prefers one with the same name. Null when there is none.
        /// </summary>
        public string FindFile(byte[] bytes, string fileName, Func<string, bool> accept)
        {
            if (!reusableBySize.TryGetValue(bytes.LongLength, out var paths)) return null;
            var extension = Path.GetExtension(fileName);
            return paths.Where(p => string.Equals(Path.GetExtension(p), extension, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => Path.GetFileName(p) == fileName ? 0 : 1)
                .FirstOrDefault(p => File.ReadAllBytes(p).AsSpan().SequenceEqual(bytes) && accept(p));
        }

        /// <summary>
        /// Finds a reusable material that looks the same and prefers one with the same name. Null when there is none.
        /// </summary>
        public Material FindMaterial(Material m)
        {
            reusableMaterials ??= reusableBySize.Values.SelectMany(p => p)
                .Where(p => p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<Material>)
                .Where(mat => mat != null)
                .GroupBy(AssetDeduplicator.MaterialKey)
                .ToDictionary(g => g.Key, g => g.ToList());
            return reusableMaterials.TryGetValue(AssetDeduplicator.MaterialKey(m), out var list)
                ? list.OrderBy(c => c.name == m.name ? 0 : 1).First()
                : null;
        }

        /// <summary>
        /// Path for a new material. A number is added to the name when this import already used it for a different
        /// material.
        /// </summary>
        public string MaterialPath(string folder, string name, string key, out Material claimed)
        {
            claimed = null;
            string free = null;
            for (var i = 1;; i++)
            {
                var path = i == 1 ? $"{folder}/{name}.mat" : $"{folder}/{name}_{i}.mat";
                if (claims.TryGetValue(path, out var claim))
                {
                    if (claim.key != key) continue;
                    claimed = claim.material;
                    return path;
                }
                free ??= path;
                var stored = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (stored == null) return free;
                if (AssetDeduplicator.MaterialKey(stored) == key) return path;
            }
        }

        /// <summary>Reserves the path, so another material with this name gets a different one.</summary>
        public void Claim(string path, string key, Material material) => claims[path] = (key, material);

        static Dictionary<string, (long, DateTime)> Stamps(string folder)
        {
            var stamps = new Dictionary<string, (long, DateTime)>(StringComparer.Ordinal);
            foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(path);
                stamps[Key(path)] = (info.Length, info.LastWriteTimeUtc);
            }
            return stamps;
        }
    }
}
