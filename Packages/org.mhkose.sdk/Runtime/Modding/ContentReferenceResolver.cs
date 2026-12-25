using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Points references between definitions at the loaded definition with the same id. Mod bundles contain copies of
    /// content from other packs, and this swaps the copies for the real thing.
    /// </summary>
    static partial class ContentReferenceResolver
    {
        [NoAutoStaticsCleanup] static readonly Dictionary<Type, FieldInfo[]> ReferenceFieldsByType = new();
        [NoAutoStaticsCleanup] static readonly List<Change> recorded = new();

        struct Change
        {
            public ContentDefinition def;
            public FieldInfo field;
            public int index;
            public ContentDefinition original;
        }

        sealed class Context
        {
            public ContentRegistry registry;
            public bool shared;
            public HashSet<string> ownPacks;
            public List<string> dropped;
        }

        /// <summary>
        /// Updates the references of a pack and returns how many changed. Set <paramref name="shared"/> for packs that aren't
        /// from a bundle, so <see cref="RestoreRecorded"/> can undo the changes. In bundles, references to content that isn't
        /// loaded are removed and their ids added to <paramref name="dropped"/>.
        /// </summary>
        public static int Resolve(ContentRegistry registry, ContentPack pack, bool shared, List<string> dropped)
        {
            var ctx = new Context { registry = registry, shared = shared, ownPacks = OwnPacks(registry.RootOf(pack) ?? pack), dropped = dropped };
            var remapped = 0;
            foreach (var def in pack.content)
            {
                if (def == null) continue;
                foreach (var f in ReferenceFields(def.GetType())) remapped += ResolveField(ctx, def, f);
            }
            return remapped;
        }

        /// <summary>Undoes the changes made to shared packs.</summary>
        public static void RestoreRecorded()
        {
            for (var i = recorded.Count - 1; i >= 0; i--)
            {
                var c = recorded[i];
                if (c.def == null) continue;
                if (c.index < 0) c.field.SetValue(c.def, c.original);
                else if (c.field.GetValue(c.def) is IList list && c.index < list.Count) list[c.index] = c.original;
            }
            recorded.Clear();
        }

        static HashSet<string> OwnPacks(ContentPack root)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in root.SelfAndIncluded()) ids.Add(p.packId);
            return ids;
        }

        static int ResolveField(Context ctx, ContentDefinition def, FieldInfo f)
        {
            var value = f.GetValue(def);
            if (value is ContentDefinition single)
            {
                var resolved = Registered(ctx, single);
                if (resolved == single) return 0;
                if (ctx.shared) recorded.Add(new Change { def = def, field = f, index = -1, original = single });
                if (resolved == null) def.RecordUnresolved(f.Name, new[] { single.Id });
                f.SetValue(def, resolved);
                return 1;
            }
            return value is IList list ? ResolveList(ctx, def, f, list) : 0;
        }

        /// <summary>Records the declared ids before the first entry is removed, because the list still holds all of them then.</summary>
        static int ResolveList(Context ctx, ContentDefinition def, FieldInfo f, IList list)
        {
            var remapped = 0;
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] is not ContentDefinition item) continue;
                var resolved = Registered(ctx, item);
                if (resolved == item) continue;
                remapped++;
                if (ctx.shared) recorded.Add(new Change { def = def, field = f, index = i, original = item });
                if (resolved == null && !def.TryGetUnresolved(f.Name, out _)) def.RecordUnresolved(f.Name, DeclaredIds(list));
                if (resolved == null && !list.IsFixedSize) list.RemoveAt(i);
                else list[i] = resolved;
            }
            return remapped;
        }

        static string[] DeclaredIds(IList list)
        {
            var ids = new string[list.Count];
            for (var i = 0; i < ids.Length; i++) ids[i] = list[i] is ContentDefinition d && d != null ? d.Id : null;
            return ids;
        }

        static ContentDefinition Registered(Context ctx, ContentDefinition d)
        {
            if (d == null) return null;
            var registered = ctx.registry.Get<ContentDefinition>(d.Id);
            if (registered != null) return registered.GetType() != d.GetType() ? d : registered;
            if (ctx.shared || d.OwnerPack != null || ctx.ownPacks.Contains(IdPack(d.Id))) return d;
            ctx.dropped?.Add(d.Id);
            return null;
        }

        static string IdPack(string id)
        {
            var dot = id.IndexOf('.');
            return dot > 0 ? id.Substring(0, dot) : id;
        }

        static FieldInfo[] ReferenceFields(Type type)
        {
            if (ReferenceFieldsByType.TryGetValue(type, out var fields)) return fields;
            var list = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(ScriptableObject); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (IsReferenceField(f)) list.Add(f);
            return ReferenceFieldsByType[type] = list.ToArray();
        }

        static bool IsReferenceField(FieldInfo f)
        {
            if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) return false;
            var ft = f.FieldType;
            var element = ft.IsArray ? ft.GetElementType()
                : ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(List<>) ? ft.GetGenericArguments()[0]
                : ft;
            return typeof(ContentDefinition).IsAssignableFrom(element);
        }
    }
}
