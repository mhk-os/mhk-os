using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Achievements;
using MHK.Editor.Tracks;
using MHK.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Pre-build checks of a mod pack: pack id set and free, definition ids namespaced, track scenes present, track overlays
    /// naming a known track and option with an overlay scene rooted in a TrackOverlay, cup variant keys made of known
    /// options. The game's and the base content's ids come from the project and from the SDK's <see cref="CoreIndex"/>
    /// (mod projects).
    /// </summary>
    public static class ModPackValidator
    {
        /// <summary>Track scenes and track overlay scenes of a pack and the packs it includes (the pack's scene bundle).</summary>
        public static string[] Scenes(ContentPack p)
        {
            var packs = p.SelfAndIncluded().ToList();
            return packs.SelectMany(x => x.GetAll<TrackDefinition>()).Select(t => t.scene)
                .Concat(packs.SelectMany(x => x.GetAll<TrackOverlayDefinition>()).Select(o => o.scene))
                .Where(s => s.IsSet).Select(s => s.Path).Distinct().ToArray();
        }

        /// <summary>Logs the errors that break the mod (then returns false) and warnings.</summary>
        public static bool Check(ContentPack root)
        {
            if (string.IsNullOrWhiteSpace(root.packId))
            {
                Debug.LogError($"[Mods] {AssetDatabase.GetAssetPath(root)}: the pack has no packId.", root);
                return false;
            }
            var builtin = ContentPackAssets.BuiltinPacks();
            if (builtin.Contains(root))
            {
                Debug.LogError($"[Mods] '{root.packId}' is compiled into the game, it is not a mod.", root);
                return false;
            }
            var others = builtin.Concat(ContentPackAssets.ShippedPacks().Where(p => p != root).SelectMany(p => p.SelfAndIncluded())).ToList();
            var index = CoreIndex.Load();
            var otherIds = new HashSet<string>(others.SelectMany(p => p.content).Where(d => d != null).Select(d => d.Id).Concat(index.Ids(root.packId)));
            var otherPackIds = new HashSet<string>(others.Select(p => p.packId).Concat(index.PackIds(root.packId)));
            var known = new KnownIds(index);
            var ok = true;
            foreach (var pack in root.SelfAndIncluded())
            {
                if (otherPackIds.Contains(pack.packId))
                {
                    Debug.LogError($"[Mods] Pack id '{pack.packId}' is taken by the game or a shipped mod.", pack);
                    ok = false;
                }
                foreach (var def in pack.content) ok &= CheckDefinition(pack, def, otherIds, known);
            }
            return ok;
        }

        static bool CheckDefinition(ContentPack pack, ContentDefinition def, HashSet<string> otherIds, KnownIds known)
        {
            if (def == null)
            {
                Debug.LogError($"[Mods] '{pack.packId}': empty entry in the content list. Remove it: the game does not load a mod with an empty " +
                               "entry (it looks like content whose script is missing).", pack);
                return false;
            }
            if (!def.Id.StartsWith(pack.packId + ".") && !otherIds.Contains(def.Id))
                Debug.LogWarning($"[Mods] '{def.Id}' ({AssetDatabase.GetAssetPath(def)}) is not namespaced '{pack.packId}.<name>': ids are global, " +
                                 "so it may collide with other mods. Reuse a base content id only to override that content on purpose.", def);
            else if (otherIds.Contains(def.Id))
                Debug.Log($"[Mods] '{pack.packId}' replaces '{def.Id}' of the game or the base content while it is higher in the load order " +
                          "(a higher loadOrder places it higher by default).", def);
            return def switch
            {
                TrackDefinition t => CheckTrack(t),
                TrackOverlayDefinition o => CheckOverlay(o, known),
                CupDefinition c => CheckCup(c, known),
                StatusEffectDefinition e => CheckEffect(e),
                CosmeticDefinition c => CheckCosmetic(c, known),
                _ => true,
            };
        }

        static bool CheckTrack(TrackDefinition t)
        {
            if (t.scene.IsSet) return true;
            Debug.LogError($"[Mods] Track '{t.Id}' has no scene.", t);
            return false;
        }

        // A cosmetic needs a model. Its achievement may come from another mod, so an unknown one only warns.
        static bool CheckCosmetic(CosmeticDefinition c, KnownIds known)
        {
            if (c.prefab == null)
            {
                Debug.LogError($"[Mods] Cosmetic '{c.Id}' has no model (prefab).", c);
                return false;
            }
            if (!c.UnlockedByDefault && !known.Has<AchievementDefinition>(c.unlockAchievement))
                Debug.LogWarning($"[Mods] Cosmetic '{c.Id}' is unlocked by '{c.unlockAchievement}', which is no achievement of the project or " +
                                 "the base content. It stays locked while that achievement is neither unlocked nor loaded.", c);
            return true;
        }

        // A driver shown knocked out never drives on, so the game holds such a kart whatever freezeKart says.
        static bool CheckEffect(StatusEffectDefinition e)
        {
            if (e.HoldsKart && !e.freezeKart)
                Debug.LogWarning($"[Mods] Effect '{e.Id}' plays the knock-out animation {e.characterAnimation} without freezeKart. The game " +
                                 "stops the kart while it runs. Base it on core.reaction.blast, flatten or fall, or pick a driving " +
                                 "animation such as Shake or Dizzy for a kart that moves on.", e);
            return true;
        }

        static bool CheckOverlay(TrackOverlayDefinition o, KnownIds known)
        {
            var ok = true;
            if (!o.IsGlobal && !known.Has<TrackDefinition>(o.trackId))
            {
                Debug.LogError($"[Mods] Track overlay '{o.Id}': no track '{o.trackId}' in the project or the base content.", o);
                ok = false;
            }
            if (!known.Has<TrackOptionDefinition>(o.optionId))
            {
                Debug.LogError($"[Mods] Track overlay '{o.Id}': no track option '{o.optionId}' in the project or the base content.", o);
                ok = false;
            }
            if (!o.scene.IsSet) return ok;
            if (o.IsGlobal)
            {
                Debug.LogError($"[Mods] Global track overlay '{o.Id}' cannot load a track-specific scene.", o);
                return false;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(o.scene.Path) == null)
            {
                Debug.LogError($"[Mods] Track overlay '{o.Id}': its scene {o.scene.Path} is missing.", o);
                return false;
            }
            var rooted = TrackScenes.WithAdditive(o.scene.Path, scene => TrackSceneLayout.FindOverlay(scene) != null, SceneSave.Never);
            if (rooted) return ok;
            Debug.LogError($"[Mods] Track overlay '{o.Id}': the root of its scene {o.scene.Path} has no TrackOverlay.", o);
            return false;
        }

        // Each race's variant key: well-formed and made of known options. Whether its track offers them is checked in game
        // (an unknown option races the default variant).
        static bool CheckCup(CupDefinition c, KnownIds known)
        {
            var ok = true;
            if (c.variants.Count > c.tracks.Count)
                Debug.LogWarning($"[Mods] Cup '{c.Id}' has {c.variants.Count} variant keys for {c.tracks.Count} tracks: the extra ones are ignored.", c);
            for (var i = 0; i < c.variants.Count; i++)
            {
                var key = c.VariantKeyAt(i);
                if (!TrackVariants.IsValidKey(key))
                {
                    Debug.LogError($"[Mods] Cup '{c.Id}', race {i + 1}: variant key '{key}' must be lowercase option ids joined by " +
                                   $"'{TrackVariants.Separator}' (e.g. core.clear).", c);
                    ok = false;
                    continue;
                }
                if (key.Length == 0) continue;
                foreach (var option in key.Split(TrackVariants.Separator))
                {
                    if (known.Has<TrackOptionDefinition>(option)) continue;
                    Debug.LogError($"[Mods] Cup '{c.Id}', race {i + 1}: no track option '{option}' in the project or the base content.", c);
                    ok = false;
                }
            }
            return ok;
        }

        // Ids of the project's definition assets and of the base content's definitions, by definition type.
        sealed class KnownIds
        {
            readonly Dictionary<Type, HashSet<string>> byType = new();
            readonly CoreIndex index;

            public KnownIds(CoreIndex index) => this.index = index;

            public bool Has<T>(string id) where T : ContentDefinition
            {
                if (string.IsNullOrEmpty(id)) return false;
                if (!byType.TryGetValue(typeof(T), out var ids))
                    byType[typeof(T)] = ids = new HashSet<string>(EditorAssets.FindAll<T>().Select(d => d.Id)
                        .Concat(index.definitions.Where(d => d.type == typeof(T).FullName).Select(d => d.id)), StringComparer.OrdinalIgnoreCase);
                return ids.Contains(id);
            }
        }
    }
}
