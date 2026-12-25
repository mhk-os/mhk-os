using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MHK.Race
{
    /// <summary>Sky dome that stays where it is in the scene, with optional extra skies for other areas of the track.</summary>
    /// <remarks>Must run after the chase camera and before weather effects.</remarks>
    [DefaultExecutionOrder(999)]
    [AddComponentMenu("MHK/Track/World Sky Dome")]
    public sealed partial class WorldSkyDome : MonoBehaviour
    {
        static readonly string[] WorldSkyGames = { "tincan", "mhk3", "mhkt" };
        const float ShellMinWidth = 0.5f;
        const float CameraReach = 50f;

        readonly List<Material> copies = new();

        [Tooltip("World area with its own sky, such as the one behind a portal. Cameras should only enter it through a portal.")]
        public Bounds region;
        [Tooltip("Renderers shown only while the camera is inside Region. Switch the second sky off in the scene, but leave scenery on for baking.")]
        public Renderer[] interior;
        [Tooltip("Renderers shown only while the camera is outside Region, including the main sky.")]
        public Renderer[] exterior;
        [Tooltip("Keeps Region dry and stops rain and storm sounds while the camera is inside.")]
        public bool sheltered;
        [Tooltip("Draws the sky texture as a panorama around the camera. X is the number of repeats around the horizon, Y the vertical scale, Z and W the texture offset. An X of zero turns it off.")]
        public Vector4 exteriorPanorama, interiorPanorama;
        [Tooltip("Distances in metres between which the track fades into the panorama. Zero turns the fade off.")]
        public Vector2 panoramaFog;
        public bool FadesToSky => panoramaFog.y > panoramaFog.x;

        /// <summary>An area of the track with its own sky.</summary>
        [Serializable]
        public struct Region
        {
            [Tooltip("World area where this sky is shown.")]
            public Bounds bounds;
            [Tooltip("Renderer of the sky.")]
            public Renderer sky;
            [Tooltip("Keeps the area dry and stops rain and storm sounds while the camera is inside.")]
            public bool sheltered;
        }

        [Tooltip("Sky shown outside all Regions. Needed when Regions has entries.")]
        public Renderer defaultSky;
        [Tooltip("Areas with their own sky. They must not overlap. When set, Region, Interior and Exterior no longer switch the sky.")]
        public Region[] regions;
        int current = -1;

        internal bool HasRegions => regions is { Length: > 0 } || interior is { Length: > 0 };
        internal bool HasShelter => sheltered || regions != null && Array.Exists(regions, r => r.sheltered);

        /// <summary>Areas that the weather cover map must treat as covered.</summary>
        public IEnumerable<Bounds> ShelteredRegions
        {
            get
            {
                if (sheltered) yield return region;
                if (regions == null) yield break;
                foreach (var r in regions) if (r.sheltered) yield return r.bounds;
            }
        }

        internal int RegionAt(Vector3 eye)
        {
            if (regions is not { Length: > 0 }) return region.Contains(eye) ? 1 : 0;
            for (var i = 0; i < regions.Length; i++)
                if (regions[i].bounds.Contains(eye)) return i + 1;
            return 0;
        }

        internal bool IsSheltered(int index) => index > 0 && (regions is { Length: > 0 } ? regions[index - 1].sheltered : sheltered);

        [AutoStaticsCleanup] static WorldSkyDome shelter;

        internal static bool Sheltered => shelter != null;

        void OnDisable()
        {
            if (shelter == this) shelter = null;
            current = -1;
        }

        void Start()
        {
            if (!HasRegions) enabled = false;
        }

        void LateUpdate()
        {
            var camera = Camera.main;
            if (camera != null) SetView(camera.transform.position);
        }

        /// <summary>Shows the sky and scenery that belong to a camera position.</summary>
        public void SetView(Vector3 eye)
        {
            if (!HasRegions) return;
            var next = RegionAt(eye);
            if (current == next) return;
            if (Application.isPlaying)
            {
                if (IsSheltered(next)) shelter = this;
                else if (shelter == this) shelter = null;
            }
            if (regions is { Length: > 0 })
            {
                if (current < 0)
                    foreach (var r in regions) r.sky.enabled = false;
                else if (current > 0) regions[current - 1].sky.enabled = false;
                defaultSky.enabled = next == 0;
                if (next > 0) regions[next - 1].sky.enabled = true;
            }
            else
            {
                foreach (var r in interior) if (r != null) r.enabled = next != 0;
                foreach (var r in exterior) if (r != null) r.enabled = next == 0;
            }
            current = next;
        }

        /// <summary>Whether tracks from this game keep their sky fixed in the world.</summary>
        public static bool IsWorldSkyGame(string sourceGame) =>
            Array.Exists(WorldSkyGames, g => string.Equals(g, sourceGame, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Prepares the sky domes of a loaded track. Call it before the race camera is set up, because it can raise the far
        /// clip of the track.
        /// </summary>
        public static void Apply(Scene scene, TrackDefinition track, TrackRuntime runtime, GameConfig config)
        {
            var anchor = track != null && IsWorldSkyGame(track.SourceGame);
            var lit = config != null ? config.litShader : null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (anchor)
                    foreach (var follow in root.GetComponentsInChildren<FollowCameraPosition>(true))
                    {
                        if (!follow.TryGetComponent<WorldSkyDome>(out _)) follow.gameObject.AddComponent<WorldSkyDome>();
                        follow.enabled = false;
                        follow.RestorePlacement();
                        Destroy(follow);
                    }
                foreach (var dome in root.GetComponentsInChildren<WorldSkyDome>(true))
                    dome.Prepare(runtime, lit, config != null ? config.horizonShader : null);
            }
        }

        void Prepare(TrackRuntime runtime, Shader lit, Shader horizon)
        {
            var renderers = GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            var widest = 0f;
            foreach (var r in renderers)
            {
                bounds.Encapsulate(r.bounds);
                widest = Mathf.Max(widest, Width(r.bounds));
            }
            runtime.farClip = Mathf.Max(runtime.farClip, FarthestDistance(CameraArea(runtime, bounds), bounds));
            if (FadesToSky)
            {
                runtime.renderDistance = panoramaFog.y;
                runtime.SkyHidesDistance = true;
            }
            var made = new Dictionary<(Material, bool), Material>();
            foreach (var r in renderers)
            {
                var overlay = IsOverlay(r.bounds, widest);
                var materials = r.sharedMaterials;
                var projection = interior != null && Array.IndexOf(interior, r) >= 0 ? interiorPanorama : exteriorPanorama;
                for (var i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (projection.x == 0f || horizon == null || !horizon.isSupported || source == null)
                    {
                        materials[i] = SkyMaterial(source, overlay, lit, made);
                        continue;
                    }
                    var panorama = CreatePanorama(source, horizon, projection);
                    copies.Add(panorama);
                    materials[i] = panorama;
                }
                r.sharedMaterials = materials;
            }
        }

        /// <summary>Creates a panorama material from a sky material. The caller must destroy it.</summary>
        public Material CreatePanorama(Material source, Shader horizon, Vector4 projection)
        {
            var panorama = new Material(horizon) { mainTexture = source.mainTexture, color = source.color };
            panorama.SetVector("_Horizon", projection);
            if (FadesToSky)
            {
                panorama.renderQueue = (int)RenderQueue.GeometryLast + 1;
                panorama.EnableKeyword("_PANORAMA_FOG");
                panorama.SetVector("_PanoramaFog", panoramaFog);
                panorama.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }
            return panorama;
        }

        Material SkyMaterial(Material source, bool overlay, Shader lit, Dictionary<(Material, bool), Material> made)
        {
            if (source == null || source.shader == null || source.shader.name != MHKLitIds.ShaderName) return source;
            if (made.TryGetValue((source, overlay), out var copy)) return copy;
            copy = new Material(source) { name = source.name + " (world sky)" };
            if (lit != null) copy.shader = lit;
            ConfigureMaterial(copy, overlay);
            made.Add((source, overlay), copy);
            copies.Add(copy);
            return copy;
        }

        /// <summary>Whether a sky part is too small to belong to the dome itself. Such parts are drawn as glowing flares.</summary>
        public static bool IsOverlay(Bounds part, float shellWidth) => Width(part) < shellWidth * ShellMinWidth;

        /// <summary>
        /// Sets up a material for the sky. The dome is drawn before the world and writes depth, and flares follow right
        /// after it without depth.
        /// </summary>
        public static void ConfigureMaterial(Material material, bool overlay)
        {
            if (material == null || material.shader == null || material.shader.name != MHKLitIds.ShaderName) return;
            material.renderQueue = (int)RenderQueue.Geometry - 100 + (overlay ? 1 : 0);
            material.SetFloat(MHKLitIds.Fog, 0f);
            material.SetFloat(MHKLitIds.SrcBlend, (float)BlendMode.One);
            material.SetFloat(MHKLitIds.DstBlend, overlay ? (float)BlendMode.One : (float)BlendMode.Zero);
            material.SetFloat(MHKLitIds.ZWrite, overlay ? 0f : 1f);
            material.SetFloat(MHKLitIds.ZTest, overlay ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual);
            material.SetShaderPassEnabled("DepthOnly", !overlay);
            material.SetOverrideTag("RenderType", overlay ? "Transparent" : "Opaque");
        }

        static float Width(Bounds b) => Mathf.Max(b.size.x, b.size.z);

        static Bounds CameraArea(TrackRuntime runtime, Bounds dome)
        {
            if (!runtime.HasMainPath) return dome;
            var area = runtime.MainPath.WorldBounds;
            foreach (var alt in runtime.Routes)
                if (alt != null && alt.Count > 0) area.Encapsulate(alt.WorldBounds);
            area.Expand(2f * CameraReach);
            return area;
        }

        static float FarthestDistance(Bounds a, Bounds b) => Vector3.Max(b.max - a.min, a.max - b.min).magnitude;

        void OnDestroy()
        {
            foreach (var m in copies) Destroy(m);
        }
    }
}
