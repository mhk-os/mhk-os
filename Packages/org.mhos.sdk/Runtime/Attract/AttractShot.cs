using System;
using MHK.Core;
using UnityEngine;

namespace MHK.Attract
{
    /// <summary>Kinds of camera shots in the menu's background race.</summary>
    public enum AttractShotKind
    {
        [Tooltip("The race camera behind a kart, in one of its driving views.")]
        Chase,
        [Tooltip("Circles a kart while looking at it.")]
        Orbit,
        [Tooltip("Looks steeply down at a kart and the karts around it.")]
        Overhead,
        [Tooltip("Stands beside the racing line ahead of a kart and turns to watch it pass.")]
        Trackside,
        [Tooltip("Flies along the racing line and overtakes a kart while keeping it in view.")]
        Flyby,
    }

    /// <summary>One camera shot of the menu's background race.</summary>
    [Serializable]
    public class AttractShot
    {
        public AttractShotKind kind;
        [Tooltip("Relative chance to be picked next. 0 means never.")]
        [Min(0f)] public float weight = 1f;
        [Tooltip("Shortest and longest length of the shot in seconds.")]
        public Vector2 seconds = new(5f, 8f);
        [Tooltip("Seconds of the blend from the previous shot. 0 is a hard cut.")]
        [Min(0f)] public float blendSeconds;
        [Tooltip("Driving view of a Chase shot. Pov hides the kart.")]
        public CameraMode view = CameraMode.Close;
        [Tooltip("Metres from the kart for Orbit and Overhead, from the road edge for Trackside and from the racing line for Flyby.")]
        public float distance = 6f;
        [Tooltip("Height in metres, above the kart for Orbit and Overhead and above the ground for Trackside and Flyby.")]
        public float height = 2f;
        [Tooltip("Degrees per second around the kart for Orbit. Metres per second faster than the kart for Flyby.")]
        public float speed = 20f;
        [Tooltip("Seconds until the kart reaches a Trackside camera, or seconds behind the kart where a Flyby starts.")]
        [Min(0f)] public float lead = 2.5f;
        [Tooltip("Horizontal field of view in degrees. 0 uses the default of the settings, or the race camera's own for Chase.")]
        [Min(0f)] public float fov;
    }
}
