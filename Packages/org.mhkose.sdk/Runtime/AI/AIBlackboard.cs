using MHK.Karts;
using MHK.Race;

namespace MHK.AI
{
    /// <summary>
    /// Shares state between the driving and the item use of one computer driver. Each side reads what the other wrote
    /// in the previous step.
    /// </summary>
    internal sealed class AIBlackboard
    {
        /// <summary>Null on the main line.</summary>
        public TrackPath route;
        /// <summary>1 along the track's direction, -1 against it.</summary>
        public int direction = 1;

        /// <summary>The kart should line up with <see cref="aimLaneU"/> for a shot.</summary>
        public bool aimRequested;
        public float aimLaneU = AILanes.Centre;
        /// <summary>Null when no shot is being lined up.</summary>
        public Kart aimTarget;
        /// <summary>The kart should brake and let <see cref="yieldTo"/> pass.</summary>
        public bool yieldRequested;
        /// <summary>Null unless <see cref="yieldRequested"/> is true.</summary>
        public Kart yieldTo;
    }
}
