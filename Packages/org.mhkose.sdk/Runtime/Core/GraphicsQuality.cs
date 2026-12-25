using MHK.Lighting;
using MHK.Race;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Application = UnityEngine.Device.Application;
using Screen = UnityEngine.Device.Screen;

namespace MHK.Core
{
    /// <summary>Detail of the speed effect at the screen edges.</summary>
    public enum SpeedEffectLevel { Off, Medium, High }

    /// <summary>Detail of cloth cosmetics such as capes. Only add new values at the end.</summary>
    public enum ClothDetail { Low, Medium, High }

    /// <summary>
    /// Applies the player's graphics settings to the game. Without any settings, as in editor scenes, everything runs
    /// at full detail.
    /// </summary>
    public static partial class GraphicsQuality
    {
        const int FallbackRefreshRate = 60;
        const int MaxVSyncDivider = 4;
        const int LowTextureMipLimit = 1;

        [AutoStaticsCleanup] static GraphicsOptions current;
        [AutoStaticsCleanup] static int appliedScreenHeight;

        public static bool AmbientOcclusionAvailable
        {
            get
            {
                var asset = QualityLevels.Active;
                return asset != null && asset.rendererDataList.Length > 1;
            }
        }

        public static SpeedEffectLevel SpeedEffect => current == null ? SpeedEffectLevel.High : TierOf(current) switch
        {
            GraphicsPreset.High => SpeedEffectLevel.High,
            GraphicsPreset.Medium => SpeedEffectLevel.Medium,
            _ => SpeedEffectLevel.Off,
        };

        public static ClothDetail Cloth => current == null ? ClothDetail.High : TierOf(current) switch
        {
            GraphicsPreset.High => ClothDetail.High,
            GraphicsPreset.Medium => ClothDetail.Medium,
            _ => ClothDetail.Low,
        };

        public static bool HdWater => current == null || current.hdWater;

        public static bool AnimatedTextures => current == null || current.animatedTextures;

        /// <summary>Factor for a track's own render distance.</summary>
        public static float RenderDistanceScale => current == null ? 1f
            : Mathf.Clamp(current.renderDistance, GraphicsOptions.MinRenderDistance, GraphicsOptions.MaxRenderDistance) / 100f;

        /// <summary>0 for 720p or lower, 1 for 1080p and 2 for native. Auto counts as its preset.</summary>
        public static int ResolutionTier => current == null ? 2 : current.resolution switch
        {
            RenderResolution.Native => 2,
            RenderResolution.P1080 => 1,
            RenderResolution.Auto => (int)TierOf(current),
            _ => 0,
        };

        /// <summary>Preset in effect. Custom counts as the preset that matches its shadows.</summary>
        public static GraphicsPreset Tier => current == null ? GraphicsPreset.High : TierOf(current);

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

        /// <summary>Has to run again after a scene has loaded.</summary>
        public static void ApplyToScene()
        {
            if (current == null) return;
            var asset = QualityLevels.Active;
            SceneGraphics.ApplyLights(current.shadows, asset != null);
            if (asset == null) return;
            var renderer = current.ambientOcclusion && asset.rendererDataList.Length > 1 ? 1 : 0;
            SceneGraphics.ApplyCameras(current.antiAliasing == AntiAliasing.FXAA, renderer);
        }

        /// <summary>Runs every frame.</summary>
        public static void Tick()
        {
            AmbientCube.Update();
            TrackLights.Tick();
            if (current == null || Screen.height == appliedScreenHeight) return;
            QualityLevels.SetRenderScale(RenderScale(current));
        }

        /// <summary>Highest render height in pixels, 0 for no limit.</summary>
        public static int RenderHeightLimit(GraphicsOptions o) => o.resolution == RenderResolution.Auto
            ? GraphicsOptions.AutoRenderHeight(TierOf(o), Application.isMobilePlatform)
            : GraphicsOptions.CapHeight(o.resolution);

        /// <summary>Render height in pixels on the current screen.</summary>
        public static int RenderHeight(GraphicsOptions o)
        {
            var limit = RenderHeightLimit(o);
            return limit > 0 ? Mathf.Min(limit, Screen.height) : Screen.height;
        }

        /// <summary>Render height in pixels that Auto would use on the current screen.</summary>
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
