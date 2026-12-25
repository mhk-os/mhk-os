using System;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>How an animation clip is played.</summary>
    public enum CharacterAnimPlayback
    {
        [Tooltip("The usual way for the role.")] Auto,
        [Tooltip("Repeats from the start.")] Loop,
        [Tooltip("Plays forwards, then backwards, and repeats.")] PingPong,
        [Tooltip("Plays once and stays on the last frame.")] Once,
        [Tooltip("Plays once and stays on the last frame. Plays backwards before the next animation starts.")] HoldReverse,
        [Tooltip("Follows the steering. The first frame is straight ahead and the last frame is fully turned.")] SteerScrub,
    }

    /// <summary>The animation clip a driver or kart plays for one role.</summary>
    [Serializable]
    public struct CharacterAnimBinding
    {
        [Tooltip("When the clip plays.")]
        public CharacterAnimRole role;
        [Tooltip("The animation clip.")]
        public AnimationClip clip;
        [Tooltip("How the clip plays. Auto is right for most clips.")]
        public CharacterAnimPlayback playback;
        [Tooltip("Playback speed, where 1 is the speed of the clip. 0 uses the usual speed for the role.")]
        [Min(0f)] public float speed;

        const float MinSpeed = 0.01f;

        public CharacterAnimPlayback Playback => playback != CharacterAnimPlayback.Auto ? playback : DefaultPlayback(role);
        public float Speed => speed > 0f ? speed : DefaultSpeed(role);
        /// <summary>The driving loop plays faster as the kart speeds up, unless the binding sets a speed.</summary>
        public bool SpeedFollowsKart => speed <= 0f && role == CharacterAnimRole.Drive;
        /// <summary>Seconds one play-through takes at <see cref="Speed"/>.</summary>
        public float Duration => clip != null ? clip.length / Mathf.Max(MinSpeed, Speed) : 0f;

        public static CharacterAnimPlayback DefaultPlayback(CharacterAnimRole role) => role switch
        {
            CharacterAnimRole.Drive or CharacterAnimRole.Win or CharacterAnimRole.EngineOnly => CharacterAnimPlayback.Loop,
            CharacterAnimRole.Backward => CharacterAnimPlayback.HoldReverse,
            CharacterAnimRole.TurnLeft or CharacterAnimRole.TurnRight
                or CharacterAnimRole.BackwardTurnLeft or CharacterAnimRole.BackwardTurnRight => CharacterAnimPlayback.SteerScrub,
            _ => CharacterAnimPlayback.Once,
        };

        public static float DefaultSpeed(CharacterAnimRole role) => role switch
        {
            CharacterAnimRole.Accelerate or CharacterAnimRole.Shake or CharacterAnimRole.Backward => 2f,
            CharacterAnimRole.JumpLanding or CharacterAnimRole.CollideFront or CharacterAnimRole.CollideBack
                or CharacterAnimRole.CollideLeft or CharacterAnimRole.CollideRight
                or CharacterAnimRole.ShoutLeft or CharacterAnimRole.ShoutRight => 1.5f,
            CharacterAnimRole.Drop or CharacterAnimRole.Respawn => 1.25f,
            _ => 1f,
        };
    }
}
