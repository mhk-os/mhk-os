using System.Collections.Generic;
using System.Reflection;
using MHK.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Content
{
    /// <summary>
    /// Keeps status effects in step with their shared reaction. Whenever an effect asset changes, it gets the
    /// reaction's values for all fields it does not override.
    /// </summary>
    public class EffectReactions : AssetPostprocessor
    {
        const int MaxChainDepth = 8;

        static FieldInfo[] inheritable;
        static HashSet<string> inheritableNames;

        /// <summary>Every public field of an effect except the link to the reaction.</summary>
        public static FieldInfo[] Inheritable => inheritable ??= Collect();

        public static bool IsInheritable(string field)
        {
            if (inheritableNames == null)
            {
                inheritableNames = new HashSet<string>();
                foreach (var f in Inheritable) inheritableNames.Add(f.Name);
            }
            return inheritableNames.Contains(field);
        }

        public static bool IsOverridden(StatusEffectDefinition effect, string field) =>
            effect.overrides != null && effect.overrides.Contains(field);

        static FieldInfo[] Collect()
        {
            var list = new List<FieldInfo>();
            foreach (var f in typeof(StatusEffectDefinition).GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                if (f.Name != nameof(StatusEffectDefinition.reaction) && f.Name != nameof(StatusEffectDefinition.overrides))
                    list.Add(f);
            return list.ToArray();
        }

        /// <summary>
        /// Copies the fields that the effect does not override from its reaction. Returns true when a value changed.
        /// The caller saves the asset.
        /// </summary>
        public static bool Bake(StatusEffectDefinition effect)
        {
            var reaction = effect.reaction;
            if (reaction == null || LeadsBackTo(reaction, effect)) return false;
            var changed = false;
            foreach (var f in Inheritable)
            {
                if (IsOverridden(effect, f.Name)) continue;
                var value = f.GetValue(reaction);
                if (SameValue(f, f.GetValue(effect), value)) continue;
                f.SetValue(effect, CopyOf(f, value));
                changed = true;
            }
            if (changed) EditorUtility.SetDirty(effect);
            return changed;
        }

        /// <summary>Nested settings are copied by value, because a shared instance would tie both assets together.</summary>
        static bool IsNested(FieldInfo f) => f.FieldType.IsClass && f.FieldType != typeof(string) && !typeof(Object).IsAssignableFrom(f.FieldType);

        static bool SameValue(FieldInfo f, object a, object b) =>
            IsNested(f) ? JsonUtility.ToJson(a) == JsonUtility.ToJson(b) : Equals(a, b);

        static object CopyOf(FieldInfo f, object value) =>
            IsNested(f) && value != null ? JsonUtility.FromJson(JsonUtility.ToJson(value), f.FieldType) : value;

        /// <summary>
        /// True when the reaction links from the start effect lead to the other effect. Used to prevent cycles.
        /// </summary>
        public static bool LeadsBackTo(StatusEffectDefinition start, StatusEffectDefinition effect)
        {
            var r = start;
            for (var i = 0; r != null && i <= MaxChainDepth; i++, r = r.reaction)
                if (r == effect) return true;
            return false;
        }

        /// <summary>Every effect that uses the reaction directly or through another reaction.</summary>
        public static List<StatusEffectDefinition> BasedOn(StatusEffectDefinition reaction)
        {
            var result = new List<StatusEffectDefinition>();
            foreach (var e in AllEffects())
                if (e != reaction && e.reaction != null && LeadsBackTo(e.reaction, reaction)) result.Add(e);
            return result;
        }

        /// <summary>
        /// Copies the values of shared reactions into all status effects based on them and saves the effects that
        /// changed. This also runs whenever an effect asset changes.
        /// </summary>
        [MenuItem("MHK/Content/Sync Effect Reactions")]
        public static void SyncAll()
        {
            var effects = new List<StatusEffectDefinition>(AllEffects());
            effects.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
            var changed = new List<string>();
            foreach (var e in effects)
            {
                if (!Bake(e)) continue;
                AssetDatabase.SaveAssetIfDirty(e);
                changed.Add(e.Id);
            }
            if (changed.Count > 0) Debug.Log($"Effect reactions: updated {string.Join(", ", changed)} from their reactions.");
        }

        static int Depth(StatusEffectDefinition effect)
        {
            var depth = 0;
            for (var r = effect.reaction; r != null && depth <= MaxChainDepth; r = r.reaction) depth++;
            return depth;
        }

        static IEnumerable<StatusEffectDefinition> AllEffects()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(StatusEffectDefinition)))
            {
                var e = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (e != null) yield return e;
            }
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var path in imported)
            {
                if (!path.EndsWith(".asset") || AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(StatusEffectDefinition)) continue;
                EditorApplication.delayCall -= SyncAll;
                EditorApplication.delayCall += SyncAll;
                return;
            }
        }
    }
}
