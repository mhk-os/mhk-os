using System.Collections.Generic;
using MHK.Karts;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Powerups
{
    public enum TargetSelection
    {
        [Tooltip("Kart directly ahead in race position.")] NextAhead,
        [Tooltip("Race leader (or second place if the user leads).")] Leader,
        [Tooltip("Every kart ahead of the user.")] AllAhead,
        [Tooltip("Every other kart.")] AllOthers,
        [Tooltip("Nearest kart in front within a 60° cone.")] NearestInFront,
        [Tooltip("Nearest kart regardless of direction.")] Nearest,
    }

    /// <summary>Picks the karts a targeted item goes for. Homing projectiles can include ghosts, which absorb their hits.</summary>
    public static class PowerupTargeting
    {
        /// <summary>Half angle (degrees) of the cone used by <see cref="TargetSelection.NearestInFront"/>.</summary>
        public const float FrontConeHalfAngle = 30f;
        /// <summary>Default range (m) of <see cref="TargetSelection.NearestInFront"/>.</summary>
        public const float DefaultMaxDistance = 200f;

        /// <summary>
        /// Fills <paramref name="results"/> with the targets of <paramref name="owner"/> in selection order.
        /// Ghosts are excluded unless <paramref name="includeGhosts"/> is set for a homing projectile. Ghost karts
        /// (<see cref="Kart.IsGhost"/>) are never targets.
        /// </summary>
        public static void Select(Kart owner, TargetSelection selection, float maxDistance, List<Kart> results, bool includeGhosts = false)
        {
            results.Clear();
            using var pooled = ListPool<Kart>.Get(out var others);
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (k != owner && k.isActiveAndEnabled && !k.IsGhost && (includeGhosts || !k.Effects.Ghost)) others.Add(k);
            }
            if (others.Count == 0) return;
            var myPosition = owner.Progress.Position;
            switch (selection)
            {
                case TargetSelection.NextAhead: AddIfAny(results, NextAhead(others, myPosition)); break;
                case TargetSelection.Leader: AddIfAny(results, Leader(others)); break;
                case TargetSelection.AllAhead:
                    foreach (var k in others)
                        if (k.Progress.Position < myPosition) results.Add(k);
                    break;
                case TargetSelection.AllOthers: results.AddRange(others); break;
                case TargetSelection.NearestInFront: AddIfAny(results, Nearest(owner, others, true, maxDistance, includeGhosts)); break;
                case TargetSelection.Nearest: AddIfAny(results, Nearest(owner, others, false, 0f, includeGhosts)); break;
            }
        }

        /// <summary>The first target of <paramref name="owner"/>, or null. Set <paramref name="includeGhosts"/> for homing projectiles.</summary>
        public static Kart First(Kart owner, TargetSelection selection, float maxDistance = DefaultMaxDistance, bool includeGhosts = false)
        {
            using var pooled = ListPool<Kart>.Get(out var results);
            Select(owner, selection, maxDistance, results, includeGhosts);
            return results.Count > 0 ? results[0] : null;
        }

        /// <summary>The actual active, non-eliminated race leader, including an item's owner and protected racers.</summary>
        public static Kart RaceLeader()
        {
            Kart best = null;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var kart = karts[i];
                if (!kart.isActiveAndEnabled || kart.Eliminated || kart.Progress == null) continue;
                if (best == null || kart.Progress.Position < best.Progress.Position) best = kart;
            }
            return best;
        }

        static void AddIfAny(List<Kart> results, Kart k)
        {
            if (k != null) results.Add(k);
        }

        static Kart NextAhead(List<Kart> others, int myPosition)
        {
            Kart best = null;
            foreach (var k in others)
                if (k.Progress.Position < myPosition && (best == null || k.Progress.Position > best.Progress.Position)) best = k;
            return best;
        }

        static Kart Leader(List<Kart> others)
        {
            Kart best = null;
            foreach (var k in others)
                if (best == null || k.Progress.Position < best.Progress.Position) best = k;
            return best;
        }

        static Kart Nearest(Kart owner, List<Kart> others, bool inFront, float maxDistance, bool projectile)
        {
            var origin = owner.transform.position;
            var forward = owner.transform.forward;
            Kart best = null;
            var bestDistance = 0f;
            foreach (var k in others)
            {
                var p = k.transform.position;
                if (projectile) ItemSweep.Unfold(origin, ref p);
                var distance = Vector3.Distance(p, origin);
                if (inFront && (Vector3.Angle(forward, p - origin) >= FrontConeHalfAngle || distance >= maxDistance)) continue;
                if (best != null && distance >= bestDistance) continue;
                best = k;
                bestDistance = distance;
            }
            return best;
        }
    }
}
