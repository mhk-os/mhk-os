using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using MHK.Core;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>Lists the gameplay content of each loaded pack for the server, and tells which content a lobby can use.</summary>
    public static partial class ContentManifests
    {
        /// <summary>Id of the game's own pack, whose content every lobby can use.</summary>
        public const string GamePackId = "game";

        [AutoStaticsCleanup] static ContentRegistry builtFor;
        [AutoStaticsCleanup] static int builtVersion = -1;
        [AutoStaticsCleanup] static List<PackManifest> built = new();
        [AutoStaticsCleanup] static string problem;
        public static string Problem => problem;

        /// <summary>Builds the manifests and keeps them until the content changes. <see cref="Problem"/> holds the first error, null if there is none.</summary>
        public static IReadOnlyList<PackManifest> Build(ContentRegistry registry)
        {
            if (registry == builtFor && registry.Version == builtVersion) return built;
            var byPack = new Dictionary<string, PackManifest>(StringComparer.OrdinalIgnoreCase);
            var list = new List<PackManifest>();
            problem = null;
            var authored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ContentPack previousRoot = null;
            var visited = new Dictionary<ContentPack, bool>();
            foreach (var pack in registry.Packs)
            {
                if (pack == null) continue;
                if (!IsPackId(pack.packId))
                {
                    problem ??= $"Invalid pack ID: {pack.packId}. Use only letters, numbers, underscores and hyphens.";
                    continue;
                }
                if (byPack.ContainsKey(pack.packId))
                {
                    problem ??= $"Two packs use the ID {pack.packId}. Disable one in Mods.";
                    continue;
                }
                var manifest = new PackManifest { packId = pack.packId.ToLowerInvariant(), rulesVersion = RulesVersion.Current };
                byPack.Add(pack.packId, manifest);
                list.Add(manifest);
                var root = registry.RootOf(pack) ?? pack;
                manifest.commit = manifest.packId == GamePackId ? BuildInfo.Commit
                    : string.IsNullOrEmpty(pack.version) ? root.version : pack.version;
                var meta = manifest.gameplay;
                meta.packId = manifest.packId;
                meta.commit = LobbyWire.Clip(manifest.commit, LobbyLimits.Commit);
                meta.version = pack.gameplayVersion;
                if (manifest.packId == GamePackId) meta.release = LobbyWire.Clip(Application.version, LobbyLimits.Release);
                else if (GameRoot.Instance != null && GameRoot.Instance.Content == registry)
                    foreach (var source in ModSources.All)
                        if (source.kind == ModSources.Kind.Mod && string.Equals(root.packId, source.packId, StringComparison.OrdinalIgnoreCase))
                            meta.release = LobbyWire.Clip(source.installedTag, LobbyLimits.Release);
                if (pack.includes.Count != 0 && IncludesCycle(pack, visited))
                    problem ??= $"{pack.packId} includes itself through its bundled packs.";
                if (pack.gameplayDependencies != null)
                    foreach (var dep in pack.gameplayDependencies)
                    {
                        if (!IsPackId(dep.packId) || dep.version < 1 || meta.requires.Count >= LobbyLimits.AnnouncedPacks)
                        {
                            problem ??= $"Invalid dependency in {pack.packId}: {dep.packId} @ {dep.version}.";
                            break;
                        }
                        meta.requires.Add(new GameplayDependency { packId = dep.packId.ToLowerInvariant(), version = dep.version });
                    }
                meta.requires.Sort((a, b) => string.CompareOrdinal(a.packId, b.packId));
                if (previousRoot != root)
                {
                    authored.Clear();
                    slots.Clear();
                    previousRoot = root;
                }
                foreach (var def in pack.content)
                {
                    if (def == null || KindOf(registry, def) == null) continue;
                    manifest.hasGameplay = true;
                    if (!authored.Add(def.Id)) problem ??= $"{root.packId} defines {def.Id} twice.";
                    if (def is TrackOverlayDefinition overlay && !slots.Add($"{overlay.trackId}/{overlay.optionId}"))
                        problem ??= $"{pack.packId} has two overlays for {overlay.trackId} with {overlay.optionId}.";
                    if (registry.Get<ContentDefinition>(def.Id) is ContentDefinition winner && winner != def && KindOf(registry, winner) != KindOf(registry, def))
                        problem ??= $"Disable {winner.OwnerPackId}. It changes the type of {def.Id}.";
                }
            }
            foreach (var def in registry.Effective)
            {
                if (!byPack.TryGetValue(def.OwnerPackId ?? "", out var manifest)) continue;
                var kind = KindOf(registry, def);
                if (kind == null) continue;
                if (!IsContentId(def.Id))
                {
                    problem ??= $"Invalid item ID {def.Id} in {manifest.packId}.";
                    continue;
                }
                manifest.items.Add(new ManifestItem(kind.Value, def.Id.ToLowerInvariant(), VersionOf(def)));
                if (def is not TrackDefinition track) continue;
                foreach (var choice in TrackVariants.Of(track, registry).Modifiers)
                    for (var i = 0; i < choice.Overlays.Count; i++)
                    {
                        var overlay = choice.Overlays[i];
                        if (overlay == null || !byPack.TryGetValue(overlay.OwnerPackId, out var owner)) continue;
                        if (!IsContentId(overlay.Id) || !IsContentId(choice.Options[i].Id)) continue;
                        var bindings = owner.gameplay.bindings;
                        if (bindings.Count >= LobbyLimits.ManifestItems) problem ??= $"Too many track options in {owner.packId}.";
                        else bindings.Add((track.Id.ToLowerInvariant(), choice.Options[i].Id.ToLowerInvariant(), overlay.Id.ToLowerInvariant(), i == choice.DefaultIndex));
                    }
            }

            list.Sort((a, b) =>
            {
                if (a.packId == GamePackId || b.packId == GamePackId) return (b.packId == GamePackId).CompareTo(a.packId == GamePackId);
                var empty = b.hasGameplay.CompareTo(a.hasGameplay);
                return empty != 0 ? empty : string.CompareOrdinal(a.packId, b.packId);
            });
            if (list.Count > LobbyLimits.AnnouncedPacks)
            {
                if (list[LobbyLimits.AnnouncedPacks].hasGameplay) problem ??= $"Enable at most {LobbyLimits.AnnouncedPacks} gameplay packs.";
                list.RemoveRange(LobbyLimits.AnnouncedPacks, list.Count - LobbyLimits.AnnouncedPacks);
            }
            using var sha = SHA256.Create();
            var writer = new WireWriter();
            foreach (var m in list)
            {
                m.items.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
                m.gameplay.bindings.Sort((a, b) => a.track != b.track ? string.CompareOrdinal(a.track, b.track) : string.CompareOrdinal(a.option, b.option));
                if (m.items.Count > LobbyLimits.ManifestItems)
                {
                    problem ??= $"Too many gameplay items in {m.packId}.";
                    m.items.RemoveRange(LobbyLimits.ManifestItems, m.items.Count - LobbyLimits.ManifestItems);
                }
                m.commit = CacheKey(m, writer, sha);
            }
            built = list;
            builtFor = registry;
            builtVersion = registry.Version;
            return built;
        }

        static bool IncludesCycle(ContentPack pack, Dictionary<ContentPack, bool> visited)
        {
            if (visited.TryGetValue(pack, out var onPath)) return onPath;
            visited.Add(pack, true);
            foreach (var child in pack.includes)
                if (child != null && IncludesCycle(child, visited)) return true;
            visited[pack] = false;
            return false;
        }

        /// <summary>The server checks the first digest against the items. The second one tells apart builds with the same items.</summary>
        static string CacheKey(PackManifest manifest, WireWriter writer, SHA256 sha)
        {
            writer.Clear();
            manifest.WriteItems(writer);
            var digest = sha.ComputeHash(writer.RawBuffer, 0, writer.Length);
            var key = new StringBuilder("m1:", LobbyLimits.Commit);
            const string hex = "0123456789abcdef";
            for (var i = 0; i < 8; i++) key.Append(hex[digest[i] >> 4]).Append(hex[digest[i] & 15]);
            key.Append(':');
            writer.Clear();
            manifest.gameplay.Write(writer);
            var build = sha.ComputeHash(writer.RawBuffer, 0, writer.Length);
            for (var i = 0; i < 10; i++) key.Append(hex[build[i] >> 4]).Append(hex[build[i] & 15]);
            return key.ToString();
        }

        /// <summary>Returns null for definitions that are not gameplay content.</summary>
        public static ContentKind? KindOf(ContentRegistry registry, ContentDefinition d) => d switch
        {
            TrackDefinition t => !t.HostsBattles ? ContentKind.RaceTrack
                : (TrackVariants.Of(t, registry)?.OffersCircuit ?? false) ? ContentKind.RaceableArena : ContentKind.Arena,
            KartDefinition => ContentKind.Kart,
            CharacterDefinition => ContentKind.Character,
            PowerupDefinition => ContentKind.Powerup,
            StatusEffectDefinition => ContentKind.StatusEffect,
            CupDefinition => ContentKind.Cup,
            TrackOverlayDefinition => ContentKind.Overlay,
            TrackOptionDefinition => ContentKind.Option,
            TrackModifierDefinition => ContentKind.Modifier,
            _ => null,
        };

        /// <summary>Returns the content version, 0 for kinds that have none.</summary>
        public static int VersionOf(ContentDefinition d) => d switch
        {
            TrackDefinition t => t.contentVersion,
            KartDefinition k => k.contentVersion,
            TrackOverlayDefinition o => o.contentVersion,
            _ => 0,
        };

        /// <summary>Whether the server accepts this content id. It allows ASCII letters, digits, dots, hyphens and underscores.</summary>
        public static bool IsContentId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > LobbyLimits.ContentId) return false;
            foreach (var c in id)
                if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '.' or '-')) return false;
            return true;
        }

        /// <summary>Whether the server accepts this pack id. It can't contain a dot.</summary>
        public static bool IsPackId(string id) => IsContentId(id) && id.Length <= LobbyLimits.PackId && id.IndexOf('.') < 0;

        /// <summary>Returns the pack id in front of the first dot of a content id, empty if there is none.</summary>
        public static string PackOf(string id)
        {
            var dot = id?.IndexOf('.') ?? -1;
            return dot > 0 ? id.Substring(0, dot) : "";
        }

        /// <summary>
        /// Whether a lobby with these packs can use the definition. Its id has to belong to one of them or to the game. A
        /// definition that another mod replaces does not count.
        /// </summary>
        public static bool IsLobbyContent(ContentRegistry registry, ContentDefinition d, IReadOnlyList<string> lobbyPacks)
        {
            if (d == null || registry.Get<ContentDefinition>(d.Id) != d || !IsContentId(d.Id)) return false;
            var pack = PackOf(d.Id);
            if (pack.Length == 0) return false;
            return string.Equals(pack, GamePackId, StringComparison.OrdinalIgnoreCase) || Contains(lobbyPacks, pack);
        }

        /// <summary>Lists the content a lobby can use in menu order, without hidden definitions.</summary>
        public static List<T> LobbyContent<T>(ContentRegistry registry, IReadOnlyList<string> lobbyPacks) where T : ContentDefinition
        {
            var list = new List<T>();
            foreach (var d in registry.All<T>())
                if (IsLobbyContent(registry, d, lobbyPacks)) list.Add(d);
            return list;
        }

        /// <summary>Returns the id of the pack that replaces this content, null if none does.</summary>
        public static string OverriddenBy(ContentRegistry registry, string id)
        {
            var effective = string.IsNullOrEmpty(id) ? null : registry.Get<ContentDefinition>(id);
            if (effective == null || effective.OwnerPackId.Length == 0
                || string.Equals(effective.OwnerPackId, PackOf(id), StringComparison.OrdinalIgnoreCase)) return null;
            return effective.OwnerPackId;
        }

        static bool Contains(IReadOnlyList<string> list, string id)
        {
            if (list == null) return false;
            for (var i = 0; i < list.Count; i++)
                if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
