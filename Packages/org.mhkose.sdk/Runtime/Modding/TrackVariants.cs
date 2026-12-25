using System;
using System.Collections.Generic;
using System.Text;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Finds the variants of a track, such as night or reverse. A variant key lists the options that differ from the track's
    /// defaults, so "" is the default variant.
    /// </summary>
    public static partial class TrackVariants
    {
        public const char Separator = '+';
        public const int MaxKeyLength = 128;
        public const int MaxKeyOptions = 8;
        public const int MaxOptionIdLength = 64;

        [AutoStaticsCleanup] static readonly Dictionary<TrackDefinition, TrackVariantSet> cache = new();
        [AutoStaticsCleanup] static ContentRegistry cacheRegistry;
        [AutoStaticsCleanup] static int cacheVersion = -1;

        public static TrackVariantSet Of(TrackDefinition track) => Of(track, GameRoot.Instance != null ? GameRoot.Instance.Content : null);

        /// <summary>Cached until the registry changes.</summary>
        public static TrackVariantSet Of(TrackDefinition track, ContentRegistry registry)
        {
            if (track == null) return null;
            if (registry != cacheRegistry || registry == null || registry.Version != cacheVersion)
            {
                cache.Clear();
                cacheRegistry = registry;
                cacheVersion = registry != null ? registry.Version : -1;
            }
            if (cache.TryGetValue(track, out var set)) return set;
            set = new TrackVariantSet(track, registry);
            cache[track] = set;
            return set;
        }

        /// <summary>Null if the key is malformed or names an option the track doesn't offer.</summary>
        public static TrackVariant Resolve(TrackDefinition track, string key) => Of(track)?.Resolve(key);

        /// <summary>
        /// Like <see cref="Resolve"/>, but switches an arena between its circuit and its battle layout to suit the mode. Races
        /// and records must use this one.
        /// </summary>
        public static TrackVariant ForMode(TrackDefinition track, string key, bool battle)
        {
            var set = Of(track);
            return set?.ForMode(set.Resolve(key), battle);
        }

        /// <summary>
        /// Overlays that lose to one from another pack for the same track and option. Online play treats those variants as
        /// modified content.
        /// </summary>
        public static List<(TrackOverlayDefinition replaced, TrackOverlayDefinition by)> ReplacedOverlays(ContentRegistry registry)
        {
            var result = new List<(TrackOverlayDefinition, TrackOverlayDefinition)>();
            if (registry == null) return result;
            var winners = new Dictionary<(string track, string option), (TrackOverlayDefinition overlay, int rank)>();
            var all = registry.All<TrackOverlayDefinition>();
            foreach (var overlay in all)
            {
                var pair = (overlay.trackId?.ToLowerInvariant() ?? "", overlay.optionId?.ToLowerInvariant() ?? "");
                var rank = TrackVariantSet.RankOf(registry, overlay);
                if (!winners.TryGetValue(pair, out var winner) || rank >= winner.rank) winners[pair] = (overlay, rank);
            }
            foreach (var overlay in all)
            {
                var pair = (overlay.trackId?.ToLowerInvariant() ?? "", overlay.optionId?.ToLowerInvariant() ?? "");
                var winner = winners[pair].overlay;
                if (winner != overlay && winner.OwnerPack != overlay.OwnerPack) result.Add((overlay, winner));
            }
            foreach (var pair in winners)
            {
                var overlay = pair.Value.overlay;
                if (!overlay.IsGlobal && winners.TryGetValue((TrackOverlayDefinition.AllTracks, pair.Key.option), out var global)
                    && global.overlay.OwnerPack != overlay.OwnerPack)
                    result.Add((global.overlay, overlay));
            }
            return result;
        }

        /// <summary>Checks the format of a variant key. The server has the same check, so change both together.</summary>
        public static bool IsValidKey(string key)
        {
            if (key == null) return false;
            if (key.Length == 0) return true;
            if (key.Length > MaxKeyLength) return false;
            var tokens = key.Split(Separator);
            if (tokens.Length > MaxKeyOptions) return false;
            for (var i = 0; i < tokens.Length; i++)
            {
                if (!IsValidOptionId(tokens[i])) return false;
                for (var j = 0; j < i; j++)
                    if (tokens[j] == tokens[i]) return false;
            }
            return true;
        }

        /// <summary>
        /// Checks that an id only has lowercase letters, digits, underscores, dots and hyphens. Keys are sent online and used in
        /// file names.
        /// </summary>
        public static bool IsValidOptionId(string id)
        {
            if (id.Length == 0 || id.Length > MaxOptionIdLength) return false;
            foreach (var c in id)
                if (!(c is >= 'a' and <= 'z' || c is >= '0' and <= '9' || c is '_' or '.' or '-'))
                    return false;
            return true;
        }
    }

    /// <summary>The options a track offers for one modifier.</summary>
    public sealed class TrackModifierChoice
    {
        public string ModifierId { get; }
        /// <summary>Null when no loaded pack defines the modifier.</summary>
        public TrackModifierDefinition Modifier { get; }
        /// <summary>One overlay per option, in the same order as <see cref="Options"/>.</summary>
        public IReadOnlyList<TrackOverlayDefinition> Overlays { get; }
        public IReadOnlyList<TrackOptionDefinition> Options { get; }
        public int DefaultIndex { get; }
        /// <summary>One of the options turns an arena into a circuit. The game mode picks the option in that case.</summary>
        public bool IsCourse => CircuitIndex >= 0;

        /// <summary>The player can choose between at least two options.</summary>
        public bool IsChoice => Overlays.Count > 1 && !IsCourse;

        internal int CircuitIndex { get; }
        internal int ArenaIndex { get; }

        public string DisplayName => Modifier != null ? Modifier.DisplayName : ModifierId;

        internal int Order => Modifier != null ? Modifier.order : int.MaxValue;

        internal TrackModifierChoice(string modifierId, TrackModifierDefinition modifier, List<TrackOverlayDefinition> overlays,
            List<TrackOptionDefinition> options, int defaultIndex)
        {
            ModifierId = modifierId;
            Modifier = modifier;
            Overlays = overlays;
            Options = options;
            DefaultIndex = defaultIndex;
            CircuitIndex = -1;
            ArenaIndex = -1;
            for (var i = 0; i < options.Count; i++)
            {
                if (options[i].rules.circuit) { if (CircuitIndex < 0) CircuitIndex = i; }
                else if (ArenaIndex < 0) ArenaIndex = i;
            }
            if (ArenaIndex < 0) ArenaIndex = defaultIndex;
        }

        /// <summary>Returns -1 if the track doesn't offer the option.</summary>
        public int IndexOf(string optionId)
        {
            for (var i = 0; i < Options.Count; i++)
                if (string.Equals(Options[i].Id, optionId, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
    }

    /// <summary>All modifiers and variants of a track. Get it from <see cref="TrackVariants.Of(TrackDefinition)"/>.</summary>
    public sealed class TrackVariantSet
    {
        readonly Dictionary<string, TrackVariant> byKey = new(StringComparer.Ordinal);

        public TrackDefinition Track { get; }
        /// <summary>Includes modifiers with a single option, whose rules always apply.</summary>
        public IReadOnlyList<TrackModifierChoice> Modifiers { get; }
        public TrackVariant Default { get; }
        /// <summary>The track is an arena that can be raced as a circuit.</summary>
        public bool OffersCircuit { get; }

        public bool HasChoices
        {
            get
            {
                foreach (var m in Modifiers)
                    if (m.IsChoice) return true;
                return false;
            }
        }

        internal TrackVariantSet(TrackDefinition track, ContentRegistry registry)
        {
            Track = track;
            Modifiers = Gather(track, registry);
            var defaults = new int[Modifiers.Count];
            for (var i = 0; i < defaults.Length; i++) defaults[i] = Modifiers[i].DefaultIndex;
            Default = Make(defaults);
            foreach (var m in Modifiers) OffersCircuit |= m.IsCourse;
        }

        /// <summary>
        /// Switches an arena to its battle layout for battles and to its circuit for every other mode. Other tracks come back
        /// unchanged.
        /// </summary>
        public TrackVariant ForMode(TrackVariant variant, bool battle)
        {
            if (variant == null || variant.Set != this) return variant;
            for (var m = 0; m < Modifiers.Count; m++)
                if (Modifiers[m].IsCourse) variant = With(variant, m, battle ? Modifiers[m].ArenaIndex : Modifiers[m].CircuitIndex);
            return variant;
        }

        /// <summary>
        /// Finds the variant for a key. An empty key gives <see cref="Default"/>. Null if the key is malformed, names an option
        /// the track doesn't offer or names two options of one modifier.
        /// </summary>
        public TrackVariant Resolve(string key)
        {
            if (string.IsNullOrEmpty(key)) return Default;
            if (byKey.TryGetValue(key, out var known)) return known;
            if (!TrackVariants.IsValidKey(key)) return null;
            var picks = DefaultPicks();
            var set = new bool[Modifiers.Count];
            foreach (var token in key.Split(TrackVariants.Separator))
            {
                var found = false;
                for (var m = 0; m < Modifiers.Count && !found; m++)
                {
                    var index = Modifiers[m].IndexOf(token);
                    if (index < 0) continue;
                    if (set[m]) return null;
                    set[m] = true;
                    picks[m] = index;
                    found = true;
                }
                if (!found) return null;
            }
            return Make(picks);
        }

        /// <summary>Returns the variant with one option changed.</summary>
        public TrackVariant With(TrackVariant variant, int modifierIndex, int optionIndex)
        {
            var picks = variant != null && variant.Set == this ? variant.Picks() : DefaultPicks();
            picks[modifierIndex] = Mathf.Clamp(optionIndex, 0, Modifiers[modifierIndex].Overlays.Count - 1);
            return Make(picks);
        }

        public TrackVariant Random(System.Random rng)
        {
            var picks = DefaultPicks();
            for (var i = 0; i < picks.Length; i++)
                if (Modifiers[i].IsChoice) picks[i] = rng.Next(Modifiers[i].Overlays.Count);
            return Make(picks);
        }

        int[] DefaultPicks()
        {
            var picks = new int[Modifiers.Count];
            for (var i = 0; i < picks.Length; i++) picks[i] = Modifiers[i].DefaultIndex;
            return picks;
        }

        TrackVariant Make(int[] picks)
        {
            var variant = new TrackVariant(this, picks);
            if (byKey.TryGetValue(variant.Key, out var known)) return known;
            byKey[variant.Key] = variant;
            return variant;
        }

        /// <summary>
        /// An overlay for this track wins over one for all tracks. Between two of the same kind, the pack registered last wins.
        /// </summary>
        static List<TrackModifierChoice> Gather(TrackDefinition track, ContentRegistry registry)
        {
            var result = new List<TrackModifierChoice>();
            if (registry == null) return result;
            var byOption = new Dictionary<string, (TrackOverlayDefinition overlay, TrackOptionDefinition option, int rank)>(StringComparer.OrdinalIgnoreCase);
            foreach (var overlay in registry.All<TrackOverlayDefinition>())
            {
                if (!overlay.IsGlobal && !string.Equals(overlay.trackId, track.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var option = registry.Get<TrackOptionDefinition>(overlay.optionId);
                if (option == null || string.IsNullOrEmpty(option.modifierId)) continue;
                if (!TrackVariants.IsValidOptionId(option.Id.ToLowerInvariant()))
                {
                    Debug.LogWarning($"[Content] Track option '{option.Id}' is not offered: its id must be 1 to " +
                                     $"{TrackVariants.MaxOptionIdLength} characters of a-z, 0-9, '_', '.' and '-'.");
                    continue;
                }
                var rank = RankOf(registry, overlay);
                if (byOption.TryGetValue(option.Id, out var existing)
                    && (existing.overlay.IsGlobal != overlay.IsGlobal ? overlay.IsGlobal : existing.rank > rank)) continue;
                byOption[option.Id] = (overlay, option, rank);
            }
            var byModifier = new Dictionary<string, List<(TrackOverlayDefinition overlay, TrackOptionDefinition option, int rank)>>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in byOption.Values)
            {
                if (!byModifier.TryGetValue(entry.option.modifierId, out var list)) byModifier[entry.option.modifierId] = list = new();
                list.Add(entry);
            }
            foreach (var pair in byModifier)
            {
                var list = pair.Value;
                list.Sort((a, b) => a.option.order != b.option.order
                    ? a.option.order.CompareTo(b.option.order)
                    : string.Compare(a.option.Id, b.option.Id, StringComparison.OrdinalIgnoreCase));
                var overlays = new List<TrackOverlayDefinition>(list.Count);
                var options = new List<TrackOptionDefinition>(list.Count);
                int defaultIndex = 0, defaultRank = int.MinValue;
                for (var i = 0; i < list.Count; i++)
                {
                    overlays.Add(list[i].overlay);
                    options.Add(list[i].option);
                    if (list[i].overlay.isDefault && list[i].rank >= defaultRank)
                    {
                        defaultIndex = i;
                        defaultRank = list[i].rank;
                    }
                }
                result.Add(new TrackModifierChoice(pair.Key, registry.Get<TrackModifierDefinition>(pair.Key), overlays, options, defaultIndex));
            }
            result.Sort((a, b) => a.Order != b.Order
                ? a.Order.CompareTo(b.Order)
                : string.Compare(a.ModifierId, b.ModifierId, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        internal static int RankOf(ContentRegistry registry, ContentDefinition def)
        {
            var packs = registry.Packs;
            for (var i = 0; i < packs.Count; i++)
                if (packs[i] == def.OwnerPack) return i;
            return -1;
        }
    }

    /// <summary>
    /// A track with one option chosen for each modifier. Equal variants of a set are the same object.
    /// </summary>
    public sealed class TrackVariant
    {
        readonly int[] picks;
        readonly TrackOverlayDefinition[] selected;

        public TrackVariantSet Set { get; }
        public TrackDefinition Track => Set.Track;
        /// <summary>Lowercase ids of the options that differ from the track's defaults, "" for the default variant.</summary>
        public string Key { get; }
        /// <summary>The overlay of each selected option, in the order of the modifiers.</summary>
        public IReadOnlyList<TrackOverlayDefinition> Selected => selected;
        /// <summary>The rules of all selected options combined.</summary>
        public TrackOptionRules Rules { get; }
        /// <summary>
        /// Goes up with the content version of the track or a selected overlay. Records only count for the version they were set in.
        /// </summary>
        public int ContentVersion { get; }
        /// <summary>This is the variant races use when no options are picked.</summary>
        public bool IsRaceDefault => this == Set.ForMode(Set.Default, false);
        public bool Reverse => Rules.reverse;
        public bool Mirror => Rules.mirror;
        public bool Headlights => Rules.headlights;
        public bool LightsUp => Rules.lightsUp;
        public float OutdoorGrip => Rules.outdoorGrip;
        public float Wetness => Rules.wetness;

        internal TrackVariant(TrackVariantSet set, int[] picks)
        {
            Set = set;
            this.picks = picks;
            var modifiers = set.Modifiers;
            selected = new TrackOverlayDefinition[modifiers.Count];
            Rules = new TrackOptionRules();
            var key = new StringBuilder();
            var version = set.Track.contentVersion;
            var lit = false;
            for (var i = 0; i < modifiers.Count; i++)
            {
                var m = modifiers[i];
                selected[i] = m.Overlays[picks[i]];
                Rules.Combine(m.Options[picks[i]].rules);
                lit |= selected[i].noHeadlights;
                version += Mathf.Max(1, selected[i].contentVersion) - 1;
                if (picks[i] == m.DefaultIndex) continue;
                if (key.Length > 0) key.Append(TrackVariants.Separator);
                key.Append(m.Options[picks[i]].Id.ToLowerInvariant());
            }
            if (lit) Rules.headlights = false;
            Key = key.ToString();
            ContentVersion = version;
        }

        internal int[] Picks() => (int[])picks.Clone();

        /// <summary>Index of the selected option in the modifier's <see cref="TrackModifierChoice.Options"/>.</summary>
        public int PickOf(int modifierIndex) => picks[modifierIndex];

        public TrackOptionDefinition OptionOf(int modifierIndex) => Set.Modifiers[modifierIndex].Options[picks[modifierIndex]];

        public bool Has(string optionId)
        {
            for (var i = 0; i < picks.Length; i++)
                if (string.Equals(OptionOf(i).Id, optionId, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// Menu names of the options that differ from the track's defaults, "" for the default variant. Leaves out the choice
        /// between circuit and arena.
        /// </summary>
        public string Label(string separator = " · ")
        {
            var sb = new StringBuilder();
            for (var i = 0; i < picks.Length; i++)
            {
                if (picks[i] == Set.Modifiers[i].DefaultIndex || Set.Modifiers[i].IsCourse) continue;
                if (sb.Length > 0) sb.Append(separator);
                sb.Append(OptionOf(i).DisplayName);
            }
            return sb.ToString();
        }

        public override string ToString() => $"{Track.Id}[{Key}]";
    }
}
