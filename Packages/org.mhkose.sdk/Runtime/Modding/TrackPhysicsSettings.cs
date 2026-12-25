using System;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Changes how gravity acts on karts on the slopes of a track.</summary>
    [Serializable]
    public class TrackPhysicsSettings
    {
        [Tooltip("Uses the two settings below on this track. When off, each kart's physics decide.")]
        public bool overrideSlopeGravity;
        [Tooltip("How much slopes speed karts up and slow them down. 0 means not at all, 1 is real gravity.")]
        [Range(0f, 1f)] public float slopeGravityFactor = 1f;
        [Tooltip("Presses karts straight into the ground they drive on, so they keep their grip on steep slopes.")]
        public bool gravityIntoGround;
    }
}
