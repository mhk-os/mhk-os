using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MHK.Achievements
{
    /// <summary>An achievement as the menus show it. It is updated in place, so listen to <see cref="Achievements.Changed"/>.</summary>
    public sealed class AchievementView
    {
        public const string DefaultIconName = "emoji_events";

        internal AchievementView(AchievementDefinition definition, HashSet<string> items)
        {
            Definition = definition;
            Items = items;
        }

        internal AchievementDefinition Definition { get; }
        /// <summary>Null unless the achievement is a Collection.</summary>
        internal HashSet<string> Items { get; }

        public string Id => Definition.Id;
        public string Title => Definition.DisplayName;
        /// <summary>Empty for a secret achievement.</summary>
        public string Description => Secret ? "" : Definition.description;
        /// <summary>When null, <see cref="IconName"/> is shown.</summary>
        public Texture2D Icon => Definition.Icon;
        public string IconName => string.IsNullOrEmpty(Definition.iconName) ? DefaultIconName : Definition.iconName;
        public bool Secret => Definition.secret;
        public bool Unlocked { get; private set; }
        /// <summary>Local time. Only valid once unlocked.</summary>
        public DateTime UnlockedAt { get; private set; }
        /// <summary>Never higher than the target.</summary>
        public long Current { get; private set; }
        public long Target { get; private set; }
        /// <summary>0 to 1.</summary>
        public float Progress { get; private set; }
        /// <summary>For example "12.4 / 100 km".</summary>
        public string ProgressText { get; private set; } = "";
        /// <summary>Share of online players who unlocked it from 0 to 1. Null when unknown.</summary>
        public float? PlayerShare { get; private set; }

        internal void Set(long current, long target, long unlockedAtMs, float? share)
        {
            Unlocked = unlockedAtMs >= 0;
            UnlockedAt = Unlocked ? DateTimeOffset.FromUnixTimeMilliseconds(unlockedAtMs).LocalDateTime : default;
            Target = target;
            Current = Unlocked ? target : Math.Min(current, target);
            Progress = Unlocked ? 1f : target > 0 ? Mathf.Clamp01(Current / (float)target) : 0f;
            var unit = string.IsNullOrEmpty(Definition.unit) ? "" : " " + Definition.unit;
            ProgressText = $"{Format(Current)} / {Format(Target)}{unit}";
            PlayerShare = share;
        }

        internal void SetShare(float? share) => PlayerShare = share;

        /// <summary>Rounds down so that the goal never shows as reached too early.</summary>
        string Format(long value)
        {
            var scale = Definition.displayScale;
            if (scale == 1f || scale <= 0f) return value.ToString(CultureInfo.InvariantCulture);
            return (Math.Floor(value * (double)scale * 10.0) / 10.0).ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
