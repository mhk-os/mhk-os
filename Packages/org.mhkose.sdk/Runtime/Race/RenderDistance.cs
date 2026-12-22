using System.Collections.Generic;
using MHK.Core;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// How far the race camera sees on a track. The fog closes completely at that distance (MHKViewFog.hlsl) and the
    /// <see cref="GameLayers.Scenery"/> wholly beyond it is culled. Both measure from the eye, whatever the field of view
    /// and the quality level's LOD bias. Everything on other layers is still drawn, so the ground never leaves a hole.
    /// The player's setting scales the track's distance (<see cref="GraphicsQuality.RenderDistanceScale"/>).
    /// </summary>
    internal static partial class RenderDistance
    {
        /// <summary>Share of the distance where the hard end of the fog begins.</summary>
        const float FadeFrom = 0.7f;
        const int LayerCount = 32;

        [NoAutoStaticsCleanup] static readonly List<Camera> cameras = new();
        [AutoStaticsCleanup] static TrackRuntime track;
        [AutoStaticsCleanup] static float farClip, sceneryRadius;

        /// <summary>
        /// Sets up <paramref name="camera"/>, whose far clip plane is final, for the loaded track. Run it with the track
        /// scene active and its variant applied.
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

        /// <summary>Gives another camera of the running race the same culling (the view through a portal).</summary>
        public static void Add(Camera camera)
        {
            cameras.Add(camera);
            Refresh();
        }

        /// <summary>
        /// Matches the running race to the player's setting. Nothing happens outside a race. A sky that hides the distance
        /// itself (<see cref="WorldSkyDome.FadesToSky"/>) keeps its own distance and needs no fog.
        /// </summary>
        public static void Refresh()
        {
            if (track == null) return;
            var authored = track.renderDistance > 0f ? track.renderDistance : farClip;
            var distance = Mathf.Min(farClip, track.SkyHidesDistance ? authored : authored * GraphicsQuality.RenderDistanceScale);
            // Unity culls a layer by the distance to the centre of a renderer's bounds.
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

        /// <summary>Ends the race's render distance and turns the hard end of the fog off.</summary>
        public static void End()
        {
            track = null;
            cameras.Clear();
            Shader.SetGlobalVector(MHKLitIds.ViewFog, Vector4.zero);
        }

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
