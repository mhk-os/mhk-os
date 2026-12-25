using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Achievements
{
    sealed partial class RaceAchievements
    {
        const float HitsTakenGap = 3f;
        const float HitsDealtWindow = 10f;
        const float ContactHitSpread = 0.25f;

        sealed class HitsTaken
        {
            public float last = float.NegativeInfinity;
            public int count;
            public readonly HashSet<int> usages = new();
        }

        sealed class HitsDealt
        {
            public Kart victim;
            public readonly List<float> times = new();
        }

        readonly HashSet<int> ownHazardUses = new();
        readonly HashSet<Kart> armed = new();
        readonly Dictionary<Kart, HitsTaken> hitsTaken = new();
        readonly Dictionary<Kart, HitsDealt> hitsDealt = new();
        readonly Dictionary<(Kart player, Kart attacker), string> lastHitWith = new();

        internal static void ItemUsed(Kart user)
        {
            if (current != null) current.armed.Add(user);
        }

        internal static void KartHit(Kart victim, Kart source, int usage, PowerupDefinition item, int victimCount)
        {
            if (current == null) return;
            if (IsLocalPlayer(victim)) current.TookHit(victim, source, usage, item);
            if (victimCount > 0) current.DealtHit(source, victim, item, victimCount);
        }

        /// <summary>Call it when a kart hits a hazard it planted itself. Each use counts once.</summary>
        internal static void OwnHazard(Kart kart, int usage)
        {
            if (current != null && usage != 0 && IsLocalPlayer(kart) && current.ownHazardUses.Add(usage)) AchievementStats.Add(AchievementStats.OwnTraps);
        }

        /// <summary>Call it when an attack fails on a shield that was raised after the attack began.</summary>
        internal static void LateShield(Kart victim, PowerupDefinition def)
        {
            if (current != null && def != null && IsLocalPlayer(victim)) AchievementStats.Add(AchievementStats.LateShields(def.Id));
        }

        void TookHit(Kart victim, Kart source, int usage, PowerupDefinition item)
        {
            if (item != null) lastHitWith[(victim, source)] = item.Id;
            if (!hitsTaken.TryGetValue(victim, out var taken)) hitsTaken[victim] = taken = new HitsTaken();
            var now = Time.time;
            if (usage != 0 ? taken.usages.Contains(usage) : now - taken.last < ContactHitSpread) return;
            if (now - taken.last > HitsTakenGap)
            {
                taken.count = 0;
                taken.usages.Clear();
            }
            taken.count++;
            taken.last = now;
            if (usage != 0) taken.usages.Add(usage);
            AchievementStats.Max(AchievementStats.HitsTakenInARow, taken.count);
        }

        void DealtHit(Kart player, Kart victim, PowerupDefinition item, int victimCount)
        {
            AchievementStats.Max(AchievementStats.PowerupHits(item.Id), victimCount);
            if (lastHitWith.TryGetValue((player, victim), out var theirs) && theirs == item.Id)
            {
                lastHitWith.Remove((player, victim));
                AchievementStats.Add(AchievementStats.Paybacks);
            }
            if (!hitsDealt.TryGetValue(player, out var dealt)) hitsDealt[player] = dealt = new HitsDealt();
            if (dealt.victim != victim)
            {
                dealt.victim = victim;
                dealt.times.Clear();
            }
            var now = Time.time;
            dealt.times.Add(now);
            while (now - dealt.times[0] >= HitsDealtWindow) dealt.times.RemoveAt(0);
            AchievementStats.Max(AchievementStats.HitsDealtInARow, dealt.times.Count);
        }
    }
}
