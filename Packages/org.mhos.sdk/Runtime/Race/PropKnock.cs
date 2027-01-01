using MHK.Core;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>Sends loose track props flying when a kart or an explosion hits them.</summary>
    public static class PropKnock
    {
        const float Lift = 0.35f, Spin = 6f, EdgeShare = 0.5f;
        static readonly Collider[] Buffer = new Collider[32];

        /// <summary>False for karts, items, hazards and animated props.</summary>
        public static bool IsKnockable(Rigidbody rb) =>
            rb != null && !rb.isKinematic && (GameLayers.KartAndItemMask & (1 << rb.gameObject.layer)) == 0 &&
            !rb.TryGetComponent<TrackHazard>(out _) && rb.GetComponentInParent<PropAnimator>() == null;

        /// <summary>Throws a prop away horizontally with a little lift. The speed in m/s is added to the base velocity.</summary>
        public static void Fling(Rigidbody rb, Vector3 baseVelocity, Vector3 away, float speed)
        {
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            rb.linearVelocity = baseVelocity + (away + Vector3.up * Lift).normalized * speed;
            rb.angularVelocity = Vector3.Cross(Vector3.up, away) * Spin;
            rb.WakeUp();
        }

        /// <summary>Throws away all loose props within the radius. The speed in m/s falls to half at the edge.</summary>
        public static void Blast(PhysicsScene scene, Vector3 centre, float radius, float speed)
        {
            if (radius <= 0f || speed <= 0f) return;
            var n = scene.OverlapSphere(centre, radius, Buffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < n; i++)
            {
                var rb = Buffer[i].attachedRigidbody;
                if (!IsKnockable(rb)) continue;
                var away = rb.worldCenterOfMass - centre;
                var near = 1f - Mathf.Clamp01(away.magnitude / radius);
                var blast = speed * Mathf.Lerp(EdgeShare, 1f, near);
                if (Vector3.Dot(rb.linearVelocity, away.normalized) >= blast * EdgeShare) continue;
                Fling(rb, Vector3.zero, away, blast);
            }
        }
    }
}
