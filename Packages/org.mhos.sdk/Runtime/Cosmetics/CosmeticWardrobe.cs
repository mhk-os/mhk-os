using System;
using System.Collections.Generic;
using MHK.Achievements;
using MHK.Core;
using MHK.Modding;
using UnityEngine;

namespace MHK.Cosmetics
{
    /// <summary>
    /// What the player wears, stored in the settings. Cosmetics that are locked or not loaded stay in the settings but are
    /// ignored.
    /// </summary>
    public static class CosmeticWardrobe
    {
        static readonly Color32[] Base =
        {
            new(245, 245, 245, 255), new(40, 40, 44, 255), new(140, 144, 150, 255), new(220, 38, 38, 255),
            new(249, 115, 22, 255), new(250, 204, 21, 255), new(34, 197, 94, 255), new(20, 184, 166, 255),
            new(37, 99, 235, 255), new(147, 51, 234, 255), new(236, 72, 153, 255), new(133, 77, 39, 255),
        };
        const string CapeId = "game.cosmetic.cape", TopHatId = "game.cosmetic.top_hat";
        const byte WhiteMin = 225;

        /// <summary>The colours offered for every tintable cosmetic.</summary>
        public static IReadOnlyList<Color32> BaseColors => Base;

        public static bool IsUnlocked(CosmeticDefinition cosmetic) =>
            cosmetic != null && (cosmetic.UnlockedByDefault || Achievements.Achievements.IsUnlocked(cosmetic.unlockAchievement));

        /// <summary>The achievement that unlocks a cosmetic. Null if it needs none or the achievement isn't loaded.</summary>
        public static AchievementView UnlockedBy(CosmeticDefinition cosmetic) =>
            cosmetic == null || cosmetic.UnlockedByDefault ? null : Achievements.Achievements.Find(cosmetic.unlockAchievement);

        /// <summary>The cosmetic the player wears in a slot, null if it is empty.</summary>
        public static CosmeticDefinition Worn(UserSettings settings, ContentRegistry content, CosmeticSlot slot)
        {
            foreach (var id in settings.wornCosmetics)
            {
                var cosmetic = content.Get<CosmeticDefinition>(id);
                if (cosmetic != null && cosmetic.slot == slot && IsUnlocked(cosmetic)) return cosmetic;
            }
            return null;
        }

        public static List<CosmeticChoice> WornChoices(UserSettings settings, ContentRegistry content)
        {
            var worn = new List<CosmeticChoice>();
            if (settings == null || content == null) return worn;
            foreach (CosmeticSlot slot in Enum.GetValues(typeof(CosmeticSlot)))
            {
                var cosmetic = Worn(settings, content, slot);
                if (cosmetic != null) worn.Add(new CosmeticChoice(cosmetic.Id, ColorOf(settings, cosmetic)));
            }
            return worn;
        }

        /// <summary>
        /// A random outfit for a computer driver. It can include cosmetics the player hasn't unlocked, and slots can stay empty.
        /// </summary>
        public static List<CosmeticChoice> RandomOutfit(ContentRegistry content, System.Random random)
        {
            var outfit = new List<CosmeticChoice>();
            if (content == null) return outfit;
            var candidates = new List<CosmeticDefinition>();
            foreach (CosmeticSlot slot in Enum.GetValues(typeof(CosmeticSlot)))
            {
                candidates.Clear();
                foreach (var cosmetic in content.All<CosmeticDefinition>())
                    if (cosmetic.slot == slot && cosmetic.prefab != null) candidates.Add(cosmetic);
                var pick = random.Next(candidates.Count + 1);
                if (pick == candidates.Count) continue;
                var chosen = candidates[pick];
                outfit.Add(new CosmeticChoice(chosen.Id, chosen.tintable ? Base[random.Next(Base.Length)] : chosen.defaultColor));
            }
            return outfit;
        }

        /// <summary>Puts on a cosmetic and takes off the one in the same slot.</summary>
        public static void Wear(UserSettings settings, ContentRegistry content, CosmeticDefinition cosmetic)
        {
            TakeOff(settings, content, cosmetic.slot);
            settings.wornCosmetics.Insert(0, cosmetic.Id);
            RecordOutfit(settings, content);
        }

        public static void TakeOff(UserSettings settings, ContentRegistry content, CosmeticSlot slot) =>
            settings.wornCosmetics.RemoveAll(id =>
            {
                var worn = content.Get<CosmeticDefinition>(id);
                return worn != null && worn.slot == slot;
            });

        /// <summary>The colour the player picked, or the default colour.</summary>
        public static Color32 ColorOf(UserSettings settings, CosmeticDefinition cosmetic)
        {
            foreach (var picked in settings.cosmeticColors)
                if (string.Equals(picked.id, cosmetic.Id, StringComparison.OrdinalIgnoreCase)) return picked.color;
            return cosmetic.defaultColor;
        }

        public static void SetColor(UserSettings settings, ContentRegistry content, CosmeticDefinition cosmetic, Color32 color)
        {
            settings.cosmeticColors.RemoveAll(c => string.Equals(c.id, cosmetic.Id, StringComparison.OrdinalIgnoreCase));
            settings.cosmeticColors.Add(new CosmeticChoice(cosmetic.Id, color));
            RecordOutfit(settings, content);
        }

        /// <summary>Unlocks the achievement for wearing a white cape with a white top hat.</summary>
        static void RecordOutfit(UserSettings settings, ContentRegistry content)
        {
            var hat = Worn(settings, content, CosmeticSlot.Hat);
            var body = Worn(settings, content, CosmeticSlot.Body);
            if (hat == null || body == null || hat.Id != TopHatId || body.Id != CapeId) return;
            if (IsWhite(ColorOf(settings, hat)) && IsWhite(ColorOf(settings, body))) AchievementStats.Max(AchievementStats.MoorhuhnJackson, 1);
        }

        static bool IsWhite(Color32 c) => c.r >= WhiteMin && c.g >= WhiteMin && c.b >= WhiteMin;
    }
}
