using System;
using UnityEngine;

namespace MHK.Ghosts
{
    /// <summary>On/off states of a <see cref="GhostFrame"/>. The values are stored in ghost files.</summary>
    [Flags]
    public enum GhostFrameFlags
    {
        None = 0,
        ControlsEnabled = 1,
        /// <summary>The kart finished or was eliminated.</summary>
        RaceOver = 2,
        LookBack = 4,
        Burned = 8,
        /// <summary>The kart was teleported at this tick, so playback does not interpolate from the tick before.</summary>
        Cut = 16,
        Headlights = 32,
        /// <summary>The model is spinning, even when the spin angle happens to be zero.</summary>
        Spinning = 64,
    }

    /// <summary>The input the physics used at one tick, for simulating the run again. The values are stored in ghost files.</summary>
    [Flags]
    public enum GhostInputKeys
    {
        None = 0,
        SteerLeft = 1,
        SteerRight = 2,
        Throttle = 4,
        Brake = 8,
        /// <summary>The race holds the kart with full brakes, for example during the countdown.</summary>
        Parked = 16,
        Fire = 32,
        LookBack = 64,
        Respawn = 128,
    }

    /// <summary>State of the recorded kart at one physics tick. Frame 0 is the start signal.</summary>
    public struct GhostFrame
    {
        public Vector3 position;
        public Quaternion rotation;
        /// <summary>World velocity in m/s.</summary>
        public Vector3 velocity;
        /// <summary>Speed along the kart's forward axis in m/s.</summary>
        public float forwardSpeed;
        /// <summary>Front wheel angle in degrees.</summary>
        public float steerAngle;
        /// <summary>Steering from -1 to 1, as a share of full lock.</summary>
        public float steerCommand;
        /// <summary>The driver's analog input, used by the visuals.</summary>
        public float inputSteer, inputThrottle, inputBrake;
        public GhostInputKeys keys;
        public GhostFrameFlags flags;
        /// <summary>Number of wheels on the ground.</summary>
        public int contacts;
        /// <summary>Extra yaw of the model in degrees while an effect spins it.</summary>
        public float spinAngle;
        public float scale, verticalScale, opacity;
        /// <summary>Degrees the active effects add to the camera's field of view.</summary>
        public float fovBoost;

        public bool Has(GhostFrameFlags f) => (flags & f) != 0;
    }
}
