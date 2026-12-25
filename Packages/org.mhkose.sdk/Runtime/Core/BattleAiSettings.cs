using System;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>Battle skill of the computer drivers in one engine class.</summary>
    [Serializable]
    public class BattleAiSettings
    {
        [Tooltip("Average seconds between decisions about where to drive and whom to hunt.")]
        [Min(0.05f)] public float decisionInterval = 0.5f;
        [Tooltip("Distance in metres within which a driver with an attacking item hunts an opponent it can see.")]
        [Min(1f)] public float huntRange = 45f;
        [Tooltip("The driver gives up a target that stays farther away than Hunt Range times this value.")]
        [Min(1f)] public float huntLeaveShare = 1.5f;
        [Tooltip("Seconds a target can stay out of range or out of sight before the driver gives up.")]
        [Min(0f)] public float huntLoseSeconds = 3f;
        [Tooltip("How strongly a driver prefers wounded opponents as targets.")]
        [Range(0, 1)] public float aggression = 0.6f;
        [Tooltip("How far a hunter aims ahead of a moving opponent. 0 aims at its current position.")]
        [Range(0, 1)] public float aimLead = 0.6f;
        [Tooltip("Earliest time in seconds after the start at which a driver turns around. Each driver does this once per battle.")]
        [Min(0f)] public float reverseMinSeconds = 20f;
        [Tooltip("Latest time in seconds after the start at which a driver turns around.")]
        [Min(0f)] public float reverseMaxSeconds = 60f;
    }
}
