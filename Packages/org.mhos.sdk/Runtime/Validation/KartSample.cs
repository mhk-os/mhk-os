using System;
using MHK.Karts;
using UnityEngine;

namespace MHK.Validation
{
    [Flags]
    public enum KartSampleFlags : byte
    {
        None = 0,
        /// <summary>The kart was respawned since the previous sample.</summary>
        Cut = 1,
        /// <summary>The kart obeyed its driver. Not set before GO.</summary>
        ControlsEnabled = 2,
        /// <summary>The kart has finished.</summary>
        RaceOver = 4,
    }

    /// <summary>Keys held during a physics step. The values must match the input keys of the ghost format.</summary>
    [Flags]
    public enum KartKeys : byte
    {
        None = 0,
        SteerLeft = 1,
        SteerRight = 2,
        Throttle = 4,
        Brake = 8,
        /// <summary>The race holds the kart with full brakes.</summary>
        Parked = 16,
        All = SteerLeft | SteerRight | Throttle | Brake | Parked,
    }

    /// <summary>State of a recorded ghost at one physics tick.</summary>
    public struct KartSample
    {
        /// <summary>Physics ticks since GO.</summary>
        public int tick;
        public Vector3 position;
        public Quaternion rotation;
        /// <summary>World velocity in m/s after the kart's step, before the physics engine moved it.</summary>
        public Vector3 velocity;
        /// <summary>Number of wheels on the ground, or -1 when unknown.</summary>
        public int contacts;
        /// <summary>Steering from -1 at full left to 1 at full right.</summary>
        public float steerCommand;
        /// <summary>Keys held from this tick until the next sample.</summary>
        public KartKeys keys;
        public KartSampleFlags flags;
        /// <summary>Active status effects as bits of an <see cref="EffectSet"/>.</summary>
        public ulong effects;

        public bool Has(KartSampleFlags f) => (flags & f) != 0;

        public KartInput Input => new()
        {
            steer = (keys & KartKeys.SteerLeft) != 0 ? -1f : (keys & KartKeys.SteerRight) != 0 ? 1f : 0f,
            throttle = (keys & KartKeys.Throttle) != 0 ? 1f : 0f,
            brake = (keys & KartKeys.Brake) != 0 ? 1f : 0f,
            parked = (keys & KartKeys.Parked) != 0,
        };
    }

    /// <summary>A problem found in a recorded run. The time is in seconds since GO.</summary>
    public readonly struct Violation
    {
        public readonly Online.FlagReason reason;
        public readonly int tick;
        public readonly float time;
        public readonly string detail;

        public Violation(Online.FlagReason reason, int tick, float time, string detail)
        {
            this.reason = reason;
            this.tick = tick;
            this.time = time;
            this.detail = detail;
        }

        public override string ToString() => $"{reason} at {time:0.00} s: {detail}";
    }
}
