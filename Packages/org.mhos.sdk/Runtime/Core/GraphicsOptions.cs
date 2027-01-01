using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>Graphics presets. Custom holds the player's own values.</summary>
    public enum GraphicsPreset { Low, Medium, High, Custom }

    /// <summary>Height of the 3D image, which is scaled up to the screen. Auto depends on the screen and the preset.</summary>
    public enum RenderResolution
    {
        [InspectorName("540p")] P540,
        [InspectorName("720p")] P720,
        [InspectorName("1080p")] P1080,
        Native,
        Auto,
    }

    /// <summary>Window mode on desktop. Only Windows has exclusive fullscreen.</summary>
    public enum ScreenMode { Fullscreen, Windowed, ExclusiveFullscreen }

    public enum ShadowLevel { Off, Low, Medium, High }
    public enum TextureLevel { Low, Medium, High }
    public enum AntiAliasing { Off, FXAA, MSAA2x, MSAA4x }

    /// <summary>The player's graphics settings. Enums are saved as numbers, so only add new values at the end.</summary>
    [Serializable]
    public class GraphicsOptions
    {
        /// <summary>Raise it when saved options need a migration in <see cref="Upgrade"/>.</summary>
        public const int CurrentVersion = 5;

        /// <summary>Limits and step of the render distance in percent.</summary>
        public const int MinRenderDistance = 50, MaxRenderDistance = 200, RenderDistanceStep = 5;

        [Tooltip("Preset in use. It becomes Custom when an option is changed by hand.")]
        public GraphicsPreset preset = GraphicsPreset.Low;
        [Tooltip("Frame rate limit. 0 means unlimited, or the display's refresh rate on mobile devices.")]
        public int maxFps = 30;
        [Tooltip("Syncs frames to the display on desktop. Max Fps then divides the refresh rate.")]
        public bool vSync;
        [Tooltip("Output width in pixels on desktop. 0 uses the best size for the display.")]
        public int screenWidth;
        [Tooltip("Output height in pixels on desktop. 0 uses the best size for the display.")]
        public int screenHeight;
        [Tooltip("Window mode on desktop.")]
        public ScreenMode screenMode = ScreenMode.Fullscreen;
        [Tooltip("Height of the 3D image. Auto uses the screen height up to a limit set by the preset.")]
        public RenderResolution resolution = RenderResolution.Auto;
        public ShadowLevel shadows = ShadowLevel.Low;
        public TextureLevel textures = TextureLevel.Medium;
        public AntiAliasing antiAliasing = AntiAliasing.Off;
        [Tooltip("Darkens corners and creases with ambient occlusion.")]
        public bool ambientOcclusion;
        [Tooltip("Shows HD water on tracks that have water.")]
        public bool hdWater;
        [Tooltip("Lets moving textures on the track play.")]
        public bool animatedTextures;
        public bool animateUi;
        [Tooltip("How far the race camera sees, in percent of the track's own render distance.")]
        public int renderDistance = 75;
        [Tooltip("The player's own values, used by the Custom preset.")]
        public PresetValues custom;
        [Tooltip("On once Custom holds values the player set.")]
        public bool hasCustom;
        [Tooltip("Format of the saved options. Older formats are upgraded when the game starts.")]
        public int version;

        static readonly int[] FrameRates = { 30, 60, 120, 0 };

        /// <summary>0 means unlimited.</summary>
        public static IReadOnlyList<int> FrameRateChoices => FrameRates;

        /// <summary>The options a preset sets.</summary>
        [Serializable]
        public struct PresetValues
        {
            public RenderResolution resolution;
            public ShadowLevel shadows;
            public TextureLevel textures;
            public AntiAliasing antiAliasing;
            public bool ambientOcclusion;
            public bool hdWater;
            public bool animatedTextures;
            public bool animateUi;
            public int renderDistance;
        }

        /// <summary>Indexed by <see cref="GraphicsPreset"/>.</summary>
        static readonly PresetValues[] Presets =
        {
            new() { resolution = RenderResolution.Auto, shadows = ShadowLevel.Low, textures = TextureLevel.Low, antiAliasing = AntiAliasing.Off, ambientOcclusion = false, hdWater = false, animatedTextures = false, animateUi = false, renderDistance = 75 },
            new() { resolution = RenderResolution.Auto, shadows = ShadowLevel.Medium, textures = TextureLevel.High, antiAliasing = AntiAliasing.MSAA2x, ambientOcclusion = false, hdWater = true, animatedTextures = true, animateUi = true, renderDistance = 100 },
            new() { resolution = RenderResolution.Auto, shadows = ShadowLevel.High, textures = TextureLevel.High, antiAliasing = AntiAliasing.MSAA4x, ambientOcclusion = true, hdWater = true, animatedTextures = true, animateUi = true, renderDistance = 150 },
        };

        /// <summary>Highest Auto render heights, indexed by <see cref="GraphicsPreset"/>.</summary>
        static readonly int[] DesktopAutoHeights = { 720, 1440, 2160 };
        /// <summary>Highest Auto render heights, indexed by <see cref="GraphicsPreset"/>.</summary>
        static readonly int[] MobileAutoHeights = { 540, 1080, 1440 };

        /// <summary>0 for unknown values.</summary>
        public static int FrameRateIndex(int fps) => Mathf.Max(0, Array.IndexOf(FrameRates, fps));

        /// <summary>Custom brings back the values the player last set by hand.</summary>
        public void SetPreset(GraphicsPreset p)
        {
            preset = p;
            if (p == GraphicsPreset.Custom)
            {
                if (hasCustom) Write(custom);
                else MarkCustom();
                return;
            }
            Write(Presets[(int)p]);
        }

        /// <summary>Call it after the player changed an option by hand.</summary>
        public void MarkCustom()
        {
            preset = GraphicsPreset.Custom;
            custom = Snapshot();
            hasCustom = true;
        }

        /// <summary>Fills in options that older settings files don't have.</summary>
        public void Upgrade()
        {
            if (version >= CurrentVersion) return;
            if (version < 2)
            {
                if (preset != GraphicsPreset.Custom) Write(Presets[(int)preset]);
                else hdWater = shadows >= ShadowLevel.Medium;
                custom.hdWater = custom.shadows >= ShadowLevel.Medium;
            }
            if (version < 3)
            {
                animateUi = preset == GraphicsPreset.Custom ? shadows >= ShadowLevel.Medium : Presets[(int)preset].animateUi;
                custom.animateUi = custom.shadows >= ShadowLevel.Medium;
            }
            var now = Presets[(int)(preset == GraphicsPreset.Custom ? TierOf(shadows) : preset)];
            var own = Presets[(int)TierOf(custom.shadows)];
            if (version < 4)
            {
                renderDistance = now.renderDistance;
                custom.renderDistance = own.renderDistance;
            }
            animatedTextures = now.animatedTextures;
            custom.animatedTextures = own.animatedTextures;
            version = CurrentVersion;
        }

        /// <summary>The preset a Custom setup counts as.</summary>
        public static GraphicsPreset TierOf(ShadowLevel shadows) => shadows switch
        {
            ShadowLevel.High => GraphicsPreset.High,
            ShadowLevel.Medium => GraphicsPreset.Medium,
            _ => GraphicsPreset.Low,
        };

        PresetValues Snapshot() => new()
        {
            resolution = resolution, shadows = shadows, textures = textures, antiAliasing = antiAliasing, ambientOcclusion = ambientOcclusion,
            hdWater = hdWater, animatedTextures = animatedTextures, animateUi = animateUi, renderDistance = renderDistance,
        };

        void Write(in PresetValues v)
        {
            resolution = v.resolution;
            shadows = v.shadows;
            textures = v.textures;
            antiAliasing = v.antiAliasing;
            ambientOcclusion = v.ambientOcclusion;
            hdWater = v.hdWater;
            animatedTextures = v.animatedTextures;
            animateUi = v.animateUi;
            renderDistance = v.renderDistance;
        }

        public GraphicsOptions Clone() => (GraphicsOptions)MemberwiseClone();

        /// <summary>Height in pixels, 0 for Native and Auto.</summary>
        public static int CapHeight(RenderResolution r) => r switch
        {
            RenderResolution.P540 => 540,
            RenderResolution.P720 => 720,
            RenderResolution.P1080 => 1080,
            _ => 0,
        };

        /// <summary>Highest height in pixels that Auto uses.</summary>
        public static int AutoRenderHeight(GraphicsPreset tier, bool mobile)
        {
            var heights = mobile ? MobileAutoHeights : DesktopAutoHeights;
            return heights[Mathf.Clamp((int)tier, 0, heights.Length - 1)];
        }
    }
}
