using System;
using System.Collections.Generic;
using System.Globalization;
using MHK.Core;
using MHK.Modding;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Look of an info chip (MHKOnline.uss <c>.info-chip</c> variants).</summary>
    public enum InfoChipState
    {
        Normal,
        /// <summary>The setting is on and matters (accent).</summary>
        On,
        /// <summary>The setting is off: dimmed.</summary>
        Off,
        Good,
        Bad,
    }

    /// <summary>
    /// Compact icon + short label chips that summarize settings and states (anticheat, engine class, laps, items, AI,
    /// players) in the same look on every screen. Explanations go into the tooltip. Styles: MHKOnline.uss, family
    /// <c>.info-chips</c> (row container), <c>.info-chip</c>, <c>.info-chip-icon</c>, <c>.info-chip-label</c>, variants
    /// <c>.on</c> <c>.off</c> <c>.good</c> <c>.bad</c>, sizes <c>.big</c>, and <c>.dark</c> on dark plates (HUD).
    /// </summary>
    public static class InfoChips
    {
        public const string ContainerClass = "info-chips";
        public const string ChipClass = "info-chip";
        public const string MetadataClass = "metadata-chips";
        static readonly string[] StateClasses = { "", "on", "off", "good", "bad" };
        static readonly string[] MetadataSeparators = { "|", " + ", " \u00b7 " };

        public static void Clear(VisualElement parent)
        {
            if (parent is TextElement text) text.text = "";
            parent.Clear();
            parent.AddToClassList(ContainerClass);
            parent.AddToClassList(MetadataClass);
        }

        public static void Set(VisualElement parent, params string[] parts)
        {
            Clear(parent);
            foreach (var part in parts)
                if (!string.IsNullOrEmpty(part)) Add(parent, null, part);
            parent.SetVisible(parent.childCount > 0);
        }

        public static string[] FormatParts(string format, params object[] args)
        {
            var parts = format.Split(MetadataSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length; i++)
                parts[i] = string.Format(CultureInfo.CurrentCulture, parts[i].Trim(), args);
            return parts;
        }

        public static void SetFormat(VisualElement parent, string format, params object[] args) =>
            Set(parent, FormatParts(format, args));

        public static void AddFormat(VisualElement parent, string format, params object[] args)
        {
            foreach (var part in FormatParts(format, args))
                if (part.Length > 0) Add(parent, null, part);
        }

        public static IEnumerable<string> VariantLabels(TrackVariant variant)
        {
            if (variant == null) yield break;
            for (var i = 0; i < variant.Set.Modifiers.Count; i++)
            {
                var modifier = variant.Set.Modifiers[i];
                if (!modifier.IsCourse && variant.PickOf(i) != modifier.DefaultIndex)
                    yield return variant.OptionOf(i).DisplayName;
            }
        }

        public static void AddVariant(VisualElement parent, TrackVariant variant)
        {
            foreach (var label in VariantLabels(variant)) Add(parent, null, label);
        }

        public static void AddVariant(VisualElement parent, string trackId, string variantKey)
        {
            var track = GameRoot.Instance != null ? GameRoot.Instance.Content.Get<TrackDefinition>(trackId) : null;
            AddVariant(parent, track, variantKey);
        }

        static void AddVariant(VisualElement parent, TrackDefinition track, string variantKey)
        {
            if (string.IsNullOrEmpty(variantKey)) return;
            var variant = track != null ? TrackVariants.Resolve(track, variantKey) : null;
            if (variant != null) AddVariant(parent, variant);
            else if (TrackVariants.IsValidKey(variantKey))
            {
                foreach (var option in variantKey.Split(TrackVariants.Separator)) Add(parent, null, option);
            }
            else Add(parent, null, variantKey);
        }

        public static void AddSetup(VisualElement parent, string trackId, string variantKey, int laps, string lapsFormat)
        {
            var track = GameRoot.Instance != null ? GameRoot.Instance.Content.Get<TrackDefinition>(trackId) : null;
            AddVariant(parent, track, variantKey);
            if (track == null || track.defaultLaps != laps) AddFormat(parent, lapsFormat, laps);
        }

        public static void AddCup(VisualElement parent, GameSession session, string raceFormat)
        {
            AddFormat(parent, raceFormat, session.raceIndex + 1, session.trackIds.Count);
            var cup = GameRoot.Instance.Content.Get<CupDefinition>(session.cupId);
            if (cup != null) Add(parent, "emoji_events", cup.DisplayName);
        }

        /// <summary>
        /// Adds a chip with Material icon <paramref name="icon"/> (an <c>i-*</c> name, null = none) and
        /// <paramref name="text"/> (null or empty = icon only) to <paramref name="parent"/>.
        /// </summary>
        public static VisualElement Add(VisualElement parent, string icon, string text, string tooltip = null,
            InfoChipState state = InfoChipState.Normal)
        {
            var chip = new VisualElement { tooltip = tooltip ?? "" };
            chip.AddToClassList(ChipClass);
            if (state != InfoChipState.Normal) chip.AddToClassList(StateClasses[(int)state]);
            if (!string.IsNullOrEmpty(icon))
            {
                var i = new VisualElement { pickingMode = PickingMode.Ignore };
                i.AddToClassList("icon");
                i.AddToClassList("info-chip-icon");
                i.AddToClassList("i-" + icon);
                chip.Add(i);
            }
            if (!string.IsNullOrEmpty(text))
            {
                var l = new Label(text) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("info-chip-label");
                chip.Add(l);
            }
            else chip.AddToClassList("icon-only");
            // Tooltips need the pointer: chips without one let clicks through.
            chip.pickingMode = string.IsNullOrEmpty(tooltip) ? PickingMode.Ignore : PickingMode.Position;
            parent?.Add(chip);
            return chip;
        }
    }
}
