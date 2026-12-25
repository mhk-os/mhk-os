using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Draws an object that moves in physics steps smoothly between its last two poses. It must run before all other
    /// scripts, because it puts the simulated pose back at the start of a step.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class PoseInterpolation : MonoBehaviour
    {
        Vector3 previousPosition, simulatedPosition;
        Quaternion previousRotation = Quaternion.identity, simulatedRotation = Quaternion.identity;
        bool valid;

        /// <summary>Position of the last simulated step. The transform may show an interpolated one.</summary>
        public Vector3 SimulatedPosition => valid ? simulatedPosition : transform.position;

        /// <summary>How far the current frame lies between the last physics step and the next, from 0 to 1.</summary>
        public static float StepShare
        {
            get
            {
                var dt = (double)Time.fixedDeltaTime;
                return dt > 0.0 ? (float)System.Math.Min(System.Math.Max((Time.timeAsDouble - Time.fixedTimeAsDouble) / dt, 0.0), 1.0) : 1f;
            }
        }

        /// <summary>Takes over the current transform without blending, after a spawn or a teleport.</summary>
        public void Snap()
        {
            transform.GetPositionAndRotation(out simulatedPosition, out simulatedRotation);
            previousPosition = simulatedPosition;
            previousRotation = simulatedRotation;
            valid = true;
        }

        /// <summary>Records the pose at the end of a physics step.</summary>
        public void Capture()
        {
            if (!valid)
            {
                Snap();
                return;
            }
            previousPosition = simulatedPosition;
            previousRotation = simulatedRotation;
            transform.GetPositionAndRotation(out simulatedPosition, out simulatedRotation);
        }

        void FixedUpdate()
        {
            if (valid) transform.SetPositionAndRotation(simulatedPosition, simulatedRotation);
        }

        void Update()
        {
            if (!valid) return;
            var share = StepShare;
            transform.SetPositionAndRotation(Vector3.LerpUnclamped(previousPosition, simulatedPosition, share),
                Quaternion.SlerpUnclamped(previousRotation, simulatedRotation, share));
        }
    }
}
