using UnityEngine;

namespace MHK.Race
{
    /// <summary>Casts rays straight down. Triggers are ignored.</summary>
    public static class GroundProbe
    {
        /// <summary>Casts from a height above the point to a depth below it, both in metres.</summary>
        public static bool Down(Vector3 point, float above, float depth, int mask, out RaycastHit hit) =>
            Physics.Raycast(point + Vector3.up * above, Vector3.down, out hit, above + depth, mask, QueryTriggerInteraction.Ignore);

        public static bool Down(Vector3 origin, float distance, int mask, out RaycastHit hit) =>
            Physics.Raycast(origin, Vector3.down, out hit, distance, mask, QueryTriggerInteraction.Ignore);

        public static bool Any(Vector3 origin, float distance, int mask) =>
            Physics.Raycast(origin, Vector3.down, distance, mask, QueryTriggerInteraction.Ignore);
    }
}
