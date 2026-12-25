using System.Runtime.CompilerServices;

namespace MHK.AI
{
    /// <summary>Random decisions of computer drivers.</summary>
    internal static class AIRolls
    {
        public const int TrapSalt = 0x2545F491, FakeSalt = 0x6C8E9CF5, PadSalt = 0x1B873593, MeleeSalt = 0x3C6EF372,
            FlattenSalt = 0x7F4A7C15, RamSalt = 0x5851F42D;
        public const int KeyPrime = 7919;

        /// <summary>Value from 0 to 1 that is always the same for the same seed and key.</summary>
        public static float Roll01(int seed, int key)
        {
            unchecked
            {
                var h = (uint)seed * 0x9E3779B1u ^ (uint)key * 0x85EBCA77u;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>Same result for the whole race.</summary>
        public static float Once(int seed, object o) => Roll01(seed, RuntimeHelpers.GetHashCode(o));

        /// <summary>New result every lap.</summary>
        public static float PerLap(int seed, object o, int lap) => Roll01(seed, RuntimeHelpers.GetHashCode(o) + lap * KeyPrime);

        public static float NextFloat(this System.Random rng) => (float)rng.NextDouble();

        public static float Range(this System.Random rng, float min, float max) => min + (max - min) * rng.NextFloat();

        /// <summary>Draws nothing from the generator when the chance is 0 or less.</summary>
        public static bool Roll(this System.Random rng, float chance) => chance > 0f && rng.NextFloat() < chance;
    }
}
