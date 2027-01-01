using System;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>Kart speed and computer driver skill of one engine class.</summary>
    [Serializable]
    public class DifficultySettings
    {
        public string label = "Medium";
        [Tooltip("Multiplies the engine torque of every kart in this class and lengthens its gears by the same factor.")]
        public float engineClassFactor = 1.1f;
        [Tooltip("How closely computer drivers follow the racing line. 0 is sloppy and 1 is perfect.")]
        [Range(0, 1)] public float aiPrecision = 0.8f;
        [Tooltip("Seconds between a computer driver's decisions to use an item.")]
        public float aiItemReactionTime = 1.5f;

        [Header("Engine class top speed")]
        [Tooltip("Top speed in km/h of a kart with the default physics on a flat road. Other karts scale with it.")]
        public float topSpeedKmh = 90f;
        [Tooltip("Size of the engine models in this class. 1 is the original size.")]
        [Min(0.05f)] public float engineModelScale = 1f;
        [Tooltip("Shows small electric sparks around the engines.")]
        public bool engineSparks;

        [Header("Computer drivers")]
        [Tooltip("Chance that a computer driver steers around a trap it sees. Keep it below 1 so that traps can " +
                 "still catch the best drivers.")]
        [Range(0, 1)] public float aiAvoidTrapChance;
        [Tooltip("Chance that a computer driver recognises a fake item box and avoids it.")]
        [Range(0, 1)] public float aiAvoidFakeBoxChance;
        [Tooltip("Chance that a computer driver keeps a trap until the road gets narrow. Rolled once per item.")]
        [Range(0, 1)] public float aiNarrowPlantChance;
        [Tooltip("Computer drivers aim ranged items at a kart they can see. When off they fire at random.")]
        public bool aiAimedShots;
        [Tooltip("Computer drivers use a protecting item when a homing missile is after them.")]
        public bool aiDefendMissile;
        [Tooltip("Chance that a leader without protection brakes to let a close kart take the homing missile.")]
        [Range(0, 1)] public float aiMissileYieldChance;
        [Tooltip("Chance that a computer driver keeps its distance from an opponent with a melee item. Rolled once per opponent and lap.")]
        [Range(0, 1)] public float aiAvoidHammerChance;
        [Tooltip("Chance that a computer driver steers into shrunk karts close ahead to flatten them. Rolled once per driver and race.")]
        [Range(0, 1)] public float aiFlattenSeekChance;
        [Tooltip("Chance that a computer driver dodges an opponent about to ram it. Rolled once per ram.")]
        [Range(0, 1)] public float aiAvoidRamChance = 0.8f;
    }
}
