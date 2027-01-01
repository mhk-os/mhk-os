using System.Collections.Generic;
using MHK.Core;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Hides everything beyond the track's render distance in fog and skips drawing the Scenery layer there. Other layers
    /// are still drawn, so the ground never has holes.
    /// </summary>
    internal static partial class RenderDistance
    {
        /// <summary>Share of the render distance at which the fog starts to close.</summary>
        const float FadeFrom = 0.7f;
        const int LayerCount = 32;

        [NoAutoStaticsCleanup] static readonly List<Camera> cameras = new();
        [AutoStaticsCleanup] static TrackRuntime track;
        [AutoStaticsCleanup] static float farClip, sceneryRadius;

        /// <summary>
        /// Call this with the track scene active, after the variant was applied and the camera's far clip was set.
        /// </summary>
        public static void Begin(Camera camera, TrackRuntime runtime)
        {
            track = runtime;
            farClip = camera.farClipPlane;
            sceneryRadius = LargestSceneryRadius(runtime);
            var color = RenderSettings.fog ? RenderSettings.fogColor : runtime.backgroundColor;
            Shader.SetGlobalColor(MHKLitIds.ViewFogColor, color.linear);
            cameras.Clear();
            cameras.Add(camera);
            Refresh();
        }

        /// <summary>Gives another camera of the race the same culling.</summary>
        public static void Add(Camera camera)
        {
            cameras.Add(camera);
            Refresh();
        }

        /// <summary>Applies the player's render distance setting. Does nothing outside a race.</summary>
        public static void Refresh()
        {
            if (track == null) return;
            var authored = track.renderDistance > 0f ? track.renderDistance : farClip;
            var distance = Mathf.Min(farClip, track.SkyHidesDistance ? authored : authored * GraphicsQuality.RenderDistanceScale);
            var distances = new float[LayerCount];
            distances[GameLayers.Scenery] = distance < farClip ? distance + sceneryRadius : 0f;
            foreach (var camera in cameras)
            {
                if (camera == null) continue;
                camera.layerCullDistances = distances;
                camera.layerCullSpherical = true;
            }
            var start = distance * FadeFrom;
            Shader.SetGlobalVector(MHKLitIds.ViewFog, track.SkyHidesDistance ? Vector4.zero : new Vector4(start, 1f / (distance - start), 0f, 0f));
        }

        public static void End()
        {
            track = null;
            cameras.Clear();
            Shader.SetGlobalVector(MHKLitIds.ViewFog, Vector4.zero);
        }

        /// <summary>Added to the culling distance, because Unity measures it to the centre of a renderer's bounds.</summary>
        static float LargestSceneryRadius(TrackRuntime runtime)
        {
            var radius = 0f;
            foreach (var root in runtime.gameObject.scene.GetRootGameObjects())
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                if (renderer.gameObject.layer == GameLayers.Scenery) radius = Mathf.Max(radius, renderer.bounds.extents.magnitude);
            return radius;
        }
    }
}
