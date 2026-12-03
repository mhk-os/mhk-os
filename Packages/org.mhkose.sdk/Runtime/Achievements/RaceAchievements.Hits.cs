using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Achievements
{
    // The powerup uses of every kart and the hits they land, as far as the local players' stats need them.
    sealed partial class RaceAchievements
    {
        // Longest gap (s) between two hits a local player takes that keeps them in a row.
        const float HitsTakenGap = 3f;
        // The hits of a local player's items on one kart in a row count within this window (s).
        const float HitsDealtWindow = 10f;
        // Hits without a use (rams, run-overs) closer together than this (s) are one hit that applies several effects.
        const float ContactHitSpread = 0.25f;

        sealed class Use
        {
            public Kart user;
            public PowerupDefinition definition;
            // The stat of karts hit and the karts hit, of a local player's use only (null for other karts' uses).
            public string stat;
            public HashSet<Kart> victims;
        }

        // The hits one local player took in a row and the uses among them.
        sealed class HitsTaken
        {
            public float last = float.NegativeInfinity;
            public int count;
            public readonly HashSet<int> usages = new();
        }

        // The hits one local player's items landed on one kart in a row, by time.
        sealed class HitsDealt
        {
            public Kart victim;
            public readonly List<float> times = new();
        }

        readonly Dictionary<int, Use> uses = new();
        readonly HashSet<int> ownHazardUses = new();
        // Local players who used a powerup this race.
        readonly HashSet<Kart> armed = new();
        readonly Dictionary<Kart, HitsTaken> hitsTaken = new();
        readonly Dictionary<Kart, HitsDealt> hitsDealt = new();
        // The powerup each kart hit a local player with the last time, by (local player, attacker).
        readonly Dictionary<(Kart player, Kart attacker), string> lastHitWith = new();

        /// <summary>
        /// <paramref name="user"/> used <paramref name="def"/> (a local or remote use). The karts a local player's use
        /// hits are counted, and the powerup any use hits a local player with is remembered.
        /// </summary>
        internal static void ItemUsed(Kart user, PowerupDefinition def, int usage)
        {
            if (current == null || usage == 0 || def == null || user == null) return;
            var use = new Use { user = user, definition = def };
            if (IsLocalPlayer(user))
            {
                use.stat = AchievementStats.PowerupHits(def.Id);
                use.victims = new HashSet<Kart>();
                current.armed.Add(user);
            }
            current.uses[usage] = use;
        }

        /// <summary>A hit of use <paramref name="usage"/> (0 = none) by <paramref name="source"/> landed on <paramref name="victim"/>.</summary>
        internal static void KartHit(Kart victim, Kart source, int usage)
        {
            if (current == null || victim == null) return;
            Use use = null;
            if (usage != 0) current.uses.TryGetValue(usage, out use);
            if (source != null && source != victim && IsLocalPlayer(victim)) current.TookHit(victim, source, usage, use);
            if (use != null && use.victims != null && use.user == source && victim != source && use.victims.Add(victim)) current.DealtHit(use, victim);
        }

        /// <summary>A hazard planted by use <paramref name="usage"/> of <paramref name="kart"/> caught that kart itself.</summary>
        internal static void OwnHazard(Kart kart, int usage)
        {
            if (current != null && usage != 0 && IsLocalPlayer(kart) && current.ownHazardUses.Add(usage)) AchievementStats.Add(AchievementStats.OwnTraps);
        }

        /// <summary>
        /// A use of <paramref name="def"/> that was on its way to <paramref name="victim"/> failed on a shield the kart
        /// switched on after the use started.
        /// </summary>
        internal static void LateShield(Kart victim, PowerupDefinition def)
        {
            if (current != null && def != null && IsLocalPlayer(victim)) AchievementStats.Add(AchievementStats.LateShields(def.Id));
        }

        // Several effects or parts of one use, and the effects of one ram, count as one hit.
        void TookHit(Kart victim, Kart source, int usage, Use use)
        {
            if (use != null && use.user == source) lastHitWith[(victim, source)] = use.definition.Id;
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

        // A local player's use hit a kart it had not hit yet.
        void DealtHit(Use use, Kart victim)
        {
            AchievementStats.Max(use.stat, use.victims.Count);
            var player = use.user;
            if (lastHitWith.TryGetValue((player, victim), out var theirs) && theirs == use.definition.Id)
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
