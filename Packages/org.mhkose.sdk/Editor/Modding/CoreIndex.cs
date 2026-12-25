using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Lists the packs and definitions of the game, its base content and the base mods, so mod projects can check
    /// references to content they do not have.
    /// </summary>
    [Serializable]
    public class CoreIndex
    {
        [Serializable]
        public class Pack
        {
            public string packId;
            public string root;
            public bool builtin;
        }

        [Serializable]
        public class Definition
        {
            public string id;
            public string type;
            public string pack;
            public string guid;
            public long fileId;
            public string displayName;
        }

        public List<Pack> packs = new();
        public List<Definition> definitions = new();

        /// <summary>The SDK's own list together with those of its reference packages. Empty when none can be read.</summary>
        public static CoreIndex Load()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(SdkPaths.CoreIndex);
            var index = text != null ? Parse(text.text, SdkPaths.CoreIndex) : new CoreIndex();
            var root = SdkPaths.ResolvedRoot;
            var refs = root != null ? Path.Combine(root, PackReferences.FolderName) : null;
            if (refs == null || !Directory.Exists(refs)) return index;
            foreach (var dir in Directory.GetDirectories(refs))
            {
                var file = Path.Combine(dir, PackReferences.IndexFile);
                if (!File.Exists(file)) continue;
                var part = Parse(File.ReadAllText(file), file);
                index.packs.AddRange(part.packs);
                index.definitions.AddRange(part.definitions);
            }
            return index;
        }

        static CoreIndex Parse(string json, string source)
        {
            try
            {
                return JsonUtility.FromJson<CoreIndex>(json) ?? new CoreIndex();
            }
            catch (ArgumentException e)
            {
                Debug.LogWarning($"[Mods] {source} cannot be read: {e.Message}");
                return new CoreIndex();
            }
        }

        public void Add(ContentPack pack, ContentDefinition def)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(def, out var guid, out long fileId);
            definitions.Add(new Definition { id = def.Id, type = def.GetType().FullName, pack = pack.packId, guid = guid, fileId = fileId, displayName = def.DisplayName });
        }

        /// <summary>Pack ids without those that belong to the given top-level pack.</summary>
        public IEnumerable<string> PackIds(string exceptRoot) => packs.Where(p => p.root != exceptRoot).Select(p => p.packId);

        /// <summary>Definition ids without those that belong to the given top-level pack.</summary>
        public IEnumerable<string> Ids(string exceptRoot)
        {
            var excluded = new HashSet<string>(packs.Where(p => p.root == exceptRoot).Select(p => p.packId));
            return definitions.Where(d => !excluded.Contains(d.pack)).Select(d => d.id);
        }
    }
}
