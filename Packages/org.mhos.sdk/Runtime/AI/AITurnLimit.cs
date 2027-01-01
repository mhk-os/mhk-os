using MHK.Karts;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Works out how fast a kart can take a bend and how hard it can brake before one.</summary>
    internal sealed class AITurnLimit
    {
        const int Samples = 48;
        const float TopSpeedRange = 2.5f;
        const float MinWheelbase = 0.1f, WheelbaseSmoothing = 0.05f;
        const float MinMargin = 0.1f, MinMass = 0.1f;
        const float RebuildTolerance = 0.02f;
        const float MinSteerAngle = 0.5f, MaxSteerAngle = 80f;
        const float MinBrake = 0.05f, MinGravity = 0.1f, MinBrakeDownforce = 1e-5f, MaxBrakeExponent = 20f;
        const float YawShare = 0.9f;

        readonly float[] steerRadius = new float[Samples + 1];
        float speedStep;
        float wheelbase;
        float margin = 1f;
        float gripPerFriction;
        float gravity, downforcePerMass;
        float brakePerLoad;
        float maxYawRate = float.PositiveInfinity;
        KartPhysicsProfile builtProfile;
        float builtWheelbase, builtSteer, builtTop;

        /// <summary>True once the kart's wheelbase has been measured.</summary>
        public bool Ready => builtProfile != null && speedStep > 0f;

        /// <summary>Seconds the wheel takes from straight to full lock.</summary>
        public float LockTime => Ready && builtProfile.steeringSpeed > 0f ? builtProfile.maxSteeringAngle / builtProfile.steeringSpeed : 0f;

        /// <summary>
        /// Call it every step. The wheelbase can only be measured while all four wheels touch the ground. The shares
        /// are the parts of grip and braking the driver plans to use.
        /// </summary>
        public void Refresh(Kart kart, float topSpeed, float radiusMargin, float gripShare, float brakeShare)
        {
            var p = kart.Physics.Profile;
            if (p == null) return;
            MeasureWheelbase(kart);
            if (wheelbase <= 0f) return;
            margin = Mathf.Max(MinMargin, radiusMargin);
            UpdateGrip(kart, p, gripShare, brakeShare);
            var steer = kart.Effects.SteeringMultiplier;
            if (TableUpToDate(p, steer, topSpeed)) return;
            BuildSteerTable(p, steer, topSpeed);
        }

        /// <summary>Highest speed in m/s for a bend. Infinite when any speed holds, 0 when the bend is too tight.</summary>
        public float SpeedFor(float bendRadius, float friction)
        {
            var r = bendRadius / margin;
            return Mathf.Min(SteeringSpeed(r), Mathf.Min(GripSpeed(r, friction), maxYawRate * r));
        }

        /// <summary>Turn radius in metres at full lock, 0 until <see cref="Ready"/>.</summary>
        public float LockRadius(float speed)
        {
            if (!Ready) return 0f;
            var x = Mathf.Clamp(Mathf.Abs(speed) / speedStep, 0f, Samples);
            var i = Mathf.Min((int)x, Samples - 1);
            return Mathf.Lerp(steerRadius[i], steerRadius[i + 1], x - i);
        }

        /// <summary>Steering from -1 to 1 that follows a curvature in 1/m, positive to the right. 0 until <see cref="Ready"/>.</summary>
        public float SteerShare(float curvature, float speed)
        {
            if (!Ready || builtSteer <= 0f || builtProfile.maxSteeringAngle <= 0f) return 0f;
            var p = builtProfile;
            var angle = Mathf.Atan(wheelbase * curvature) * Mathf.Rad2Deg * (1f + p.steeringWashout * Mathf.Pow(Mathf.Abs(speed), p.steeringWashoutPower));
            return Mathf.Clamp(angle / (builtSteer * p.maxSteeringAngle), -1f, 1f);
        }

        /// <summary>
        /// Highest speed in m/s from which the kart can brake to <paramref name="target"/> within
        /// <paramref name="distance"/> metres.
        /// </summary>
        public float SpeedBefore(float target, float distance)
        {
            if (distance <= 0f) return target;
            var g = Mathf.Max(MinGravity, gravity);
            var bc = brakePerLoad * downforcePerMass;
            if (bc < MinBrakeDownforce) return Mathf.Sqrt(target * target + 2f * brakePerLoad * g * distance);
            var load = (g + downforcePerMass * target * target) * Mathf.Exp(Mathf.Min(MaxBrakeExponent, 2f * bc * distance));
            return Mathf.Sqrt(Mathf.Max(0f, (load - g) / downforcePerMass));
        }

        /// <summary>Braking distance in metres, with speeds in m/s.</summary>
        public float BrakingDistance(float speed, float target)
        {
            if (speed <= target) return 0f;
            var g = Mathf.Max(MinGravity, gravity);
            var bc = brakePerLoad * downforcePerMass;
            if (bc < MinBrakeDownforce) return (speed * speed - target * target) / (2f * brakePerLoad * g);
            return Mathf.Log((g + downforcePerMass * speed * speed) / (g + downforcePerMass * target * target)) / (2f * bc);
        }

        void MeasureWheelbase(Kart kart)
        {
            var phys = kart.Physics;
            if (!phys.WheelOnGround(0) || !phys.WheelOnGround(1) || !phys.WheelOnGround(2) || !phys.WheelOnGround(3)) return;
            var axle = 0.5f * (phys.WheelContactPoint(0) + phys.WheelContactPoint(1) - phys.WheelContactPoint(2) - phys.WheelContactPoint(3));
            var measured = Mathf.Abs(Vector3.Dot(axle, kart.transform.forward));
            if (measured > MinWheelbase) wheelbase = wheelbase <= 0f ? measured : Mathf.Lerp(wheelbase, measured, WheelbaseSmoothing);
        }

        void UpdateGrip(Kart kart, KartPhysicsProfile p, float gripShare, float brakeShare)
        {
            gripPerFriction = gripShare * p.lateralFrictionCoeffRear * kart.Effects.GripMultiplier;
            gravity = Physics.gravity.magnitude * kart.Effects.GravityMultiplier;
            var mass = Mathf.Max(MinMass, kart.Physics.Body.mass);
            downforcePerMass = Mathf.Max(0f, p.downforceCoefficient) / mass;
            var wheelLoad = mass * gravity * 0.25f;
            var front = AxleBrake(p.rollFrictionCoeffFront, p.rollFrictionCoeffLockedFront, p.brakeCoefficientFront, p.maxBrakeFront, wheelLoad);
            var rear = AxleBrake(p.rollFrictionCoeffRear, p.rollFrictionCoeffLockedRear, p.brakeCoefficientRear, p.maxBrakeRear, wheelLoad);
            brakePerLoad = Mathf.Max(MinBrake, brakeShare * 0.5f * (front + rear));
            maxYawRate = p.angularVelCollisionLimit > 0f && p.angularVelCollisionDamping > p.angularVelDamping
                ? YawShare * p.angularVelCollisionLimit
                : float.PositiveInfinity;
        }

        /// <summary>Must match the brake friction in KartPhysics.ComputeFrictionLimits.</summary>
        static float AxleBrake(float rolling, float locked, float coefficient, float maxBrake, float wheelLoad)
        {
            var brake = Mathf.Max(0f, coefficient);
            return rolling * brake * wheelLoad > maxBrake ? locked * brake : rolling * brake;
        }

        bool TableUpToDate(KartPhysicsProfile p, float steer, float topSpeed) =>
            p == builtProfile && Mathf.Abs(wheelbase - builtWheelbase) <= RebuildTolerance * builtWheelbase && steer == builtSteer
            && Mathf.Abs(topSpeed - builtTop) <= RebuildTolerance * builtTop;

        void BuildSteerTable(KartPhysicsProfile p, float steer, float topSpeed)
        {
            builtProfile = p;
            builtWheelbase = wheelbase;
            builtSteer = steer;
            builtTop = topSpeed;
            speedStep = Mathf.Max(1f, topSpeed) * TopSpeedRange / Samples;
            for (var i = 0; i <= Samples; i++)
            {
                var v = i * speedStep;
                var angle = p.maxSteeringAngle * steer / (1f + p.steeringWashout * Mathf.Pow(v, p.steeringWashoutPower));
                steerRadius[i] = wheelbase / Mathf.Tan(Mathf.Clamp(angle, MinSteerAngle, MaxSteerAngle) * Mathf.Deg2Rad);
                if (i > 0 && steerRadius[i] < steerRadius[i - 1]) steerRadius[i] = steerRadius[i - 1];
            }
        }

        float SteeringSpeed(float r)
        {
            if (r >= steerRadius[Samples]) return float.PositiveInfinity;
            if (r <= steerRadius[0]) return 0f;
            int lo = 0, hi = Samples;
            while (hi - lo > 1)
            {
                var mid = (lo + hi) >> 1;
                if (steerRadius[mid] <= r) lo = mid; else hi = mid;
            }
            var span = steerRadius[hi] - steerRadius[lo];
            var t = span > 1e-5f ? (r - steerRadius[lo]) / span : 0f;
            return (lo + t) * speedStep;
        }

        float GripSpeed(float r, float friction)
        {
            var k = gripPerFriction * Mathf.Max(0f, friction);
            if (k <= 0f) return 0f;
            var den = 1f - r * k * downforcePerMass;
            return den <= 1e-4f ? float.PositiveInfinity : Mathf.Sqrt(r * k * gravity / den);
        }
    }
}
