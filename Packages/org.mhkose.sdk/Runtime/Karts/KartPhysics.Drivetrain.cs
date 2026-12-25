using MHK.Core;
using UnityEngine;

namespace MHK.Karts
{
    public partial class KartPhysics
    {
        public const float MinSpeedScale = 0.05f;
        const float MaxSpeedScale = 4f;
        const float MinClassFactor = 0.1f;
        const float RpmPerWheelSpin = 0.08333f;
        const float RadPerSecToRpm = 9.5493f;
        const float FallbackMaxSpeed = 30f, FallbackMaxRpm = 6000f;
        const int BisectionSteps = 40;
        const float LinearDamping = 0.01f;

        /// <summary>Speed scale of the current engine class. 1 outside play mode.</summary>
        public static float GlobalSpeedScale
        {
            get
            {
                var root = Application.isPlaying ? GameRoot.Instance : null;
                if (root == null || root.Config == null) return 1f;
                return root.Config.SpeedScale(root.Session != null ? root.Session.difficulty : Difficulty.Medium);
            }
        }

        static float OffroadResistance => TryConfig(out var c) ? c.offroadResistance : 0.15f;
        static float AirHeadingAlign => TryConfig(out var c) ? c.airHeadingAlign : 0f;
        static float AirSteerRate => TryConfig(out var c) ? c.airSteerRate : 0f;
        static float DriveTorqueScale => TryConfig(out var c) ? Mathf.Max(0.1f, c.driveTorqueScale) : 1f;

        static bool TryConfig(out GameConfig config)
        {
            var root = GameRoot.Instance;
            config = root != null ? root.Config : null;
            return config != null;
        }

        static float ClampClassFactor(float classFactor) => Mathf.Max(MinClassFactor, classFactor);
        static float ClampSpeedScale(float speedScale) => Mathf.Clamp(speedScale, MinSpeedScale, MaxSpeedScale);
        static float DiffRatio(KartPhysicsProfile p, float classFactor, float speedScale) => p.diffRatio / (classFactor * speedScale);

        static float DriveTorque(KartPhysicsProfile p, float rpm, float throttle, float classFactor, float torqueScale)
        {
            p.EvaluateTorque(rpm, out var t, out _);
            return Mathf.Clamp01(throttle) * t * classFactor * torqueScale * p.mass;
        }

        static float EngineBraking(KartPhysicsProfile p, float rpm, float throttle)
        {
            p.EvaluateTorque(rpm, out _, out var e);
            return (1f - Mathf.Clamp01(throttle)) * e * p.mass;
        }

        /// <summary>Speed in metres per second in top gear at the end of the torque curve.</summary>
        public float MaxSpeed() => RedlineSpeed(effects != null ? effects.MaxSpeedMultiplier : 1f);

        float RedlineSpeed(float maxSpeedMultiplier) => RedlineSpeed(profile, ClassFactor, SpeedScale, maxSpeedMultiplier);

        /// <summary>
        /// Speed in metres per second in top gear at the end of the torque curve. Speed pads raise a kart to it.
        /// </summary>
        public static float RedlineSpeed(KartPhysicsProfile p, float classFactor, float speedScale, float maxSpeedMultiplier = 1f)
        {
            if (p == null) return FallbackMaxSpeed;
            var maxRpm = p.torqueCurve.Length > 0 ? p.torqueCurve[^1].rpm : FallbackMaxRpm;
            var top = p.gears.Length > 0 ? p.gears[^1] : 1f;
            var diff = DiffRatio(p, ClampClassFactor(classFactor), ClampSpeedScale(speedScale));
            return maxRpm * p.wheelsRadiusRear / (top * diff * RadPerSecToRpm) * maxSpeedMultiplier;
        }

        /// <summary>
        /// Strongest acceleration in metres per second squared the engine can give, before grip, drag and slopes.
        /// </summary>
        public static float MaxDriveAcceleration(KartPhysicsProfile p, float classFactor, float speedScale, float torqueScale)
        {
            if (p == null || p.gears == null || p.gears.Length == 0 || p.mass <= 0f) return 0f;
            var f = ClampClassFactor(classFactor);
            var s = ClampSpeedScale(speedScale);
            var diff = DiffRatio(p, f, s);
            var wheelForce = p.torqueCoefficientFront / Mathf.Max(0.01f, p.wheelsRadiusFront)
                             + p.torqueCoefficientRear / Mathf.Max(0.01f, p.wheelsRadiusRear);
            var peak = 0f;
            foreach (var point in p.torqueCurve) peak = Mathf.Max(peak, DriveTorque(p, point.rpm, 1f, f, torqueScale));
            var gear = 0f;
            foreach (var g in p.gears) gear = Mathf.Max(gear, Mathf.Abs(g));
            return gear * diff * peak * (s * s) * Mathf.Abs(wheelForce) / p.mass;
        }

