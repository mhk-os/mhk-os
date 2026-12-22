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
    /// <summary>
    /// Sky dome that stays where the scene placed it and surrounds the whole track, as in TINcan, MHK3 and MHK Thunder
    /// (MHK2 and MHK Extra centred theirs on the camera: <see cref="FollowCameraPosition"/>). At track load the race
    /// camera's far clip is raised to reach the dome from anywhere near the racing lines. The unfogged shell writes
    /// depth to hide geometry outside it; smaller sun flares glow over the shell, before the world is drawn.
    /// </summary>
    [DefaultExecutionOrder(999)] // After the chase camera, before WeatherEffect draws its camera-relative rain.
    public sealed partial class WorldSkyDome : MonoBehaviour
    {
        // Source games whose engines kept the sky dome in the world. Their tracks imported by older SDKs carry a
        // FollowCameraPosition instead.
        static readonly string[] WorldSkyGames = { "tincan", "mhk3", "mhkt" };
        // Parts at least this wide (fraction of the widest part) form the dome's shell, as in FollowCameraPosition.
        const float ShellMinWidth = 0.5f;
        // Race, intro and attract cameras stay this close (m) to a racing line.
        const float CameraReach = 50f;

        readonly List<Material> copies = new();

        [Tooltip("Optional second environment in world space. Keep the boundary away from the driving camera, e.g. between two linked gates.")]
        public Bounds region;
        [Tooltip("Renderers visible only inside the region. Disable the second sky in the scene, but leave scenery on for baking.")]
        public Renderer[] interior;
        [Tooltip("Renderers visible only outside the region, including the default sky.")]
        public Renderer[] exterior;
        [Tooltip("Keep the region dry in the cover map and stop precipitation and storm sounds when the camera enters.")]
        public bool sheltered;
        [Tooltip("Panoramas: horizontal turns, vertical scale (horizon to zenith), U and V offset. Zero turns keeps mesh UVs.")]
        public Vector4 exteriorPanorama, interiorPanorama;
        [Tooltip("Distances in metres where a full panorama begins and finishes hiding the world. Leave at zero for a solid depth shell.")]
        public Vector2 panoramaFog;
        public bool FadesToSky => panoramaFog.y > panoramaFog.x;

        /// <summary>A world reached via a portal. Its panorama replaces the main sky inside the bounds.</summary>
        [Serializable]
        public struct Region
        {
            public Bounds bounds;
            public Renderer sky;
            public bool sheltered;
        }

        [Tooltip("For several non-overlapping worlds, assign a default sky and one renderer per region instead of an interior and exterior pair.")]
        public Renderer defaultSky;
        public Region[] regions;
        int current = -1;

        internal bool HasRegions => regions is { Length: > 0 } || interior is { Length: > 0 };
        internal bool HasShelter => sheltered || regions != null && Array.Exists(regions, r => r.sheltered);

        /// <summary>Roofs to add to the weather cover map, including the original two-world format.</summary>
        public IEnumerable<Bounds> ShelteredRegions
        {
            get
            {
                if (sheltered) yield return region;
                if (regions == null) yield break;
                foreach (var r in regions) if (r.sheltered) yield return r.bounds;
            }
        }

        // Zero is the world between portals. The linked camera and the main camera query this independently.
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

        /// <summary>Switch skies and distant scenery on a change of region. Also used for offline preview cameras.</summary>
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

        /// <summary>Whether the engine of <paramref name="sourceGame"/> (a pack id) kept its sky domes in the world.</summary>
        public static bool IsWorldSkyGame(string sourceGame) =>
            Array.Exists(WorldSkyGames, g => string.Equals(g, sourceGame, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Prepares the world sky domes of the loaded track <paramref name="scene"/>, before the race camera is set up.
        /// On a track of a world sky game a <see cref="FollowCameraPosition"/> becomes a world sky dome first.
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
                        follow.enabled = false; // no LateUpdate before the deferred destroy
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

        /// <summary>Creates a camera-relative sky from the active weather material. The caller owns the returned material.</summary>
        public Material CreatePanorama(Material source, Shader horizon, Vector4 projection)
        {
            var panorama = new Material(horizon) { mainTexture = source.mainTexture, color = source.color };
            panorama.SetVector("_Horizon", projection);
            if (FadesToSky)
            {
                // The opaque depth copy is available just before transparents, including in the exit camera.
                panorama.renderQueue = (int)RenderQueue.GeometryLast + 1;
                panorama.EnableKeyword("_PANORAMA_FOG");
                panorama.SetVector("_PanoramaFog", panoramaFog);
                panorama.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }
            return panorama;
        }

        // Draw the shell before the world, with real depth: nearer track geometry covers it, farther geometry cannot.
        // Flares draw immediately after the shell and ignore its depth (their source meshes can lie outside it).
        // The world still draws after the flares, so they never paint over nearer track geometry. Weather cover ignores
        // both queues, which remain below Geometry.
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

        /// <summary>Smaller sky parts are additive flares, rather than the depth-occluding shell.</summary>
        public static bool IsOverlay(Bounds part, float shellWidth) => Width(part) < shellWidth * ShellMinWidth;

        /// <summary>
        /// Configures an owned MHK/Lit material for a world sky. Importers pass their material assets; the runtime
        /// passes private copies, so older bundles work without changing their source assets.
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
            // These opaque-queue flares must not seed the depth prepass (MHK/Lit's DepthOnly writes unconditionally).
            material.SetShaderPassEnabled("DepthOnly", !overlay);
            material.SetOverrideTag("RenderType", overlay ? "Transparent" : "Opaque");
        }

        static float Width(Bounds b) => Mathf.Max(b.size.x, b.size.z);

        // Where cameras can be: around the racing lines, else anywhere in the dome.
        static Bounds CameraArea(TrackRuntime runtime, Bounds dome)
        {
            if (!runtime.HasMainPath) return dome;
            var area = runtime.MainPath.WorldBounds;
            foreach (var alt in runtime.Routes)
                if (alt != null && alt.Count > 0) area.Encapsulate(alt.WorldBounds);
            area.Expand(2f * CameraReach);
            return area;
        }

        // Upper bound of the distance between a point in a and one in b.
        static float FarthestDistance(Bounds a, Bounds b) => Vector3.Max(b.max - a.min, a.max - b.min).magnitude;

        void OnDestroy()
        {
            foreach (var m in copies) Destroy(m);
        }
    }
}
