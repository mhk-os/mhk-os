using UnityEngine;

namespace MHK.Modding
{
    /// <summary>When computer drivers use an item.</summary>
    public enum PowerupAiUsage
    {
        [Tooltip("When a kart is ahead of them.")] OffensiveForward,
        [Tooltip("When a kart is close behind them.")] Defensive,
        [Tooltip("On a straight.")] Boost,
        [Tooltip("At a random moment.")] Protect,
        [Tooltip("As soon as they have it.")] Immediate,
    }
}
