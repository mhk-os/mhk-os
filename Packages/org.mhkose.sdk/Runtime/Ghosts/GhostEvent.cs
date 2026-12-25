using MHK.Modding;

namespace MHK.Ghosts
{
    /// <summary>Kinds of <see cref="GhostEvent"/>. The values are stored in ghost files.</summary>
    public enum GhostEventKind : byte
    {
        /// <summary>An action animation started.</summary>
        Action = 0,
        /// <summary>A held action animation was released.</summary>
        Release = 1,
        /// <summary>The driver and kart models jumped to their rest pose.</summary>
        Snap = 2,
        EffectApplied = 3,
        EffectEnded = 4,
    }

    /// <summary>A change to the recorded kart's visuals at a race time in seconds.</summary>
    public struct GhostEvent
    {
        public float time;
        public GhostEventKind kind;
        public CharacterAnimRole role;
        public bool hold;
        /// <summary>Id of the status effect that started or ended, null for other kinds.</summary>
        public string effectId;
    }
}
