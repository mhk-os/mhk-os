using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Draws random powerups for item boxes.</summary>
    public static partial class PowerupRoller
    {
        [AutoStaticsCleanup] static readonly List<ItemPoolEntry> pool = new();
        [AutoStaticsCleanup] static readonly List<PowerupDefinition> poolPowerups = new();
        [AutoStaticsCleanup] static readonly List<PowerupDefinition> ghostPool = new();
        [AutoStaticsCleanup] static GameSession poolSession;
        [AutoStaticsCleanup] static int poolVersion;

        /// <summary>Session of the running race, or the game's session when no race runs. The race behind the menu has its own.</summary>
        public static GameSession RaceSession
        {
            get
            {
                var race = Race.RaceManager.Current;
                return race != null && race.Session != null ? race.Session : GameRoot.Instance.Session;
            }
        }

        /// <summary>False in time trials and when the player switched all items off.</summary>
        public static bool ItemsEnabled
        {
            get
            {
                var session = RaceSession;
                return session == null || session.powerupsEnabled;
            }
        }

        public static bool Battle
        {
            get
            {
                var session = RaceSession;
                return session != null && session.mode == GameMode.Battle;
            }
        }

        /// <summary>Whether ghost karts get light powerups from item boxes. If not, they leave the boxes in place.</summary>
        public static bool GhostItems
        {
            get
            {
                var session = RaceSession;
                return session == null || session.ghostItems;
            }
        }

        /// <summary>Powerups that random item boxes can give in this race.</summary>
        public static IReadOnlyList<PowerupDefinition> Pool
        {
            get
            {
                Prepare();
                return poolPowerups;
            }
        }

        /// <summary>Random powerup for a kart, weighted by its race position. Null when item boxes give nothing.</summary>
        public static PowerupDefinition Roll(Kart kart)
        {
            var session = RaceSession;
            if (session != null && !session.powerupsEnabled) return null;
            var race = Race.RaceManager.Current;
            var count = race == null ? Kart.All.Count : race.LastManStanding != null ? race.LastManStanding.AliveCount : race.Karts.Count;
            var fraction = count <= 1 || session?.mode == GameMode.Battle ? 0.5f : (kart.Progress.Position - 1) / (float)(count - 1);
            Prepare();
            var total = TotalWeight(pool, fraction);
            return total > 0f ? Select(pool, fraction, Random.value * total) : null;
        }

        /// <summary>Random light powerup for a ghost kart, or null when ghosts get none. Not used online, where the server draws it.</summary>
        public static PowerupDefinition RollGhost()
        {
            var session = RaceSession;
            if (session != null && (!session.powerupsEnabled || !session.ghostItems)) return null;
            Prepare();
            return ghostPool.Count > 0 ? ghostPool[Random.Range(0, ghostPool.Count)] : null;
        }

        /// <summary>Sum of the weights at a race position from 0 for the leader to 1 for the last kart.</summary>
        public static float TotalWeight(IReadOnlyList<ItemPoolEntry> entries, float fraction)
        {
            var total = 0f;
            for (var i = 0; i < entries.Count; i++) total += Mathf.Max(0f, entries[i].WeightAt(fraction));
            return total;
        }

        /// <summary>Picks the powerup at a point between 0 and <see cref="TotalWeight"/>. Null when no entry has a weight.</summary>
        public static PowerupDefinition Select(IReadOnlyList<ItemPoolEntry> entries, float fraction, float point)
        {
            PowerupDefinition last = null;
            for (var i = 0; i < entries.Count; i++)
            {
                var w = entries[i].WeightAt(fraction);
                if (w <= 0f) continue;
                last = entries[i].powerup;
                point -= w;
                if (point <= 0f) return last;
            }
            return last;
        }

        static void Prepare()
        {
            var root = GameRoot.Instance;
            var session = RaceSession;
            if (session == poolSession && root.Content.Version == poolVersion && poolVersion != 0) return;
            poolSession = session;
            poolVersion = root.Content.Version;
            ItemOdds.BuildPool(root.Content, session, pool);
            poolPowerups.Clear();
            ghostPool.Clear();
            var ghostIds = root.Config.ghostPowerupIds;
            for (var i = 0; i < pool.Count; i++)
            {
                var p = pool[i].powerup;
                poolPowerups.Add(p);
                if (ghostIds == null || System.Array.IndexOf(ghostIds, p.Id) < 0) continue;
                for (var sample = 0; sample < RaceProtocol.PoolWeights; sample++)
                {
                    if (pool[i].WeightAt(sample * NetItemContent.WeightStep) <= 0f) continue;
                    ghostPool.Add(p);
                    break;
                }
            }
        }
    }
}
