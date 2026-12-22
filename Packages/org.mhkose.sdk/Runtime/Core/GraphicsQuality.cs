using MHK.Lighting;
using MHK.Race;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Application = UnityEngine.Device.Application;
using Screen = UnityEngine.Device.Screen;

namespace MHK.Core
{
    /// <summary>Detail of the race camera's screen-edge speed effect (<see cref="GraphicsQuality.SpeedEffect"/>).</summary>
    public enum SpeedEffectLevel { Off, Medium, High }

    /// <summary>Detail of cloth cosmetics such as capes (<see cref="GraphicsQuality.Cloth"/>). Only append values.</summary>
    public enum ClothDetail { Low, Medium, High }

    /// <summary>
    /// Applies <see cref="GraphicsOptions"/>: the Quality level and URP asset of the preset, frame pacing, texture
    /// quality, the shader detail of its tier (<see cref="MHKLitIds.DetailCut"/>: rain, water and lit particle shaders
    /// take cheaper uniform branches on Medium and Low), the lights and cameras of loaded scenes and the HD water and
    /// animated textures of a running race (<see cref="TrackWater"/>, <see cref="TrackTextures"/>). Never writes project
    /// assets.
    /// </summary>
    public static partial class GraphicsQuality
    {
        const int FallbackRefreshRate = 60;
        const int MaxVSyncDivider = 4;
        const int LowTextureMipLimit = 1;

        [AutoStaticsCleanup] static GraphicsOptions current;
        [AutoStaticsCleanup] static int appliedScreenHeight;

        /// <summary>The active URP asset has the ambient-occlusion renderer (index 1) next to the normal one (index 0).</summary>
        public static bool AmbientOcclusionAvailable
        {
            get
            {
                var asset = QualityLevels.Active;
                return asset != null && asset.rendererDataList.Length > 1;
            }
        }

        /// <summary>
        /// Detail of the speed effect: off at Low, fewer blur samples at Medium, full at High. Custom follows its shadow
        /// level, full detail when no options were applied (editor scenes).
        /// </summary>
        public static SpeedEffectLevel SpeedEffect => current == null ? SpeedEffectLevel.High : TierOf(current) switch
        {
            GraphicsPreset.High => SpeedEffectLevel.High,
            GraphicsPreset.Medium => SpeedEffectLevel.Medium,
            _ => SpeedEffectLevel.Off,
        };

        /// <summary>
        /// Detail of cloth cosmetics (<see cref="Cosmetics.CosmeticCloth"/>). Low steps a coarse grid 30 times a second.
        /// The higher tiers step finer grids 60 times a second. Custom follows its shadow level, full detail when no
        /// options were applied (editor scenes).
        /// </summary>
        public static ClothDetail Cloth => current == null ? ClothDetail.High : TierOf(current) switch
        {
            GraphicsPreset.High => ClothDetail.High,
            GraphicsPreset.Medium => ClothDetail.Medium,
            _ => ClothDetail.Low,
        };

        /// <summary>
        /// The race shows HD water (<see cref="TrackWater"/>) instead of the tracks' own water, by the player's option
        /// (off in the Low preset). Shown when no options were applied (editor scenes).
        /// </summary>
        public static bool HdWater => current == null || current.hdWater;

        /// <summary>
        /// The track's animated textures move (<see cref="TrackTextures"/>), by the player's option (off in the Low
        /// preset). They move when no options were applied (editor scenes).
        /// </summary>
        public static bool AnimatedTextures => current == null || current.animatedTextures;

        /// <summary>
        /// Share of a track's own render distance the race camera sees (<see cref="RenderDistance"/>), 1 when no options
        /// were applied (editor scenes).
        /// </summary>
        public static float RenderDistanceScale => current == null ? 1f
            : Mathf.Clamp(current.renderDistance, GraphicsOptions.MinRenderDistance, GraphicsOptions.MaxRenderDistance) / 100f;

        /// <summary>
        /// Render-resolution tier of the applied options: 0 = 720p or lower, 1 = 1080p, 2 = native or none applied. Auto
        /// counts as its preset tier (Low 0, Medium 1, High 2).
        /// </summary>
        public static int ResolutionTier => current == null ? 2 : current.resolution switch
        {
            RenderResolution.Native => 2,
            RenderResolution.P1080 => 1,
            RenderResolution.Auto => (int)TierOf(current),
            _ => 0,
        };

        /// <summary>
        /// Preset tier of the applied options (Custom by its shadow quality), High when none were applied (editor scenes).
        /// Besides the Quality level it sets the shader detail (<see cref="MHKLitIds.DetailCut"/>), tyre spray, headlight
        /// spot lights, the track's realtime lights (<see cref="TrackLights"/>), the speed effect, cloth cosmetics and the
        /// menu glass blur.
        /// </summary>
        public static GraphicsPreset Tier => current == null ? GraphicsPreset.High : TierOf(current);

