using System.Collections.Generic;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>What a collider means to a kart driving into it.</summary>
    internal enum ObstacleKind : byte
    {
        /// <summary>Not in the way, like floors or the tops of platforms.</summary>
        Plain,
        /// <summary>A wall or steep scenery.</summary>
        Wall,
        /// <summary>A kinematic body or one too heavy to push.</summary>
        Body,
        /// <summary>A light prop the kart can plough through.</summary>
        Loose,
    }

    /// <summary>Sorts colliders into obstacle kinds for computer drivers, cached for the current track.</summary>
    internal static partial class AIObstacleClassifier
    {
        /// <summary>Scenery with a normal y below this counts as steep.</summary>
        public const float SteepNormalY = 0.6f;
        /// <summary>Ground with a normal y of at least this can be driven on.</summary>
        public const float DrivableNormalY = 0.8f;

        [AutoStaticsCleanup] static readonly Dictionary<Collider, ObstacleKind> Kinds = new();
        [AutoStaticsCleanup] static TrackRuntime cacheTrack;
        [AutoStaticsCleanup] static float cacheLooseMass;

        /// <summary>
        /// Call it before <see cref="Classify"/>. The cache starts over when the track or <paramref name="looseMass"/>
        /// changes.
        /// </summary>
        public static void Prepare(float looseMass)
        {
            if (cacheTrack == TrackRuntime.Current && cacheLooseMass == looseMass) return;
            Kinds.Clear();
            cacheTrack = TrackRuntime.Current;
            cacheLooseMass = looseMass;
        }

        public static ObstacleKind Classify(in RaycastHit hit)
        {
            var collider = hit.collider;
            if (!Kinds.TryGetValue(collider, out var kind))
            {
                kind = KindOf(collider);
                Kinds[collider] = kind;
            }
            var ny = hit.normal.y;
            return kind switch
            {
                ObstacleKind.Wall => ObstacleKind.Wall,
                ObstacleKind.Body or ObstacleKind.Loose => ny < DrivableNormalY ? kind : ObstacleKind.Plain,
                _ => ny < SteepNormalY && ny > -SteepNormalY ? ObstacleKind.Wall : ObstacleKind.Plain,
            };
        }

        public static bool IsWall(Collider collider)
        {
            var surface = TrackSurface.Of(collider);
            return surface != null && surface.kind.IsWall();
        }

        static ObstacleKind KindOf(Collider collider)
        {
            if (IsWall(collider)) return ObstacleKind.Wall;
            var body = collider.attachedRigidbody;
            if (body == null) return ObstacleKind.Plain;
            return !body.isKinematic && body.mass <= cacheLooseMass ? ObstacleKind.Loose : ObstacleKind.Body;
        }
    }
}
