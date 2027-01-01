using System;
using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;

namespace MHK.Race
{
    public partial class RaceManager
    {
        sealed class PowerupUse
        {
            public Kart owner;
            public PowerupDefinition item;
            public HashSet<Kart> victims;
            public bool hitPlayer;
        }

        readonly Dictionary<int, PowerupUse> powerupUses = new();

        /// <summary>Gives the other kart, the item and whether the local player took the hit. Raised once per victim and use.</summary>
        internal event Action<Kart, PowerupDefinition, bool> PowerupHit;

        internal static void ItemUsed(Kart owner, PowerupDefinition item, int usage)
        {
            var race = Current;
            if (race == null || race.IsAttract || usage == 0 || item == null || owner == null) return;
            race.powerupUses[usage] = new PowerupUse { owner = owner, item = item };
            if (owner.IsHuman && !owner.IsRemote) Achievements.RaceAchievements.ItemUsed(owner);
        }

        internal static void KartHit(Kart victim, Kart source, int usage)
        {
            var race = Current;
            if (race == null || victim == null || source == null || victim == source) return;
            PowerupDefinition item = null;
            var victimCount = 0;
            if (usage != 0 && race.powerupUses.TryGetValue(usage, out var use) && use.owner == source)
            {
                item = use.item;
                if (source.IsHuman && !source.IsRemote)
                {
                    use.victims ??= new HashSet<Kart>();
                    if (use.victims.Add(victim))
                    {
                        victimCount = use.victims.Count;
                        if (source == race.LocalPlayer) race.PowerupHit?.Invoke(victim, item, false);
                    }
                }
                if (victim == race.LocalPlayer && victim.IsHuman && !victim.IsRemote && !use.hitPlayer)
                {
                    use.hitPlayer = true;
                    race.PowerupHit?.Invoke(source, item, true);
                }
            }
            Achievements.RaceAchievements.KartHit(victim, source, usage, item, victimCount);
        }
    }
}