        /// <summary>Applies <paramref name="o"/> (startup and every change). A Custom setup renders with the level of its shadow quality.</summary>
        public static void Apply(GraphicsOptions o)
        {
            current = o;
            var tier = TierOf(o);
            QualityLevels.Select(tier, RenderScale(o), MsaaSamples(o.antiAliasing));
            ApplyFramePacing(o);
            ApplyTextures(o.textures);
            Shader.SetGlobalFloat(MHKLitIds.DetailCut, (int)GraphicsPreset.High - (int)tier);
            ApplyToScene();
            TrackTextures.Release();
            TrackWater.Refresh();
            TrackTextures.Hold();
            RenderDistance.Refresh();
        }

        /// <summary>Applies the per-object settings (light shadows, camera anti-aliasing and renderer) to all loaded scenes.</summary>
        public static void ApplyToScene()
        {
            if (current == null) return;
            var asset = QualityLevels.Active;
            SceneGraphics.ApplyLights(current.shadows, asset != null);
            if (asset == null) return;
            var renderer = current.ambientOcclusion && asset.rendererDataList.Length > 1 ? 1 : 0;
            SceneGraphics.ApplyCameras(current.antiAliasing == AntiAliasing.FXAA, renderer);
        }

        /// <summary>
        /// Runs every frame. Keeps the ambient cube current, the track's realtime lights within the tier's budget and the
        /// render height matched to the window height.
        /// </summary>
        public static void Tick()
        {
            AmbientCube.Update();
            TrackLights.Tick();
            if (current == null || Screen.height == appliedScreenHeight) return;
            QualityLevels.SetRenderScale(RenderScale(current));
        }

        /// <summary>Height limit of the 3D image of <paramref name="o"/> in pixels, 0 = none (the screen height).</summary>
        public static int RenderHeightLimit(GraphicsOptions o) => o.resolution == RenderResolution.Auto
            ? GraphicsOptions.AutoRenderHeight(TierOf(o), Application.isMobilePlatform)
            : GraphicsOptions.CapHeight(o.resolution);

        /// <summary>Height in pixels the 3D image of <paramref name="o"/> renders at on the current screen.</summary>
        public static int RenderHeight(GraphicsOptions o)
        {
            var limit = RenderHeightLimit(o);
            return limit > 0 ? Mathf.Min(limit, Screen.height) : Screen.height;
        }

        /// <summary>Height in pixels <see cref="RenderResolution.Auto"/> would render at on the current screen with the tier of <paramref name="o"/>.</summary>
        public static int AutoRenderHeight(GraphicsOptions o) =>
            Mathf.Min(GraphicsOptions.AutoRenderHeight(TierOf(o), Application.isMobilePlatform), Screen.height);

        static GraphicsPreset TierOf(GraphicsOptions o) => o.preset != GraphicsPreset.Custom ? o.preset : GraphicsOptions.TierOf(o.shadows);

        static float RenderScale(GraphicsOptions o)
        {
            appliedScreenHeight = Screen.height;
            var limit = RenderHeightLimit(o);
            var scale = limit > 0 && appliedScreenHeight > 0 ? Mathf.Min(1f, limit / (float)appliedScreenHeight) : 1f;
            if (!UnityEngine.Application.isEditor)
                Debug.Log(System.FormattableString.Invariant($"[Graphics] Screen {Screen.width}x{appliedScreenHeight}, 3D render height {RenderHeight(o)} (scale {scale:0.###}, {o.resolution}, {TierOf(o)} tier)."));
            return scale;
        }

        static int MsaaSamples(AntiAliasing aa) => aa switch
        {
            AntiAliasing.MSAA2x => 2,
            AntiAliasing.MSAA4x => 4,
            _ => 1,
        };

        static void ApplyTextures(TextureLevel textures)
        {
            QualitySettings.globalTextureMipmapLimit = textures == TextureLevel.Low ? LowTextureMipLimit : 0;
            QualitySettings.anisotropicFiltering = textures switch
            {
                TextureLevel.Low => AnisotropicFiltering.Disable,
                TextureLevel.Medium => AnisotropicFiltering.Enable,
                _ => AnisotropicFiltering.ForceEnable,
            };
        }

        static void ApplyFramePacing(GraphicsOptions o)
        {
            var refresh = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            if (refresh <= 0) refresh = FallbackRefreshRate;
            if (Application.isMobilePlatform)
            {
                // Mobile cannot run uncapped meaningfully: "unlimited" means the display refresh rate.
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = o.maxFps > 0 ? o.maxFps : refresh;
            }
            else if (o.vSync)
            {
                QualitySettings.vSyncCount = o.maxFps > 0 ? Mathf.Clamp(Mathf.RoundToInt(refresh / (float)o.maxFps), 1, MaxVSyncDivider) : 1;
                Application.targetFrameRate = -1;
            }
            else
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = o.maxFps > 0 ? o.maxFps : -1;
            }
        }
    }
}