        void ApplyBoostOverspeed(ref StepFrame s)
        {
            if (s.fx.speedBoost) boostOverspeed = true;
            if (!boostOverspeed) return;
            var excess = ForwardSpeed - RedlineSpeed(Mathf.Max(1f, s.fx.maxSpeed));
            if (excess <= 0f)
            {
                boostOverspeed = s.fx.speedBoost;
                return;
            }
            if (s.contacts > 0) s.force -= s.fwd * (s.p.boostOverspeedDecay * s.m * excess * (s.contacts / 4f));
        }

        /// <summary>
        /// Speed in metres per second a kart settles at on flat ground at full throttle. Resistance is 0 on road.
        /// </summary>
        public static float FlatTopSpeed(KartPhysicsProfile p, float classFactor, float speedScale, float torqueScale, float resistance = 0f)
        {
            if (p == null || p.gears == null || p.gears.Length == 0) return 0f;
            var model = new FlatSpeedModel(p, ClampClassFactor(classFactor), ClampSpeedScale(speedScale), torqueScale, resistance);
            var g = 0;
            while (true)
            {
                var v = model.Equilibrium(g);
                if (g < p.gears.Length - 1 && model.Rpm(g, v) > p.changeUpRpm) g++;
                else return v;
            }
        }

        /// <summary>Finds the speed scale at which the kart reaches the given top speed in metres per second.</summary>
        public static float SpeedScaleFor(KartPhysicsProfile reference, float classFactor, float topSpeed, float torqueScale)
        {
            float lo = MinSpeedScale, hi = MaxSpeedScale;
            for (var i = 0; i < BisectionSteps; i++)
            {
                var mid = 0.5f * (lo + hi);
                if (FlatTopSpeed(reference, classFactor, mid, torqueScale) < topSpeed) lo = mid;
                else hi = mid;
            }
            return 0.5f * (lo + hi);
        }

        readonly struct FlatSpeedModel
        {
            const float MaxSearchSpeed = 1000f;
            const float SearchSteps = 400f;

            readonly KartPhysicsProfile p;
            readonly float f, s, diff, wheelForce, drag, torqueScale;

            public FlatSpeedModel(KartPhysicsProfile p, float f, float s, float torqueScale, float resistance)
            {
                this.p = p;
                this.f = f;
                this.s = s;
                this.torqueScale = torqueScale;
                diff = DiffRatio(p, f, s);
                wheelForce = p.torqueCoefficientFront / Mathf.Max(0.01f, p.wheelsRadiusFront)
                             + p.torqueCoefficientRear / Mathf.Max(0.01f, p.wheelsRadiusRear);
                drag = Mathf.Abs(p.dragCoefficient) + Mathf.Max(0f, resistance) / s;
            }

            public float Rpm(int gear, float v) => Mathf.Abs(p.gears[gear] * diff * 2f * v / Mathf.Max(0.01f, p.wheelsRadiusRear) * Mathf.Rad2Deg * RpmPerWheelSpin);

            float Net(int gear, float v)
            {
                var drive = p.gears[gear] * diff * DriveTorque(p, Rpm(gear, v), 1f, f, torqueScale) * (s * s) * wheelForce;
                return drive - (LinearDamping * p.mass * v + drag * v * v);
            }

            /// <summary>Highest speed at which the engine still balances the resistance.</summary>
            public float Equilibrium(int gear)
            {
                var hi = 1f;
                while (Net(gear, hi) >= 0f && hi < MaxSearchSpeed) hi *= 2f;
                var step = hi / SearchSteps;
                var lo = hi;
                while (lo > 0f && Net(gear, lo) < 0f) lo -= step;
                if (lo <= 0f) return 0f;
                var up = lo + step;
                for (var i = 0; i < BisectionSteps; i++)
                {
                    var mid = 0.5f * (lo + up);
                    if (Net(gear, mid) >= 0f) lo = mid;
                    else up = mid;
                }
                return lo;
            }
        }
    }
}
