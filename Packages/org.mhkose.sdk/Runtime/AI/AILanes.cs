namespace MHK.AI
{
    /// <summary>Limits for road lanes, which run from 0 at the left edge to 1 at the right.</summary>
    internal static class AILanes
    {
        public const float Centre = 0.5f;
        /// <summary>Lanes computer drivers keep to.</summary>
        public const float DriveMin = 0.1f, DriveMax = 0.9f;
        /// <summary>Item boxes and speed pads outside these lanes are ignored.</summary>
        public const float TargetMin = 0.05f, TargetMax = 0.95f;
        /// <summary>A trap is passed on the far side when the near side lies outside these lanes.</summary>
        public const float DodgeMin = 0.08f, DodgeMax = 0.92f;
        /// <summary>Metres of height difference that still count as the same level.</summary>
        public const float SameLevelHeight = 3f;
    }
}
