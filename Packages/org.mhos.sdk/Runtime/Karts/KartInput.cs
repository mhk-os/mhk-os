namespace MHK.Karts
{
    /// <summary>The controls of a kart for one physics tick.</summary>
    public struct KartInput
    {
        /// <summary>From -1 for full left to 1 for full right.</summary>
        public float steer;
        /// <summary>From 0 to 1.</summary>
        public float throttle;
        /// <summary>From 0 to 1. Braking at a standstill switches to reverse.</summary>
        public float brake;
        public bool fire;
        /// <summary>Looks back and aims backwards while held.</summary>
        public bool lookBack;
        public bool horn;
        public bool respawn;
        /// <summary>Set by the race to hold the kart in place. It never switches to reverse.</summary>
        public bool parked;
    }
}
