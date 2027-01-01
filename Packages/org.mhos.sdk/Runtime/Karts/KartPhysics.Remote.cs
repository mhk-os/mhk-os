using UnityEngine;

namespace MHK.Karts
{
    public partial class KartPhysics
    {
        Vector3 remoteContactTravel;

        internal void HoldRemote()
        {
            remoteContactTravel = Vector3.zero;
            ForwardSpeed = 0f;
            Throttle = BrakeAmount = 0f;
        }

        internal Vector3 RemoteContactPosition(Vector3 point)
        {
            var start = Body.position;
            return start + remoteContactTravel * Core.GeometryUtil.SegmentT(point, start, remoteContactTravel, 1e-8f);
        }

        /// <summary>Moves a remote kart to its received pose and sets what the visuals, sounds and camera read.</summary>
        internal void StepRemote(Vector3 position, Quaternion rotation, Vector3 velocity, float steer01, bool throttle, bool brake, bool airborne,
            bool intangible, bool snap, float h, Vector3 contactEnd)
        {
            physicsScene = gameObject.scene.GetPhysicsScene();
            remoteContactTravel = snap ? Vector3.zero : contactEnd - Body.position;
            UpdateIntangible(intangible || GhostKart, h);
            UpdateRunOver(effects != null && (effects.RunOverActive || effects.PloughActive ||
                Powerups.CrushOnKartContact.IsCrushable(kart)), h);
            if (snap)
            {
                SnapPose(position, rotation);
                AirTime = 0f;
            }
            else
            {
                Body.MovePosition(position);
                Body.MoveRotation(rotation);
            }
            var forward = rotation * Vector3.forward;
            ForwardSpeed = Vector3.Dot(velocity, forward);
            SteerAngle = profile != null ? steer01 * profile.maxSteeringAngle : 0f;
            steerCommandDeg = -SteerAngle;
            JustLanded = !wasGrounded && !airborne && AirTime > 0f;
            IsGrounded = !airborne;
            wasGrounded = IsGrounded;
            AirTime = airborne ? AirTime + h : 0f;
            ContactCount = airborne ? 0 : WheelCount;
            Throttle = throttle ? 1f : 0f;
            BrakeAmount = brake ? 1f : 0f;
            Reversing = ForwardSpeed < -0.1f;
            var top = profile != null ? RedlineSpeed(1f) : FallbackMaxSpeed;
            Rpm = profile != null ? Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / Mathf.Max(1f, top)) * profile.changeUpRpm : 0f;
            var up = rotation * Vector3.up;
            var lateral = Mathf.Abs(Vector3.Dot(velocity, rotation * Vector3.right));
            LateralSlip = airborne ? 0f : lateral * 2f;
            for (var i = 0; i < wheels.Length; i++)
            {
                wheels[i].onGround = !airborne;
                wheels[i].normal = up;
                wheels[i].point = position + rotation * wheels[i].local - up * wheels[i].radius;
                wheels[i].lateralSlipSpeed = airborne ? 0f : lateral;
            }
        }
    }
}
