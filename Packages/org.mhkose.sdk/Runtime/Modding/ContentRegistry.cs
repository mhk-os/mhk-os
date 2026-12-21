using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Runtime index of all registered content. Lookups by id are O(1), lists preserve registration order (from the
    /// bottom of the mod load order up, then order inside the pack). A later registration replaces the definition with
    /// the same id in place, so lists show the replacement once where the original was.
    /// </summary>
    public class ContentRegistry
    {
        readonly Dictionary<string, ContentDefinition> byId = new(StringComparer.OrdinalIgnoreCase);
        readonly List<ContentDefinition> ordered = new();
        readonly List<ContentPack> packs = new();
        readonly HashSet<ContentPack> roots = new();
        readonly Dictionary<ContentPack, ContentPack> rootOf = new();
        readonly Dictionary<Type, object> allByType = new();

        /// <summary>Every registered pack, including packs bundled inside other packs.</summary>
        public IReadOnlyList<ContentPack> Packs => packs;

        /// <summary>One winning definition per id, including hidden definitions referenced by other content.</summary>
        internal IReadOnlyList<ContentDefinition> Effective => ordered;

        /// <summary>Changes whenever registrations change (caches keyed by content compare it).</summary>
        public int Version { get; private set; }

        /// <summary>Registers a mod and everything it includes (included packs own their definitions).</summary>
        public void RegisterRoot(ContentPack root)
        {
            if (root == null || !roots.Add(root)) return;
            foreach (var p in root.SelfAndIncluded()) Register(p, root);
        }

        /// <summary>
        /// The top-level pack (mod) that registered <paramref name="pack"/>: the pack itself or the one that includes it
        /// (the core game for its original games). Null for an unregistered pack.
        /// </summary>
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

        // Replacing an id of a mod lower in the load order is a feature. The same id twice in one mod is not.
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
        /// The kart <paramref name="kartId"/>, else the default kart of <paramref name="character"/>
        /// (<see cref="DefaultKart"/>), null if neither exists. The No kart counts only for a driver that races without a
        /// kart, others get their default kart instead.
        /// </summary>
        public KartDefinition ResolveKart(string kartId, CharacterDefinition character)
        {
            var kart = Get<KartDefinition>(kartId);
            if (kart != null && kart.IsNoKart && (character == null || !character.racesWithoutKart)) kart = null;
            return kart != null ? kart : DefaultKart(character);
        }

        /// <summary>
        /// The kart <paramref name="character"/> races on when nothing else is picked. That is its default kart while a
        /// loaded pack registers it, else the No kart for a driver that races without a kart, else the first kart of the
        /// driver's own mod, else the first kart. Null when no kart is loaded.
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

        /// <summary>
        /// All registered, non-hidden definitions of a type. The list is cached (per-frame callers such as the HUD
        /// roulette allocate nothing) and shared between callers: never cast it back and modify it.
        /// </summary>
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
