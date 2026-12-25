using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Kind of ground. Karts respawn when they touch Deadly and fall on Drop. Wall is never used as ground, and the other
    /// kinds are for driving on.
    /// </summary>
    public enum SurfaceKind { Road, Grass, Sand, Dirt, Ice, Water, Mud, Snow, Wall, Deadly, Drop, Boost }

    public static class SurfaceKindExtensions
    {
        public static bool IsWall(this SurfaceKind kind) => kind == SurfaceKind.Wall;

        public static bool IsFall(this SurfaceKind kind) => kind is SurfaceKind.Drop or SurfaceKind.Deadly;

        /// <summary>Whether karts and items must never be placed on this ground.</summary>
        public static bool IsUnsafeGround(this SurfaceKind kind) => kind is SurfaceKind.Wall or SurfaceKind.Drop or SurfaceKind.Deadly;
    }

    /// <summary>Sets the grip, dust, skid marks and sound of the colliders on this object and below it. Colliders without one are plain road.</summary>
    [AddComponentMenu("MHK/Track/Track Surface")]
    public partial class TrackSurface : MonoBehaviour
    {
        [Tooltip("Kind of ground. Walls, drops, deadly ground and water also affect respawns, computer drivers and items.")]
        public SurfaceKind kind = SurfaceKind.Road;
        [Tooltip("Multiplies the sideways grip of the tyres. Lower values make karts drift more.")]
        public float lateralFriction = 1f;
        [Tooltip("Multiplies the grip for braking and accelerating.")]
        public float rollFriction = 1f;
        [Tooltip("Slows karts down and plays the offroad sound if Surface Sound is empty. Leave it off where the road itself is made of this ground.")]
        public bool offroad;
        [Tooltip("Colour of the dust that tyres and digging items throw up.")]
        public Color dustColor = new(0.6f, 0.5f, 0.35f, 0.6f);

        [Header("Skid marks and dust")]
        [Tooltip("Colour and opacity of skid marks.")]
        public Color skidColor = new(0f, 0f, 0f, 0.5f);
        [Tooltip("Sideways slip of all wheels added up, in metres per second, at which skid marks and the skid sound start. Scales with the engine class.")]
        public float minSkidEnergy = 10f;
        [Tooltip("Sideways slip of all wheels added up, in metres per second, at which skid marks and the skid sound are strongest. Scales with the engine class.")]
        public float maxSkidEnergy = 20f;
        [Tooltip("Tyres throw up dust on this surface.")]
        public bool dust;
        [Tooltip("Dust particles per second from each rear wheel while the kart moves.")]
        public float dustBaseRate;
        [Tooltip("Extra dust particles per second at the upper speed of Dust Speed Range.")]
        public float dustSpeedRate = 20f;
        [Tooltip("Speeds in metres per second between which Dust Speed Rate goes from none to full. They scale with the engine class.")]
        public Vector2 dustSpeedRange = new(5f, 40f);
        [Tooltip("Extra dust particles per second while the kart slides hard.")]
        public float dustSkidRate = 35f;
        [Tooltip("Share of the kart's speed that dust starts with, from 0 to 1.")]
        public float dustVelocityFactor = 0.7f;

        [Header("Surface sound")]
        [Tooltip("Sound looped while a kart drives on this surface. It gets louder with speed.")]
        public AudioClip surfaceSound;
        [Tooltip("Volume of Surface Sound.")]
        [Range(0f, 1f)] public float surfaceSoundVolume = 1f;

        [AutoStaticsCleanup] static readonly Dictionary<Collider, TrackSurface> ByCollider = new();
        [AutoStaticsCleanup] static TrackRuntime cacheTrack;

        /// <summary>Surface of a collider or its parents, null for plain road. Results are kept while the track is loaded.</summary>
        public static TrackSurface Of(Collider collider)
        {
            if (collider == null) return null;
            var track = TrackRuntime.Current;
            if (track == null) return collider.GetComponentInParent<TrackSurface>();
            if (cacheTrack != track)
            {
                ByCollider.Clear();
                cacheTrack = track;
            }
            if (!ByCollider.TryGetValue(collider, out var surface))
            {
                surface = collider.GetComponentInParent<TrackSurface>();
                ByCollider[collider] = surface;
            }
            return surface;
        }

        /// <summary>Scale of the tyres' slip angle. It grows as the grip falls, so karts drift more.</summary>
        public static float SlipAngleScaleFor(float lateralFriction) =>
            Mathf.Clamp(Mathf.Pow(Mathf.Max(lateralFriction, 0.01f) / 0.5f, -1.2f), 0.35f, 2.5f);

        /// <summary>Sets friction, dust and offroad to defaults for the kind.</summary>
        [ContextMenu("Apply defaults for kind")]
        public void ApplyDefaults()
        {
            (lateralFriction, rollFriction) = kind switch
            {
                SurfaceKind.Grass => (0.2f, 0.2f),
                SurfaceKind.Sand => (0.5f, 0.5f),
                SurfaceKind.Dirt => (0.5f, 0.5f),
                SurfaceKind.Mud => (0.3f, 0.3f),
                SurfaceKind.Snow => (0.3f, 0.35f),
                SurfaceKind.Ice => (0.35f, 0.5f),
                SurfaceKind.Water => (0.3f, 0.3f),
                _ => (1f, 1f),
            };
            dust = kind is SurfaceKind.Sand or SurfaceKind.Dirt or SurfaceKind.Snow;
            offroad = kind is SurfaceKind.Grass or SurfaceKind.Sand or SurfaceKind.Dirt or SurfaceKind.Mud or SurfaceKind.Snow
                or SurfaceKind.Water;
        }
    }
}
