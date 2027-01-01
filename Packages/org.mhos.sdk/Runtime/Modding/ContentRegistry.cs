using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// All loaded content by id. Registering an id again replaces the earlier definition and keeps its place in the lists.
    /// </summary>
    public class ContentRegistry
    {
        readonly Dictionary<string, ContentDefinition> byId = new(StringComparer.OrdinalIgnoreCase);
        readonly List<ContentDefinition> ordered = new();
        readonly List<ContentPack> packs = new();
        readonly HashSet<ContentPack> roots = new();
        readonly Dictionary<ContentPack, ContentPack> rootOf = new();
        readonly Dictionary<Type, object> allByType = new();

        /// <summary>Every registered pack, including those inside other packs. Later packs have higher priority.</summary>
        public IReadOnlyList<ContentPack> Packs => packs;

        /// <summary>The winning definition of every id, hidden ones included.</summary>
        internal IReadOnlyList<ContentDefinition> Effective => ordered;

        /// <summary>Goes up whenever content is registered or cleared. Caches compare it.</summary>
        public int Version { get; private set; }

        /// <summary>Registers a mod and the packs it includes. Definitions belong to the included pack that lists them.</summary>
        public void RegisterRoot(ContentPack root)
        {
            if (root == null || !roots.Add(root)) return;
            foreach (var p in root.SelfAndIncluded()) Register(p, root);
        }

        /// <summary>The mod that <paramref name="pack"/> was registered with. Null for an unregistered pack.</summary>
        public ContentPack RootOf(ContentPack pack) => pack != null && rootOf.TryGetValue(pack, out var root) ? root : null;

        void Register(ContentPack pack, ContentPack root)
        {
            if (packs.Contains(pack)) return;
            packs.Add(pack);
            rootOf[pack] = root;
            allByType.Clear();
            Version++;
            foreach (var def in pack.content)
            {
                if (def == null) continue;
                if (byId.TryGetValue(def.Id, out var existing))
                {
                    if (existing.GetType() != def.GetType())
                    {
                        Debug.LogWarning($"[Content] '{def.Id}' of '{pack.packId}' is a {def.GetType().Name}, the loaded one a {existing.GetType().Name}: " +
                                         "a replacement must be the same kind of content, it is ignored.");
                        continue;
                    }
                    LogOverride(def.Id, existing.OwnerPack, RootOf(existing.OwnerPack), pack, root);
                    ordered[ordered.IndexOf(existing)] = def;
                }
                else
                {
                    ordered.Add(def);
                }
                def.OwnerPack = pack;
                byId[def.Id] = def;
            }
        }

        static void LogOverride(string id, ContentPack before, ContentPack beforeRoot, ContentPack pack, ContentPack root)
        {
            var beforeName = before != null ? before.packId : "?";
            if (beforeRoot == root)
                Debug.LogWarning($"[Content] '{id}' is defined twice in mod '{root.packId}' ('{beforeName}' and '{pack.packId}'): '{pack.packId}' wins.");
            else
                Debug.Log($"[Content] Override: mod '{root.packId}' replaces '{id}' of '{beforeName}'" +
                          (beforeRoot != null ? $" (mod '{beforeRoot.packId}', lower in the load order)." : "."));
        }

        public void Clear()
        {
            byId.Clear();
            ordered.Clear();
            packs.Clear();
            roots.Clear();
            rootOf.Clear();
            allByType.Clear();
            Version++;
        }

        public T Get<T>(string id) where T : ContentDefinition =>
            id != null && byId.TryGetValue(id, out var d) ? d as T : null;

        /// <summary>
        /// The kart with this id, or the character's default kart if it isn't loaded or the character can't race without a
        /// kart. Null when no kart is loaded.
        /// </summary>
        public KartDefinition ResolveKart(string kartId, CharacterDefinition character)
        {
            var kart = Get<KartDefinition>(kartId);
            if (kart != null && kart.IsNoKart && (character == null || !character.racesWithoutKart)) kart = null;
            return kart != null ? kart : DefaultKart(character);
        }

        /// <summary>
        /// The kart a character uses when none is picked. Falls back to a kart from the character's mod, then to any kart.
        /// Null when no kart is loaded.
        /// </summary>
        public KartDefinition DefaultKart(CharacterDefinition character)
        {
            if (character == null) return null;
            var own = character.defaultKart;
            if (own != null && Get<KartDefinition>(own.Id) == own) return own;
            if (character.racesWithoutKart) return Get<KartDefinition>(KartDefinition.NoKartId);
            var karts = All<KartDefinition>();
            var mod = RootOf(character.OwnerPack);
            foreach (var k in karts)
                if (mod != null && RootOf(k.OwnerPack) == mod) return k;
            return karts.Count > 0 ? karts[0] : null;
        }

        /// <summary>All definitions of a type except hidden ones. The list is cached and shared, so never modify it.</summary>
        public IReadOnlyList<T> All<T>() where T : ContentDefinition
        {
            if (allByType.TryGetValue(typeof(T), out var cached)) return (List<T>)cached;
            var list = new List<T>();
            for (var i = 0; i < ordered.Count; i++)
                if (ordered[i] is T d && !d.Hidden) list.Add(d);
            allByType[typeof(T)] = list;
            return list;
        }
    }
}
