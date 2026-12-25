using System;
using System.Collections.Generic;
using MHK.Modding;

namespace MHK.Validation
{
    /// <summary>What a set of status effects does to a kart's movement.</summary>
    public struct EffectInfluence
    {
        public bool any;
        /// <summary>At least one effect is not installed, so nothing is known about it.</summary>
        public bool unknown;
        public bool speedBoost;
        /// <summary>An effect moves, stops or respawns the kart by itself.</summary>
        public bool movesKart;
        /// <summary>Combined multipliers of the effects, never below 1.</summary>
        public float maxSpeed, acceleration;
        /// <summary>Combined gravity multiplier of the effects.</summary>
        public float gravity;

        public static EffectInfluence None => new() { maxSpeed = 1f, acceleration = 1f, gravity = 1f };
    }

    /// <summary>
    /// Gives each status effect ID a bit for <see cref="KartSample.effects"/>. When the bits run out, all further effects
    /// share the last one and count as unknown.
    /// </summary>
    public sealed class EffectSet
    {
        const int OverflowBit = 63;

        readonly Func<string, StatusEffectDefinition> resolve;
        readonly Dictionary<string, int> indices = new();
        readonly List<StatusEffectDefinition> definitions = new();

        /// <param name="resolve">Finds an effect by its ID and returns null when it is not installed.</param>
        public EffectSet(Func<string, StatusEffectDefinition> resolve) => this.resolve = resolve;

        /// <summary>Bit of an effect, assigned on first use. It is 0 for an empty ID.</summary>
        public ulong Bit(string effectId)
        {
            if (string.IsNullOrEmpty(effectId)) return 0;
            if (!indices.TryGetValue(effectId, out var index))
            {
                index = definitions.Count < OverflowBit ? definitions.Count : OverflowBit;
                if (index < OverflowBit) definitions.Add(resolve(effectId));
                indices[effectId] = index;
            }
            return 1UL << index;
        }

        public EffectInfluence Describe(ulong mask)
        {
            var fx = EffectInfluence.None;
            if (mask == 0) return fx;
            fx.any = true;
            for (var i = 0; i <= OverflowBit && mask >> i != 0; i++)
            {
                if ((mask & (1UL << i)) == 0) continue;
                var d = i < definitions.Count ? definitions[i] : null;
                if (d == null)
                {
                    fx.unknown = true;
                    fx.movesKart = true;
                    continue;
                }
                fx.maxSpeed *= Math.Max(1f, d.maxSpeedMultiplier);
                fx.acceleration *= Math.Max(1f, d.accelerationMultiplier);
                fx.gravity *= d.gravityMultiplier;
                fx.speedBoost |= d.maxSpeedMultiplier > 1f || d.accelerationMultiplier > 1f || d.forwardImpulse > 0f;
                fx.movesKart |= d.forwardImpulse != 0f || d.upwardImpulse != 0f || d.sideKnockSpeed > 0f
                                || d.velocityRetain != 1f || d.velocityDamping != 0f
                                || d.snapToTopSpeed || d.HoldsKart || d.respawnOnEnd || d.Spins || d.fishtail > 0f || d.ghost || d.hideKart;
            }
            return fx;
        }
    }
}
