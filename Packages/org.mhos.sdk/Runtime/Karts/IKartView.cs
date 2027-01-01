using UnityEngine;

namespace MHK.Karts
{
    /// <summary>What the kart visual and the race camera read from a live kart or a replayed ghost.</summary>
    public interface IKartView
    {
        /// <summary>Position and rotation of the chassis.</summary>
        Transform transform { get; }
        KartVisual Visual { get; }
        bool IsHuman { get; }
        /// <summary>False before the start and for knocked-out karts.</summary>
        bool ControlsEnabled { get; }
        /// <summary>True once the kart has finished or was knocked out.</summary>
        bool RaceOver { get; }
        KartInput CurrentInput { get; }
        /// <summary>Angle of the front wheels in degrees.</summary>
        float SteerAngle { get; }
        /// <summary>Steering from -1 for full left to 1 for full right.</summary>
        float SteerCommand01 { get; }
        /// <summary>Speed in metres per second along the direction the kart faces.</summary>
        float ForwardSpeed { get; }
        /// <summary>Forward speed without the speed scale of the engine class. Animation and camera thresholds use it.</summary>
        float ForwardSpeedOriginal { get; }
        /// <summary>
        /// Forward speed as a share of the normal top speed. Above 1 while boosted or downhill, negative in reverse.
        /// </summary>
        float SpeedFraction { get; }
        /// <summary>True for the physics tick in which the kart touches down after a jump.</summary>
        bool JustLanded { get; }
        /// <summary>Number of wheels on the ground.</summary>
        int GroundContacts { get; }
        /// <summary>Rotation in degrees that spinning effects add to the look of the kart.</summary>
        float SpinAngle { get; }
        float ScaleMultiplier { get; }
        float VerticalScale { get; }
        /// <summary>1 is opaque.</summary>
        float Opacity { get; }
        bool Burned { get; }
        /// <summary>Alpha is the strength of the tint. The burnt look wins over it.</summary>
        Color ModelTint { get; }
        /// <summary>Kart and driver are not drawn. Attached effects stay visible.</summary>
        bool Hidden { get; }
        bool WheelsHidden { get; }
        /// <summary>Null when no active effect bobs.</summary>
        Modding.BodyBob BodyBob { get; }
        /// <summary>Extra horizontal field of view in degrees from boosts.</summary>
        float CameraFovBoost { get; }
        /// <summary>Offset the camera follows while an earthquake shakes the kart.</summary>
        Vector3 QuakeOffset { get; }
        /// <summary>True for parts of an attached effect. They stay opaque when the kart fades.</summary>
        bool IsEffectAttachment(Transform t);
    }
}
