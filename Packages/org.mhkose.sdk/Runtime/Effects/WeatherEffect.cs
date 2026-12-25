using System.Collections.Generic;
using MHK.Core;
using MHK.Race;
using MHK.Rendering;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MHK.Effects
{
    /// <summary>
    /// Fills the air around the race camera with snow, rain or sand. Use one per object and put a second kind of
    /// particle on a child.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    [AddComponentMenu("MHK/Effects/Weather Effect")]
    public class WeatherEffect : MonoBehaviour
    {
        /// <summary>Limit set by the 16-bit index buffer.</summary>
        public const int MaxParticles = 16000;

        [Tooltip("Camera the weather follows. Leave empty for the race camera.")]
        [SerializeField] Camera targetCamera;
        [Tooltip("Material with the MHK/Weather shader.")]
        [SerializeField] Material material;

        [Header("Volume")]
        [Tooltip("Number of particles at full quality.")]
        [Range(1, MaxParticles)] [SerializeField] int count = 1500;
        [Tooltip("Size in metres of the box around the camera that holds the particles. A larger box needs more particles to look as dense.")]
        [SerializeField] Vector3 area = new(30f, 16f, 30f);
        [Tooltip("Centre of the box relative to the camera, in metres to the right, up and forward.")]
        [SerializeField] Vector3 center = new(0f, 3f, 8f);
        [Tooltip("Part of the box in which particles fade towards its edge, as a share of its half size.")]
        [Range(0.05f, 1f)] [SerializeField] float edgeFade = 0.35f;
        [Tooltip("Particles closer to the camera than this many metres fade out.")]
        [Min(0.01f)] [SerializeField] float nearFade = 1f;
        [Tooltip("Share of the particles placed in a smaller box close to the camera. 0 spreads all of them evenly.")]
        [Range(0f, 1f)] [SerializeField] float nearShare;
        [Tooltip("How many times smaller the box close to the camera is.")]
        [Range(1, 8)] [SerializeField] int nearDivisor = 2;

        [Header("Motion")]
        [Tooltip("Falling speed in metres per second.")]
        [SerializeField] float fallSpeed = 1.2f;
        [Tooltip("How much the speed differs between particles, as a share of the speed.")]
        [Range(0f, 0.9f)] [SerializeField] float speedVariation = 0.3f;
        [Tooltip("Wind along the world axes in metres per second.")]
        [SerializeField] Vector3 wind = new(0.4f, 0f, 0.2f);
        [Tooltip("Radius in metres of the small circles a particle drifts in. 0 makes it fall straight.")]
        [Min(0f)] [SerializeField] float swayAmplitude = 0.25f;
        [Tooltip("Drift circles per second.")]
        [Min(0f)] [SerializeField] float swayFrequency = 0.5f;
        [Tooltip("How much gusts change the strength and direction of the wind. 0 keeps the wind steady.")]
        [Range(0f, 1f)] [SerializeField] float gust;
        [Tooltip("Typical length of a gust in seconds.")]
        [Min(0.5f)] [SerializeField] float gustPeriod = 3f;

        [Header("Look")]
        [Tooltip("Colour and opacity. It multiplies the material's texture.")]
        [SerializeField] Color color = new(1f, 1f, 1f, 0.85f);
        [Tooltip("Width and length of a particle in metres. A particle longer than it is wide becomes a streak along its path.")]
        [SerializeField] Vector2 size = new(0.06f, 0.06f);
        [Tooltip("How much the size differs between particles, as a share of the size.")]
        [Range(0f, 0.9f)] [SerializeField] float sizeVariation = 0.3f;
        [Tooltip("How much streaks slant towards a moving camera. 0 ignores the movement of the camera.")]
        [Range(0f, 1f)] [SerializeField] float cameraMotionStretch = 0.3f;

        [Header("Splashes")]
        [Tooltip("Number of splashes on the ground around the camera at full quality. 0 turns them off. Splashes need cover.")]
        [Range(0, MaxParticles)] [SerializeField] int splashCount;
        [Tooltip("Side length in metres of the square around the camera in which splashes land.")]
        [Min(1f)] [SerializeField] float splashArea = 24f;
        [Tooltip("Distance in metres from the camera forward to the centre of that square.")]
        [SerializeField] float splashAhead = 6f;
        [Tooltip("Seconds one splash lasts.")]
        [Min(0.05f)] [SerializeField] float splashLifetime = 0.35f;
        [Tooltip("Width and height of a splash in metres.")]
        [SerializeField] Vector2 splashSize = new(0.4f, 0.25f);
        [Tooltip("Opacity of the splashes, multiplied by the alpha of Color.")]
        [Range(0f, 2f)] [SerializeField] float splashOpacity = 1f;

        [Header("High graphics preset")]
        [Tooltip("Longest streak at high speed, as a multiple of its length. 0 keeps the length fixed.")]
        [Range(0f, 4f)] [SerializeField] float highStretch;
        [Tooltip("Replaces Camera Motion Stretch on the High graphics preset. 0 keeps using that value.")]
        [Range(0f, 1f)] [SerializeField] float highCameraMotionStretch;
        [Tooltip("How much brightness and opacity differ between particles.")]
        [Range(0f, 1f)] [SerializeField] float highBrightnessVariation;
        [Tooltip("How much particles light up when seen against the sun or during lightning.")]
        [Range(0f, 2f)] [SerializeField] float highBacklight;
        [Tooltip("Adds a second ring and a jet of water to the splashes.")]
        [SerializeField] bool highSplashes;
        [Tooltip("Number of particles used as soft sheets of rain in the distance. 0 turns them off.")]
        [Range(0, 1024)] [SerializeField] int sheetCount;
        [Tooltip("How many times wider the box of the sheets is than Area. Use 2, 4 or 8.")]
        [Range(2, 8)] [SerializeField] int sheetScale = 4;
        [Tooltip("Distance in metres at which sheets start to fade in. They are fully visible at twice the distance.")]
        [Min(1f)] [SerializeField] float sheetNear = 10f;
        [Tooltip("Width and height of a sheet in metres.")]
        [SerializeField] Vector2 sheetSize = new(9f, 12f);
        [Tooltip("Opacity of the sheets, multiplied by the alpha of Color.")]
        [Range(0f, 2f)] [SerializeField] float sheetOpacity = 0.4f;
        [Tooltip("Number of splashes used as low mist on the ground. 0 turns the mist off.")]
        [Range(0, 1024)] [SerializeField] int mistCount;
        [Tooltip("Seconds a patch of mist lasts, approximately.")]
        [Min(0.1f)] [SerializeField] float mistLifetime = 5f;
        [Tooltip("Side length in metres of the square around the camera that holds the mist.")]
        [Min(1f)] [SerializeField] float mistArea = 30f;
        [Tooltip("Width and height of a patch of mist in metres.")]
        [SerializeField] Vector2 mistSize = new(5f, 1.4f);
        [Tooltip("Opacity of the mist at its densest.")]
        [Range(0f, 1f)] [SerializeField] float mistOpacity = 0.1f;

        [Header("Cover")]
        [Tooltip("Objects that keep the weather out, such as roofs and tunnels. The weather falls everywhere when this is empty and Cover Track Visual is off.")]
        [SerializeField] Transform[] cover;
        [Tooltip("Also uses everything in the track's Visual group as cover. Useful in an overlay scene, which cannot reference the track.")]
        [SerializeField] bool coverTrackVisual;
        [Tooltip("Detail of the cover in metres. Smaller values follow edges more closely and use more memory.")]
        [Min(0.1f)] [SerializeField] float coverTexel = 1f;
        [Tooltip("Largest side of the cover map in pixels. Large tracks get less detail at this limit.")]
        [Range(64, 2048)] [SerializeField] int coverMaxResolution = 1024;
        [Tooltip("Height in metres above the cover at which particles disappear.")]
        [SerializeField] float coverBias = 0.1f;
        [Tooltip("Height in metres over which particles fade before they disappear.")]
        [Min(0.01f)] [SerializeField] float coverFade = 0.5f;
        [Tooltip("Counts cut-out materials such as leaves as cover. Their holes are ignored.")]
        [SerializeField] bool coverIncludesCutout;
        [Tooltip("Counts transparent surfaces such as water and ice as cover.")]
        [SerializeField] bool coverIncludesTransparent = true;

        [Header("Quality")]
        [Tooltip("Share of the particles and splashes drawn at each render resolution setting, in the order 720p, 1080p and native. 0 turns the weather off there.")]
        [SerializeField] float[] qualityScale = { 0.4f, 0.75f, 1f };

        const string SplashKeyword = "_WEATHER_SPLASH";

        static readonly int AreaId = Shader.PropertyToID("_WeatherArea");
        static readonly int CenterId = Shader.PropertyToID("_WeatherCenter");
        static readonly int OffsetId = Shader.PropertyToID("_WeatherOffset");
        static readonly int VelocityId = Shader.PropertyToID("_WeatherVelocity");
        static readonly int CameraVelocityId = Shader.PropertyToID("_WeatherCameraVelocity");
        static readonly int SizeId = Shader.PropertyToID("_WeatherSize");
        static readonly int NearId = Shader.PropertyToID("_WeatherNear");
        static readonly int SplashId = Shader.PropertyToID("_WeatherSplash");
        static readonly int SplashSizeId = Shader.PropertyToID("_WeatherSplashSize");
        static readonly int HighId = Shader.PropertyToID("_WeatherHigh");
        static readonly int SheetId = Shader.PropertyToID("_WeatherSheet");
        static readonly int SheetSizeId = Shader.PropertyToID("_WeatherSheetSize");
        static readonly int MistId = Shader.PropertyToID("_WeatherMist");
        static readonly int MistSizeId = Shader.PropertyToID("_WeatherMistSize");
        static readonly int CoverMapId = Shader.PropertyToID("_MHKWeatherCover");
        static readonly int CoverRectId = Shader.PropertyToID("_WeatherCoverRect");
        static readonly int CoverHeightId = Shader.PropertyToID("_WeatherCoverHeight");
        static readonly int CoverOnId = Shader.PropertyToID("_WeatherCoverOn");
        static readonly int CoverEncodeId = Shader.PropertyToID("_WeatherCoverEncode");

        /// <summary>
        /// Particle speeds are rounded to this fraction, so the movement can wrap around without a visible jump.
        /// </summary>
        const int SpeedSteps = 64;
        /// <summary>Has to match WEATHER_SWAY_STEPS in the MHK/Weather shader.</summary>
        const float SwayPeriod = Mathf.PI * 2f * 8f;
        /// <summary>Has to match WEATHER_SPLASH_CYCLES in the MHK/Weather shader.</summary>
        const int SplashCycles = 4096;
        const float CameraCutSpeed = 120f;
        const float CameraVelocitySharpness = 10f;
        const float BoundsPadding = 1f;
        const int CoverMinResolution = 16;
        const float CoverDepthPadding = 1f;
        /// <summary>Has to match WEATHER_SHEET_GROUND_DROP in the MHK/Weather shader.</summary>
        const float SheetGroundDrop = 3f;
        /// <summary>Has to match WEATHER_SHEET_SINK in the MHK/Weather shader.</summary>
        const float SheetSink = 1f;
        const float GustWrap = 4096f;
        const float GustNoiseGain = 3f;
        const float GustTurn = 25f;
        const float StretchFixedMin = 1f;

        Mesh mesh, splashMesh;
        MeshFilter meshFilter, splashFilter;
        MeshRenderer meshRenderer, splashRenderer;
        Material splashMaterial;
        int drawn = -1, splashDrawn = -1;
        MaterialPropertyBlock block;
        Vector3 offset;
        float swayPhase, splashClock, gustClock, sheetPhase;
        bool high;
        Camera lastCamera;
        Vector3 lastCameraPos;
        Vector3 cameraVelocity;
        RenderTexture coverMap;
        Vector4 coverRect, coverHeight;
        TrackRuntime coverTrack;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            meshRenderer = CreateRenderer("Weather particles", out meshFilter);
            splashRenderer = CreateRenderer("Weather splashes", out splashFilter);
            BuildMeshes();
        }

        /// <summary>
        /// Uses real renderers, because manual camera renders such as screenshots leave out meshes drawn with
        /// Graphics.RenderMesh.
        /// </summary>
        MeshRenderer CreateRenderer(string childName, out MeshFilter filter)
        {
            var child = new GameObject(childName) { hideFlags = HideFlags.DontSave, layer = gameObject.layer };
            child.transform.SetParent(transform, false);
            filter = child.AddComponent<MeshFilter>();
            var r = child.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
            r.enabled = false;
            return r;
        }

        void Start() => BuildCover();

        internal void HideForPortal(bool hide)
        {
            if (meshRenderer != null) meshRenderer.forceRenderingOff = hide;
            if (splashRenderer != null) splashRenderer.forceRenderingOff = hide;
        }

        void OnDisable()
        {
            if (meshRenderer != null) Hide();
        }

        void OnDestroy()
        {
            DestroyMeshes();
            if (splashMaterial != null) Destroy(splashMaterial);
            ReleaseCover();
        }

        void BuildMeshes()
        {
            mesh = BuildQuads(Mathf.Clamp(count, 1, MaxParticles), " particles");
            meshFilter.sharedMesh = mesh;
            splashMesh = splashCount > 0 ? BuildQuads(splashCount, " splashes") : null;
            splashFilter.sharedMesh = splashMesh;
            drawn = splashDrawn = -1;
        }

        void DestroyMeshes()
        {
            if (mesh != null) Destroy(mesh);
            if (splashMesh != null) Destroy(splashMesh);
        }

        Mesh BuildQuads(int n, string suffix)
        {
            var rng = new System.Random(n);
            var positions = new Vector3[n * 4];
            var uvs = new Vector4[n * 4];
            var indices = new ushort[n * 6];
            for (var i = 0; i < n; i++)
            {
                var seed = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble());
                var k = 1f + speedVariation * ((float)rng.NextDouble() * 2f - 1f);
                k = Mathf.Max(1, Mathf.RoundToInt(k * SpeedSteps)) / (float)SpeedSteps;
                var r = (float)rng.NextDouble();
                for (var c = 0; c < 4; c++)
                {
                    positions[i * 4 + c] = seed;
                    uvs[i * 4 + c] = new Vector4(c is 0 or 3 ? -1f : 1f, c < 2 ? -1f : 1f, k, r);
                }
                WriteQuadIndices(indices, i);
            }
            var quads = new Mesh { name = name + suffix, hideFlags = HideFlags.DontSave };
            quads.vertices = positions;
            quads.SetUVs(0, uvs);
            quads.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            quads.SetIndexBufferData(indices, 0, 0, indices.Length, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
            quads.subMeshCount = 1;
            quads.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontRecalculateBounds);
            quads.bounds = new Bounds(Vector3.one * 0.5f, Vector3.one);
            return quads;
        }

        static void WriteQuadIndices(ushort[] indices, int quad)
        {
            var v = (ushort)(quad * 4);
            indices[quad * 6] = v;
            indices[quad * 6 + 1] = (ushort)(v + 1);
            indices[quad * 6 + 2] = (ushort)(v + 2);
            indices[quad * 6 + 3] = v;
            indices[quad * 6 + 4] = (ushort)(v + 2);
            indices[quad * 6 + 5] = (ushort)(v + 3);
        }

        int WantedCount(int wanted, Mesh quads)
        {
            if (quads == null) return 0;
            var built = quads.vertexCount / 4;
            if (qualityScale == null || qualityScale.Length == 0) return Mathf.Min(wanted, built);
            var tier = Mathf.Min(GraphicsQuality.ResolutionTier, qualityScale.Length - 1);
            return Mathf.Clamp(Mathf.RoundToInt(wanted * Mathf.Max(0f, qualityScale[tier])), 0, built);
        }

        /// <summary>Has to run after the camera has moved, which the execution order of this class takes care of.</summary>
        void LateUpdate()
        {
            if (material == null || mesh == null) return;
            var cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null || !cam.isActiveAndEnabled || WorldSkyDome.Sheltered)
            {
                lastCamera = null;
                Hide();
                return;
            }
            if (coverTrackVisual && coverTrack != TrackRuntime.Current) BuildCover();
            high = GraphicsQuality.Tier == GraphicsPreset.High;
            SyncDrawnCount();
            var dt = Time.deltaTime;
            var velocity = AdvanceMotion(dt);
            var ct = cam.transform;
            TrackCameraVelocity(cam, ct.position, dt);
            if (drawn <= 0)
            {
                Hide();
                return;
            }
            if (coverMap != null && !coverMap.IsCreated()) BuildCover();
            UploadParameters(velocity);
            var heading = FitBounds(ct);
            UpdateSplashes(ct.position, heading);
        }

        void Hide()
        {
            meshRenderer.enabled = false;
            splashRenderer.enabled = false;
        }

        void SyncDrawnCount()
        {
            drawn = SetDrawn(mesh, WantedCount(count, mesh), drawn);
            splashDrawn = SetDrawn(splashMesh, WantedCount(splashCount, splashMesh), splashDrawn);
        }

        static int SetDrawn(Mesh quads, int wanted, int current)
        {
            if (wanted == current) return current;
            if (wanted > 0) quads.SetSubMesh(0, new SubMeshDescriptor(0, wanted * 6), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            return wanted;
        }

        Vector3 AdvanceMotion(float dt)
        {
            var velocity = GustyWind(dt);
            velocity.y -= fallSpeed;
            offset += velocity * dt;
            offset.x = Mathf.Repeat(offset.x, Mathf.Max(0.01f, area.x) * SpeedSteps);
            offset.y = Mathf.Repeat(offset.y, Mathf.Max(0.01f, area.y) * SpeedSteps);
            offset.z = Mathf.Repeat(offset.z, Mathf.Max(0.01f, area.z) * SpeedSteps);
            swayPhase = Mathf.Repeat(swayPhase + dt * swayFrequency * Mathf.PI * 2f, SwayPeriod);
            splashClock = Mathf.Repeat(splashClock + dt, splashLifetime * SplashCycles);
            sheetPhase = Mathf.Repeat(sheetPhase + dt * fallSpeed / Mathf.Max(0.1f, sheetSize.y), 1f);
            return velocity;
        }

        Vector3 GustyWind(float dt)
        {
            if (gust <= 0f) return wind;
            gustClock = Mathf.Repeat(gustClock + dt / gustPeriod, GustWrap);
            var strength = Mathf.Clamp((Mathf.PerlinNoise(gustClock, 0.37f) - 0.5f) * GustNoiseGain, -1f, 1f);
            var turn = Mathf.Clamp((Mathf.PerlinNoise(gustClock, 7.1f) - 0.5f) * GustNoiseGain, -1f, 1f);
            return Quaternion.Euler(0f, turn * GustTurn * gust, 0f) * wind * (1f + strength * gust);
        }

        void TrackCameraVelocity(Camera cam, Vector3 camPos, float dt)
        {
            if (cam != lastCamera) cameraVelocity = Vector3.zero;
            else if (dt > 0f)
            {
                var v = (camPos - lastCameraPos) / dt;
                if (v.sqrMagnitude > CameraCutSpeed * CameraCutSpeed) v = cameraVelocity;
                cameraVelocity = Vector3.Lerp(cameraVelocity, v, Smoothing.Factor(CameraVelocitySharpness, dt));
            }
            lastCamera = cam;
            lastCameraPos = camPos;
        }

        void UploadParameters(Vector3 velocity)
        {
            var streak = size.y > size.x;
            block.SetVector(AreaId, new Vector4(area.x, area.y, area.z, 1f / edgeFade));
            block.SetVector(CenterId, new Vector4(center.x, center.y, center.z, nearFade));
            block.SetVector(OffsetId, new Vector4(offset.x, offset.y, offset.z, swayPhase));
            block.SetVector(VelocityId, new Vector4(velocity.x, velocity.y, velocity.z, swayAmplitude));
            block.SetVector(CameraVelocityId, cameraVelocity * (high && highCameraMotionStretch > 0f ? highCameraMotionStretch : cameraMotionStretch));
            block.SetVector(SizeId, new Vector4(size.x, size.y, sizeVariation, streak ? 1f : 0f));
            block.SetVector(NearId, new Vector4(nearShare, 1f / nearDivisor, 0f, 0f));
            var stretch = highStretch > 0f ? Mathf.Max(StretchFixedMin, highStretch) : 0f;
            block.SetVector(HighId, high ? new Vector4(stretch, highBrightnessVariation, highBacklight, 0f) : Vector4.zero);
            block.SetVector(SheetId, new Vector4(SheetsDrawn, sheetScale, sheetNear, sheetPhase));
            block.SetVector(SheetSizeId, new Vector4(sheetSize.x, sheetSize.y, sheetOpacity, 0f));
            block.SetColor(MHKLitIds.BaseColor, color);
            block.SetFloat(CoverOnId, coverMap != null ? 1f : 0f);
            if (coverMap == null) return;
            block.SetTexture(CoverMapId, coverMap);
            block.SetVector(CoverRectId, coverRect);
            block.SetVector(CoverHeightId, coverHeight);
        }

        Vector3 FitBounds(Transform ct)
        {
            var f = ct.forward;
            var heading = new Vector3(f.x, 0f, f.z);
            heading = heading.sqrMagnitude > 1e-6f ? heading.normalized : Vector3.forward;
            var camPos = ct.position;
            var bounds = BoxBounds(camPos, heading, Vector3.one);
            if (nearShare > 0f) bounds.Encapsulate(BoxBounds(camPos, heading, Vector3.one / nearDivisor));
            var length = size.y * (high && highStretch > 0f ? Mathf.Max(StretchFixedMin, highStretch) : 1f);
            bounds.Expand(2f * (Mathf.Max(size.x, length) * (1f + sizeVariation) + swayAmplitude + BoundsPadding));
            if (SheetsDrawn > 0) bounds.Encapsulate(SheetBounds(camPos, heading));
            meshRenderer.sharedMaterial = material;
            meshRenderer.SetPropertyBlock(block);
            meshRenderer.bounds = bounds;
            meshRenderer.enabled = true;
            return heading;
        }

        Bounds BoxBounds(Vector3 camPos, Vector3 heading, Vector3 scale)
        {
            var c = Vector3.Scale(center, scale);
            return new Bounds(camPos + new Vector3(heading.z, 0f, -heading.x) * c.x + Vector3.up * c.y + heading * c.z, Vector3.Scale(area, scale));
        }

        int SheetsDrawn => high ? Mathf.Min(sheetCount, drawn) : 0;

        int MistDrawn => high ? Mathf.Min(mistCount, splashDrawn) : 0;

        Bounds SheetBounds(Vector3 camPos, Vector3 heading)
        {
            var box = BoxBounds(camPos, heading, new Vector3(sheetScale, 1f, sheetScale));
            var fallback = camPos.y - SheetGroundDrop;
            var low = coverMap != null ? Mathf.Min(fallback, coverHeight.x) : fallback;
            var top = coverMap != null ? Mathf.Max(fallback, coverHeight.x + coverHeight.y) : fallback;
            var margin = Mathf.Max(sheetSize.x, sheetSize.y) * (1f + sizeVariation);
            var min = new Vector3(box.min.x - margin, low - SheetSink, box.min.z - margin);
            var max = new Vector3(box.max.x + margin, top + sheetSize.y * (1f + sizeVariation), box.max.z + margin);
            var bounds = new Bounds();
            bounds.SetMinMax(min, max);
            return bounds;
        }

        void UpdateSplashes(Vector3 camPos, Vector3 heading)
        {
            if (splashDrawn <= 0 || coverMap == null)
            {
                splashRenderer.enabled = false;
                return;
            }
            if (splashMaterial == null)
            {
                splashMaterial = new Material(material) { name = material.name + " splashes", hideFlags = HideFlags.DontSave };
                splashMaterial.EnableKeyword(SplashKeyword);
            }
            var splashColor = color;
            splashColor.a *= splashOpacity;
            block.SetColor(MHKLitIds.BaseColor, splashColor);
            block.SetVector(SplashId, new Vector4(splashArea, splashAhead, splashLifetime, splashClock));
            block.SetVector(SplashSizeId, new Vector4(splashSize.x, splashSize.y, high && highSplashes ? 1f : 0f, 0f));
            var mist = MistDrawn;
            var mistLives = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(1, Mathf.RoundToInt(mistLifetime / splashLifetime))), 1, SplashCycles);
            block.SetVector(MistId, new Vector4(mist, mistLives, mistOpacity, mistArea));
            block.SetVector(MistSizeId, new Vector4(mistSize.x, mistSize.y, 0f, 0f));
            var square = camPos + heading * splashAhead;
            var quad = Mathf.Max(splashSize.x, splashSize.y);
            var side = splashArea;
            if (mist > 0)
            {
                quad = Mathf.Max(quad, Mathf.Max(mistSize.x, mistSize.y));
                side = Mathf.Max(side, mistArea);
            }
            var margin = 2f * (quad * (1f + sizeVariation) + BoundsPadding);
            splashRenderer.sharedMaterial = splashMaterial;
            splashRenderer.SetPropertyBlock(block);
            splashRenderer.bounds = new Bounds(new Vector3(square.x, coverHeight.x + coverHeight.y * 0.5f, square.z),
                new Vector3(side + margin, coverHeight.y + margin, side + margin));
            splashRenderer.enabled = true;
        }

        void BuildCover()
        {
            ReleaseCover();
            coverTrack = coverTrackVisual ? TrackRuntime.Current : null;
            if (material == null) return;
            var pass = material.FindPass("Cover");
            if (pass < 0) return;
            var parts = new List<(Renderer renderer, int submesh)>();
            if (!CollectCoverParts(parts, out var bounds)) return;
            var sizeXZ = new Vector2(Mathf.Max(1f, bounds.size.x), Mathf.Max(1f, bounds.size.z));
            coverMap = CreateCoverTarget(sizeXZ);
            RenderCover(parts, bounds, sizeXZ, pass);
        }

        bool CollectCoverParts(List<(Renderer renderer, int submesh)> parts, out Bounds bounds)
        {
            var renderers = new List<MeshRenderer>();
            var materials = new List<Material>();
            bounds = new Bounds();
            var any = false;
            if (cover != null)
                foreach (var root in cover)
                    AddCoverParts(root, parts, renderers, materials, ref bounds, ref any);
            if (coverTrack != null)
                AddCoverParts(coverTrack.transform.Find(TrackRuntime.VisualGroup), parts, renderers, materials, ref bounds, ref any);
            return any;
        }

        void AddCoverParts(Transform root, List<(Renderer renderer, int submesh)> parts, List<MeshRenderer> renderers,
            List<Material> materials, ref Bounds bounds, ref bool any)
        {
            if (root == null) return;
            root.GetComponentsInChildren(false, renderers);
            foreach (var r in renderers)
            {
                if (!r.enabled || r.forceRenderingOff || !r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                r.GetSharedMaterials(materials);
                var added = false;
                for (var i = 0; i < materials.Count && i < filter.sharedMesh.subMeshCount; i++)
                {
                    if (!IsCoverMaterial(materials[i])) continue;
                    parts.Add((r, i));
                    added = true;
                }
                if (!added) continue;
                if (any) bounds.Encapsulate(r.bounds);
                else bounds = r.bounds;
                any = true;
            }
        }

        bool IsCoverMaterial(Material m)
        {
            if (m == null) return false;
            var queue = m.renderQueue;
            if (queue < (int)RenderQueue.Geometry) return false;
            if (queue >= (int)RenderQueue.Transparent) return coverIncludesTransparent;
            return queue < (int)RenderQueue.AlphaTest || coverIncludesCutout;
        }

        RenderTexture CreateCoverTarget(Vector2 sizeXZ)
        {
            var res = new Vector2Int(
                Mathf.Clamp(Mathf.CeilToInt(sizeXZ.x / coverTexel), CoverMinResolution, coverMaxResolution),
                Mathf.Clamp(Mathf.CeilToInt(sizeXZ.y / coverTexel), CoverMinResolution, coverMaxResolution));
            var format = SystemInfo.IsFormatSupported(GraphicsFormat.R16_SFloat, GraphicsFormatUsage.Render)
                ? GraphicsFormat.R16_SFloat
                : GraphicsFormat.R8G8B8A8_UNorm;
            var target = new RenderTexture(new RenderTextureDescriptor(res.x, res.y, format, GraphicsFormat.D24_UNorm_S8_UInt))
            {
                name = name + " cover",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            target.Create();
            return target;
        }

        void RenderCover(List<(Renderer renderer, int submesh)> parts, Bounds bounds, Vector2 sizeXZ, int pass)
        {
            var minY = bounds.min.y - CoverDepthPadding;
            var range = bounds.size.y + 2f * CoverDepthPadding;
            var eye = new Vector3(bounds.center.x, minY + range + CoverDepthPadding, bounds.center.z);
            var view = Matrix4x4.TRS(eye, Quaternion.Euler(90f, 0f, 0f), new Vector3(1f, 1f, -1f)).inverse;
            var proj = Matrix4x4.Ortho(-sizeXZ.x * 0.5f, sizeXZ.x * 0.5f, -sizeXZ.y * 0.5f, sizeXZ.y * 0.5f, 0.5f * CoverDepthPadding, range + 1.5f * CoverDepthPadding);
            var cmd = new CommandBuffer { name = "MHK Weather cover" };
            cmd.SetRenderTarget(coverMap);
            cmd.ClearRenderTarget(true, true, Color.clear);
            cmd.SetViewProjectionMatrices(view, proj);
            cmd.SetGlobalVector(CoverEncodeId, new Vector4(minY, 1f / range, 0f, 0f));
            foreach (var (r, submesh) in parts) cmd.DrawRenderer(r, material, submesh, pass);
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            coverRect = new Vector4(bounds.center.x - sizeXZ.x * 0.5f, bounds.center.z - sizeXZ.y * 0.5f, 1f / sizeXZ.x, 1f / sizeXZ.y);
            coverHeight = new Vector4(minY, range, coverBias, 1f / coverFade);
        }

        void ReleaseCover()
        {
            if (coverMap == null) return;
            coverMap.Release();
            Destroy(coverMap);
            coverMap = null;
        }

        void OnValidate()
        {
            area = Vector3.Max(area, Vector3.one);
            sheetScale = Mathf.ClosestPowerOfTwo(sheetScale);
            if (!Application.isPlaying || mesh == null) return;
            var splashes = splashMesh != null ? splashMesh.vertexCount / 4 : 0;
            if (mesh.vertexCount / 4 == Mathf.Clamp(count, 1, MaxParticles) && splashes == splashCount) return;
            DestroyMeshes();
            BuildMeshes();
        }
    }
}
