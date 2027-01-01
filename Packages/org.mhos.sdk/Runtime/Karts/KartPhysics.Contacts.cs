using MHK.Race;
using UnityEngine;

namespace MHK.Karts
{
    public partial class KartPhysics
    {
        const float ProbeAbove = 0.35f;
        const float ProbeSkin = 0.001f;
        const int ProbePasses = 3;
        const float WetRollGripShare = 0.5f;

        /// <summary>Uses fields because the physics step works on it by reference.</summary>
        struct Wheel
        {
            /// <summary>Centre of the wheel in the kart's space.</summary>
            public Vector3 local;
            public float radius;
            public bool front;
            /// <summary>The ground is within the contact margin.</summary>
            public bool contact;
            /// <summary>The wheel reaches into the ground.</summary>
            public bool touching;
            public Vector3 point, normal;
            public float depth;
            public TrackSurface surface;
            public Collider collider;
            public Collider wallCollider;
            public float lateralFriction;
            public float rollFriction;
            public float slipScale;
            /// <summary>Load carried in the previous step.</summary>
            public float loadNewtons;
            public float spinDegPerSec;
            public float lambdaN, lambdaLat, lambdaLon;
            public Vector3 dirLat, dirLon;
            public float latLimit, lonLimit, restitutionTarget;
            /// <summary>How far the tyre gives way sideways, 0 for a rigid tyre.</summary>
            public float lateralCompliance;
            public bool onGround;
            /// <summary>Metres per second.</summary>
            public float lateralSlipSpeed;
            /// <summary>Share of the sideways grip in use, from 0 to 1.</summary>
            public float gripUse;
        }

        void DetectContacts(Quaternion rot, Vector3 up)
        {
            Surface = SurfaceKind.Road;
            var origin = Body.position;
            for (var i = 0; i < WheelCount; i++) ProbeWheel(ref wheels[i], origin, rot, up);
        }

        /// <summary>Walls never carry a wheel, so karts cannot climb them or hang on their edges.</summary>
        void ProbeWheel(ref Wheel wh, Vector3 origin, Quaternion rot, Vector3 up)
        {
            wh.contact = false;
            wh.touching = false;
            var start = origin + rot * wh.local + up * ProbeAbove;
            var travelled = 0f;
            var reach = ProbeAbove + wh.radius + contactMargin;
            for (var pass = 0; pass < ProbePasses; pass++)
            {
                if (!physicsScene.Raycast(start, -up, out var hit, reach - travelled, groundMask, QueryTriggerInteraction.Ignore)) break;
                if (ShouldSkipHit(ref wh, hit))
                {
                    start -= up * (hit.distance + ProbeSkin);
                    travelled += hit.distance + ProbeSkin;
                    continue;
                }
                SetContact(ref wh, hit, travelled);
                break;
            }
            if (wh.contact) return;
            wh.collider = null;
            wh.surface = null;
        }

        bool ShouldSkipHit(ref Wheel wh, in RaycastHit hit)
        {
            if (hit.rigidbody == Body || hit.collider == wh.wallCollider || PassesThrough(hit)) return true;
            if (hit.collider == wh.collider) return false;
            var surface = TrackSurface.Of(hit.collider);
            if (surface != null && surface.kind == SurfaceKind.Wall)
            {
                wh.wallCollider = hit.collider;
                return true;
            }
            wh.collider = hit.collider;
            wh.surface = surface;
            return false;
        }

        void SetContact(ref Wheel wh, in RaycastHit hit, float travelled)
        {
            wh.contact = true;
            wh.point = hit.point;
            wh.normal = hit.normal;
            wh.depth = ProbeAbove + wh.radius - (travelled + hit.distance);
            wh.touching = wh.depth >= 0f;
            SetContactFriction(ref wh);
            if (wh.surface != null && wh.surface.kind != SurfaceKind.Road) Surface = wh.surface.kind;
        }

        static void SetContactFriction(ref Wheel wh)
        {
            var grip = TrackWeather.OutdoorGrip(wh.point);
            var lateral = wh.surface != null ? wh.surface.lateralFriction : 1f;
            var roll = wh.surface != null ? wh.surface.rollFriction : 1f;
            wh.lateralFriction = lateral * grip;
            wh.rollFriction = roll * Mathf.Lerp(1f, grip, WetRollGripShare);
            wh.slipScale = TrackSurface.SlipAngleScaleFor(wh.lateralFriction);
        }
    }
}
