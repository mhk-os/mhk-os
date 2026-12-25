using System.Collections.Generic;
using MHK.Karts;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Powerups
{
    /// <summary>Which opponents an item goes for.</summary>
    public enum TargetSelection
    {
        [Tooltip("The kart one place ahead of the user.")] NextAhead,
        [Tooltip("The race leader. If the user leads, the kart in second place.")] Leader,
        [Tooltip("Every kart ahead of the user in the race.")] AllAhead,
        [Tooltip("Every other kart.")] AllOthers,
        [Tooltip("The nearest kart in front of the user, within a cone of 60 degrees.")] NearestInFront,
        [Tooltip("The nearest kart in any direction.")] Nearest,
    }

    /// <summary>Picks the karts an item goes for.</summary>
    public static class PowerupTargeting
    {
        public const float FrontConeHalfAngle = 30f;
        public const float DefaultMaxDistance = 200f;

        /// <summary>
        /// Replaces the contents of <paramref name="results"/>. Set <paramref name="includeGhosts"/> for homing shots, which
        /// karts with a ghost effect absorb. Karts that are out of the race (<see cref="Kart.IsGhost"/>) are never targets.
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

        /// <summary>First target of <see cref="Select"/>, or null.</summary>
        public static Kart First(Kart owner, TargetSelection selection, float maxDistance = DefaultMaxDistance, bool includeGhosts = false)
        {
            using var pooled = ListPool<Kart>.Get(out var results);
            Select(owner, selection, maxDistance, results, includeGhosts);
            return results.Count > 0 ? results[0] : null;
        }

        /// <summary>The race leader, who may be the item's owner or a protected kart. Null when nobody is racing.</summary>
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
