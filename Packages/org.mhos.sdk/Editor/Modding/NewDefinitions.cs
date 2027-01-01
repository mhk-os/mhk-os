using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MHK.Modding;
using UnityEditor;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Registers a new or duplicated definition with the content pack of its folder. It gets an id, a source game and a
    /// display name, and is added to the pack's content.
    /// </summary>
    sealed class NewDefinitions : AssetPostprocessor
    {
        /// <summary>Set while code creates definitions that it registers itself.</summary>
        internal static bool Paused;

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (Paused) return;
            foreach (var path in imported)
            {
                if (!path.EndsWith(".asset") || !typeof(ContentDefinition).IsAssignableFrom(AssetDatabase.GetMainAssetTypeAtPath(path))) continue;
                var definition = AssetDatabase.LoadAssetAtPath<ContentDefinition>(path);
                if (definition != null) Register(definition, path);
            }
        }

        static void Register(ContentDefinition definition, string path)
        {
            var fields = new SerializedObject(definition);
            var id = fields.FindProperty("id");
            var pack = PackOf(path);
            if (pack == null || pack.content.Contains(definition)) return;
            var taken = pack.SelfAndIncluded().SelectMany(p => p.content).Where(d => d != null).Select(d => d.Id).ToHashSet();
            if (id.stringValue.Length > 0 && !taken.Contains(id.stringValue)) return;

            var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Replace(' ', '_');
            var unique = $"{pack.packId}.{name}";
            for (var i = 2; taken.Contains(unique); i++) unique = $"{pack.packId}.{name}{i}";
            id.stringValue = unique;
            fields.FindProperty("sourceGame").stringValue = pack.packId;
            fields.FindProperty("displayName").stringValue = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('_', ' '));
            fields.ApplyModifiedPropertiesWithoutUndo();
            pack.content.Add(definition);
            EditorUtility.SetDirty(pack);
            AssetDatabase.SaveAssetIfDirty(definition);
            AssetDatabase.SaveAssetIfDirty(pack);
        }

        static ContentPack PackOf(string path) =>
            EditorAssets.FindAll<ContentPack>()
                .Where(p => path.StartsWith(AssetPaths.DirectoryOf(p) + "/"))
                .OrderByDescending(p => AssetPaths.DirectoryOf(p).Length)
                .FirstOrDefault();
    }
}
