using System;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>
    /// Weight, engine, tyres and steering of a kart. Positions and sizes use X for forward, Y for up and Z for right.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Kart Physics Profile", fileName = "KartPhysics")]
    public class KartPhysicsProfile : ScriptableObject
    {
        /// <summary>One point of the torque curve.</summary>
        [Serializable]
        public struct TorquePoint
        {
            [Tooltip("Engine speed in rpm.")]
            public float rpm;
            [Tooltip("Engine torque at this engine speed at full throttle, per kilogram of mass.")]
            public float torque;
            [Tooltip("How strongly the engine brakes at this engine speed without throttle.")]
            public float engineBraking;
        }

        static readonly Vector3[] DefaultWheelOffsets =
        {
            new(0.542f, -0.1f, -0.46f), new(0.542f, -0.1f, 0.46f),
            new(-0.487f, -0.1f, -0.46f), new(-0.487f, -0.1f, 0.46f),
        };

        [Header("Chassis")]
        [Tooltip("Mass in kilograms.")]
        public float mass = 20f;
        [Tooltip("Half the length, height and width of the chassis box in metres.")]
        public Vector3 chassisSize = new(0.625f, 0.2f, 0.555f);
        [Tooltip("Centre of mass relative to the kart in metres.")]
        public Vector3 centerOfMass = new(0.05f, 0f, 0f);
        [Tooltip("Centre of the chassis box relative to the kart in metres.")]
        public Vector3 chassisCollOffset = new(0.0875f, 0f, 0f);

        [Header("Wheels")]
        [Tooltip("Radius of the front wheels in metres.")]
        public float wheelsRadiusFront = 0.2f;
        [Tooltip("Radius of the rear wheels in metres.")]
        public float wheelsRadiusRear = 0.2f;
        [Tooltip("Stiffness of the front suspension per kilogram of mass.")]
        public float wheelsStiffnessFront = 20000f;
        [Tooltip("Stiffness of the rear suspension per kilogram of mass.")]
        public float wheelsStiffnessRear = 20000f;
        [Tooltip("Damping of the front suspension per kilogram of mass.")]
        public float wheelsDampingFront = 200f;
        [Tooltip("Damping of the rear suspension per kilogram of mass.")]
        public float wheelsDampingRear = 200f;
        [Tooltip("Sideways grip of the front tyres.")]
        public float lateralFrictionCoeffFront = 2.2f;
        [Tooltip("Sideways grip of the rear tyres. Less than at the front makes the rear slide out sooner.")]
        public float lateralFrictionCoeffRear = 2.2f;
        [Tooltip("Grip of the front tyres when braking and accelerating.")]
        public float rollFrictionCoeffFront = 4.4f;
        [Tooltip("Grip of the rear tyres when braking and accelerating.")]
        public float rollFrictionCoeffRear = 2.2f;
        [Tooltip("Braking grip of the front tyres once they lock.")]
        public float rollFrictionCoeffLockedFront = 1f;
        [Tooltip("Braking grip of the rear tyres once they lock.")]
        public float rollFrictionCoeffLockedRear = 0.5f;
        [Tooltip("Wheel centres relative to the kart in metres, in the order front left, front right, rear left, rear right.")]
        public Vector3[] wheelCollOffsets = (Vector3[])DefaultWheelOffsets.Clone();
        [Tooltip("Strength of the front brakes. 0 turns them off.")]
        public float brakeCoefficientFront = 1f;
        [Tooltip("Strength of the rear brakes. 0 turns them off.")]
        public float brakeCoefficientRear = 1f;
        [Tooltip("Braking force in newtons above which a front wheel locks.")]
        public float maxBrakeFront = 1f;
        [Tooltip("Braking force in newtons above which a rear wheel locks.")]
        public float maxBrakeRear = 1f;
        [Tooltip("Share of the engine torque that drives the front wheels. 0 means they are not driven.")]
        public float torqueCoefficientFront;
        [Tooltip("Share of the engine torque that drives the rear wheels. 0 means they are not driven.")]
        public float torqueCoefficientRear = 1f;

        [Header("Gears")]
        [Tooltip("Ratio of each forward gear, starting with the first. A higher ratio pulls harder and reaches a lower speed.")]
        public float[] gears = { 1f, 1f, 0.75f, 0.5f };
        [Tooltip("Ratio of the reverse gear.")]
        public float gearReverse = 3f;
        [Tooltip("Ratio applied on top of every gear. A higher value accelerates harder and lowers the top speed.")]
        public float diffRatio = 6f;
        [Tooltip("Engine speed in rpm above which the kart shifts up.")]
        public float changeUpRpm = 4000f;

        [Header("Torque curve")]
        [Tooltip("Engine torque at different engine speeds, sorted by rpm. The last point limits the top speed.")]
        public TorquePoint[] torqueCurve =
        {
            new() { rpm = 0, torque = 1.4f, engineBraking = 0f },
            new() { rpm = 2000, torque = 1f, engineBraking = 0f },
            new() { rpm = 4000, torque = 0.6f, engineBraking = 0.2f },
            new() { rpm = 6000, torque = 0f, engineBraking = 2f },
        };

        [Header("Misc")]
        [Tooltip("How much the front wheels turn less at speed. 0 keeps the full angle at any speed.")]
        public float steeringWashout = 0.03f;
        [Tooltip("How quickly Steering Washout grows with speed.")]
        public float steeringWashoutPower = 1.6f;
        [Tooltip("Air resistance. It grows with the square of the speed.")]
        public float dragCoefficient;
        [Tooltip("Force that presses the kart onto the ground. It grows with the square of the speed.")]
        public float downforceCoefficient = 0.5f;
        [Tooltip("How fast the steering turns while a key is held, in degrees per second.")]
        public float steeringSpeed = 170f;
        [Tooltip("How fast the steering returns to the centre, in degrees per second.")]
        public float steeringRestSpeed = 600f;
        [Tooltip("Largest steering angle in degrees.")]
        public float maxSteeringAngle = 40f;
        [Tooltip("How fast the throttle opens and closes. At 10 it takes a tenth of a second.")]
        public float accelerationSpeed = 10f;
        [Tooltip("How fast the brakes engage and release. At 10 it takes a tenth of a second.")]
        public float brakeSpeed = 100f;
        [Tooltip("How evenly grip is shared between the wheels. At 0 each tyre grips by its own load, at 1 all tyres grip by the average load.")]
        public float frictionEqualizer = 0.8f;
        [Tooltip("How strongly rotation slows down while the kart turns slower than Angular Vel Collision Limit.")]
        public float angularVelDamping = 2f;
        [Tooltip("Rotation speed in radians per second from which Angular Vel Collision Damping applies.")]
        public float angularVelCollisionLimit = 2f;
        [Tooltip("How strongly rotation slows down above that limit. It keeps spins slow.")]
        public float angularVelCollisionDamping = 12f;
        [Tooltip("Extra force that turns the kart for each degree of steering while it rolls forwards.")]
        public float extraSteeringTorque = 3f;
        [Tooltip("Extra force that turns the kart when the steering changes, for each degree of change.")]
        public float extraSteeringTorqueImpulse;
        [Tooltip("How strongly the kart is turned back upright when it tilts.")]
        public float uprightTorqueFactor = 100f;

        [Header("More handling")]
        [Tooltip("Angle in degrees a tyre can slip sideways on gravel before it reaches full grip. Other surfaces scale it. 0 gives rigid tyres that grip fully until they slide.")]
        [Min(0f)] public float lateralSlipAngle;
        [Tooltip("How much Extra Steering Torque drops on slippery ground. At 0 it stays the same, which makes the rear slide out on sand, grass and snow.")]
        [Range(0f, 1f)] public float steeringTorqueGripFollow = 1f;
        [Tooltip("How strongly slopes pull on the kart while it is on the ground. 1 is real gravity and lower values make steep ramps easier. A track can override it.")]
        [Range(0f, 1f)] public float slopeGravityFactor = 0.25f;
        [Tooltip("How quickly the kart drops back to its top speed after a boost. Higher values are faster, and at 0 it only slows down on its own.")]
        [Min(0f)] public float boostOverspeedDecay = 2.5f;

        /// <summary>Wheels are ordered front left, front right, rear left, rear right.</summary>
        public static Vector3 DefaultWheelOffset(int wheel) => DefaultWheelOffsets[wheel];

        public void EvaluateTorque(float rpm, out float torque, out float engineBraking)
        {
            var c = torqueCurve;
            if (c == null || c.Length == 0) { torque = 0; engineBraking = 0; return; }
            if (rpm <= c[0].rpm) { torque = c[0].torque; engineBraking = c[0].engineBraking; return; }
            for (var i = 1; i < c.Length; i++)
            {
                if (rpm <= c[i].rpm)
                {
                    var t = Mathf.InverseLerp(c[i - 1].rpm, c[i].rpm, rpm);
                    torque = Mathf.Lerp(c[i - 1].torque, c[i].torque, t);
                    engineBraking = Mathf.Lerp(c[i - 1].engineBraking, c[i].engineBraking, t);
                    return;
                }
            }
            torque = c[^1].torque;
            engineBraking = c[^1].engineBraking;
        }
    }
}
