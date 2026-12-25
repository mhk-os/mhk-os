using System;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>When a character's voice line plays.</summary>
    public enum CharacterVoice
    {
        [Tooltip("The player presses the horn.")] Horn,
        [Tooltip("Not played by the game at the moment.")] Idle,
        [Tooltip("The driver shouts at a kart next to them.")] Shout,
        [Tooltip("The race ends well for the driver.")] Win,
        [Tooltip("The race ends badly for the driver.")] Lose,
        [Tooltip("A hostile effect hits the kart.")] Hit
    }

    /// <summary>The sounds of one voice line.</summary>
    [Serializable]
    public struct CharacterVoiceBinding
    {
        [Tooltip("When these sounds play.")]
        public CharacterVoice voice;
        [Tooltip("One of these is picked at random each time.")]
        public AudioClip[] clips;
    }
}
