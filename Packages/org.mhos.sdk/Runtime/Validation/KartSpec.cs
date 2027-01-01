using MHK.Core;
using MHK.Karts;
using UnityEngine;

namespace MHK.Validation
{
    /// <summary>Physics of a checked kart and the limits that follow from them.</summary>
    public sealed class KartSpec
    {
        public readonly KartPhysicsProfile profile;
        public readonly float classFactor, speedScale, torqueScale;
        /// <summary>Top speed in m/s on a flat road without effects.</summary>
        public readonly float flatTopSpeed;
        /// <summary>Speed in m/s at the redline of the top gear without effects. Speed pads bring a kart up to this.</summary>
        public readonly float redlineSpeed;
        /// <summary>Largest engine acceleration in m/s² without effects.</summary>
        public readonly float maxDriveAcceleration;
        /// <summary>Box of the chassis relative to the kart.</summary>
        public readonly Vector3 chassisCentre, chassisHalfExtents;

        public KartSpec(KartPhysicsProfile profile, float classFactor, float speedScale, float torqueScale)
        {
            this.profile = profile;
            this.classFactor = classFactor;
            this.speedScale = speedScale;
            this.torqueScale = torqueScale;
            flatTopSpeed = Mathf.Max(1f, KartPhysics.FlatTopSpeed(profile, classFactor, speedScale, torqueScale));
            redlineSpeed = Mathf.Max(flatTopSpeed, KartPhysics.RedlineSpeed(profile, classFactor, speedScale));
            maxDriveAcceleration = KartPhysics.MaxDriveAcceleration(profile, classFactor, speedScale, torqueScale);
            KartPhysics.ChassisBox(profile, out chassisCentre, out chassisHalfExtents);
        }

        public static KartSpec ForEngineClass(KartPhysicsProfile profile, int engineClass, float speedScale)
        {
            var cfg = GameRoot.Instance.Config;
            return new KartSpec(profile, cfg.GetDifficulty((Difficulty)engineClass).engineClassFactor, speedScale, cfg.driveTorqueScale);
        }

        /// <summary>Whether both can share one simulated kart.</summary>
        public bool SamePhysics(KartSpec o) =>
            o != null && o.profile == profile && o.classFactor == classFactor && o.speedScale == speedScale && o.torqueScale == torqueScale;
    }
}
