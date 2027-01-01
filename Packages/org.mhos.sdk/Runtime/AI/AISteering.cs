using MHK.Core;
using MHK.Karts;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Works out how a computer driver steers, on its racing line or towards a point.</summary>
    internal sealed class AISteering
    {
        const float PlanLength = 45f, AheadBase = 0.1f, AheadSpeedDivisor = 200f, AheadExtra = 2f;
        const float MinBend = 0.05f, MinAhead = 3f, TangentSmoothing = 4f, NearTangent = 1f;
        const float YawRateSmoothing = 0.1f, MinPursuitReach = 1f, MinTargetDepth = 0.01f, MinFullLockError = 0.5f;
        const float MinSlideSpeedSqr = 4f;
        const float LaneHeadingSpan = 1f;

        readonly AIRouteFollower line;
        readonly AITurnLimit turn;
        float smoothYawRate;
        bool correcting;

        public AISteering(AIRouteFollower line, AITurnLimit turn)
        {
            this.line = line;
            this.turn = turn;
        }

        /// <summary>Look-ahead in metres. It gets shorter in bends so that drivers don't cut into inner walls.</summary>
        public float Ahead(float speed)
        {
            var ahead = PlanLength * (AheadBase + Mathf.Abs(speed) / AheadSpeedDivisor) + AheadExtra;
            var t0 = line.Tangent(NearTangent, TangentSmoothing);
            var t1 = line.Tangent(ahead, TangentSmoothing);
            var bend = Vector3.Angle(new Vector3(t0.x, 0f, t0.z), new Vector3(t1.x, 0f, t1.z)) * Mathf.Deg2Rad;
            if (bend > MinBend) ahead = Mathf.Min(ahead, Mathf.Max(MinAhead, 0.5f * ahead / bend + AheadExtra));
            return ahead;
        }

        /// <summary>Steers along a lane of the racing line. <paramref name="ahead"/> is the look-ahead in metres.</summary>
        public void Steer(Kart kart, float ahead, float laneU, GameConfig cfg, float dt, ref KartInput input)
        {
            var target = line.SmoothPoint(ahead, laneU, ahead * cfg.aiSteerSmoothing);
            if (!turn.Ready)
            {
                SteerAt(kart, target, cfg, dt, ref input);
                return;
            }
            var from = line.Point(0f, laneU);
            var heading = line.Point(LaneHeadingSpan, laneU) - line.Point(-LaneHeadingSpan, laneU);
            var toTarget = target - from;
            var arc = Vector3.SignedAngle(new Vector3(heading.x, 0f, heading.z), new Vector3(toTarget.x, 0f, toTarget.z), Vector3.up);
            var alpha = Bearing(kart, target, out var reach);
            var speed = kart.Physics.ForwardSpeed;
            var radius = line.Radius(Mathf.Abs(speed) * turn.LockTime * 0.5f, out _, out var side);
            var curvature = side / radius + 2f * Mathf.Sin((alpha - arc) * Mathf.Deg2Rad) / reach;
            input.steer = turn.SteerShare(curvature, speed);
            SuppressSlide(kart, cfg, ref input);
        }

        /// <summary>Steers towards a point off the racing line. Small heading errors are ignored.</summary>
        public void SteerAt(Kart kart, Vector3 target, GameConfig cfg, float dt, ref KartInput input)
        {
            var error = HeadingError(kart, target, cfg, dt);
            var size = Mathf.Abs(error);
            correcting = correcting ? size > cfg.aiSteerRelease : size > cfg.aiSteerTolerance;
            var beyond = size - cfg.aiSteerRelease;
            input.steer = !correcting ? 0f : Mathf.Sign(error) * Mathf.Clamp01(beyond / Mathf.Max(MinFullLockError, cfg.aiSteerFullLockError));
            SuppressSlide(kart, cfg, ref input);
        }

        static float Bearing(Kart kart, Vector3 target, out float reach)
        {
            var local = kart.transform.InverseTransformPoint(target);
            reach = Mathf.Max(MinPursuitReach, new Vector2(local.x, local.z).magnitude);
            return local.z < 0f ? (local.x >= 0f ? 90f : -90f) : Mathf.Atan2(local.x, Mathf.Max(MinTargetDepth, local.z)) * Mathf.Rad2Deg;
        }

        float HeadingError(Kart kart, Vector3 target, GameConfig cfg, float dt)
        {
            var alpha = Bearing(kart, target, out var reach);
            var needed = kart.Physics.ForwardSpeed * 2f * Mathf.Sin(alpha * Mathf.Deg2Rad) / reach * Mathf.Rad2Deg;
            var yawRate = kart.Physics.Body.angularVelocity.y * Mathf.Rad2Deg;
            smoothYawRate = Mathf.Lerp(smoothYawRate, yawRate, 1f - Mathf.Exp(-dt / YawRateSmoothing));
            return alpha - (smoothYawRate - needed) * cfg.aiSteerDamping;
        }

        static void SuppressSlide(Kart kart, GameConfig cfg, ref KartInput input)
        {
            var v = kart.Physics.Body.linearVelocity;
            if (input.steer == 0f || v.x * v.x + v.z * v.z < MinSlideSpeedSqr) return;
            var forward = kart.transform.forward;
            var drift = Vector3.SignedAngle(new Vector3(v.x, 0f, v.z), new Vector3(forward.x, 0f, forward.z), Vector3.up);
            if (Mathf.Abs(drift) > cfg.aiSlideAngle && input.steer * drift > 0f) input.steer = 0f;
        }
    }
}
