using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>Finds stretches of a racing line with no road under them, such as jumps.</summary>
    public static partial class TrackGaps
    {
        /// <summary>Metres between two samples along a line.</summary>
        public const float Step = 1f;
        const float ProbeAbove = 3f, ProbeDepth = 20f, JumpDepth = 6f;

        [AutoStaticsCleanup] static readonly Dictionary<TrackPath, bool[]> Cache = new();
        [AutoStaticsCleanup] static TrackRuntime cacheTrack;

        /// <summary>The first call for a line samples all of it.</summary>
        public static bool IsGap(TrackRuntime track, TrackPath line, float distance)
        {
            if (track == null || line == null || line.Count < 2) return false;
            var samples = Samples(track, line);
            var d = line.closed ? line.WrapDistance(distance) : Mathf.Clamp(distance, 0f, line.Length);
            return samples[Mathf.Clamp(Mathf.FloorToInt(d / Step), 0, samples.Length - 1)];
        }

        /// <summary>Call this after the nodes of a line changed.</summary>
        public static void Forget(TrackPath line) => Cache.Remove(line);

        static bool[] Samples(TrackRuntime track, TrackPath line)
        {
            if (cacheTrack != track)
            {
                Cache.Clear();
                cacheTrack = track;
            }
            if (Cache.TryGetValue(line, out var samples)) return samples;
            samples = new bool[Mathf.Max(1, Mathf.CeilToInt(line.Length / Step) + 1)];
            TrackMinimap segments = null;
            if (line == track.MainPath && track.Portals.Count > 0) segments = new TrackMinimap(line, track.Portals);
            for (var i = 0; i < samples.Length; i++)
            {
                var point = line.GetPoint(Mathf.Min(i * Step, line.Length));
                samples[i] = IsGapAt(track, point) && (segments == null || segments.SegmentAt(point) >= 0);
            }
            Cache[line] = samples;
            return samples;
        }

        static bool IsGapAt(TrackRuntime track, Vector3 point)
        {
            if (!GroundProbe.Down(point, ProbeAbove, ProbeDepth, track.groundMask, out var hit)) return true;
            if (hit.distance - ProbeAbove > JumpDepth) return true;
            var surface = TrackSurface.Of(hit.collider);
            return surface != null && surface.kind.IsFall();
        }
    }
}
