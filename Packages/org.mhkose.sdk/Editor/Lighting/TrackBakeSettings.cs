using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Lighting
{
    /// <summary>
    /// Settings for baking track lighting, such as shadows, lightmap size and light probes. The project has one asset
    /// at <see cref="AssetPath"/>, which is created when it is first needed.
    /// </summary>
    public class TrackBakeSettings : ScriptableObject
    {
        public const string AssetPath = "Assets/Settings/TrackBakeSettings.asset";

        [Header("Sun")]
        [Tooltip("Darkness of the shadows from every track light that casts them. 0 means no shadow and 1 is black.")]
        [SerializeField, Range(0f, 1f)] private float shadowStrength = 0.5f;
        [Tooltip("Size of the sun in degrees as seen from the track. A larger value makes baked shadows softer.")]
        [SerializeField, Range(0f, 10f)] private float bakedShadowAngle = 1.5f;

        [Header("Lightmaps")]
        [Tooltip("Width and height of one lightmap in texels.")]
        [SerializeField] private int lightmapSize = 1024;
        [Tooltip("Lightmap space a track may use, counted in full lightmaps. More space gives sharper baked shadows and takes more memory.")]
        [SerializeField] private float lightmapBudget = 6f;
        [Tooltip("Share of a lightmap that is expected to be filled, because some space is always lost between the pieces.")]
        [SerializeField, Range(0.3f, 1f)] private float packingEfficiency = 0.7f;
        [Tooltip("Lowest and highest number of lightmap texels per metre that a track can get.")]
        [SerializeField] private Vector2 texelDensityRange = new(0.5f, 4f);
        [Tooltip("Geometry farther than this many metres from every racing line gets less lightmap detail. It drops to Far Scale at twice the distance.")]
        [SerializeField] private float farDistance = 60f;
        [Tooltip("Lightmap detail of far geometry as a share of the normal detail.")]
        [SerializeField, Range(0.05f, 1f)] private float farScale = 0.35f;
        [Tooltip("Empty texels between different objects in a lightmap.")]
        [SerializeField] private int padding = 2;
        [Tooltip("Empty texels between separate parts of one mesh in the lightmap. Too few let light bleed from one part to another.")]
        [SerializeField] private float islandMarginTexels = 1.5f;
        [Tooltip("Edges between faces that meet at a larger angle in degrees become seams in the lightmap.")]
        [SerializeField, Range(1f, 180f)] private float unwrapHardAngle = 88f;
        [Tooltip("Compression of all lightmap textures.")]
        [SerializeField] private LightmapCompression compression = LightmapCompression.NormalQuality;
        [Tooltip("Width and height in texels of the colour lightmaps in scenes without baked indirect light. The game does not use them there, so they can be tiny.")]
        [SerializeField] private int colorLightmapMaxSize = 32;
        [Tooltip("Samples per texel for the sun. More samples give cleaner shadows and a slower bake.")]
        [SerializeField] private int directSamples = 64;
        [Tooltip("Samples per texel for indirect light in scenes without baked indirect light. The result is not used there, so a low value saves time.")]
        [SerializeField] private int indirectSamples = 8;
        [Tooltip("Whether the lightmaps are baked on the GPU or the CPU. The result can look slightly different.")]
        [SerializeField] private LightingSettings.Lightmapper lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        [Tooltip("Largest share of one lightmap that a single object may fill. The bake can fail when an object takes up too much.")]
        [SerializeField] private double atlasFillSafety = 0.9;
        [Tooltip("Smallest share of its lightmap area that a mesh is assumed to cover. This limits how much space a badly unwrapped mesh gets.")]
        [SerializeField] private double minCoverageFloor = 0.05;
        [Tooltip("How often a mesh is unwrapped at most to find the right margin between its parts.")]
        [SerializeField, Min(1)] private int unwrapIterations = 3;
        [Tooltip("The unwrapping stops once the margin changes by less than this share.")]
        [SerializeField, Range(0f, 1f)] private float marginConvergence = 0.2f;

        [Header("Baked indirect light (scenes with BakedIndirectLighting)")]
        [Tooltip("Samples per texel for indirect light in scenes with baked indirect light. More samples give less noise and a slower bake.")]
        [SerializeField] private int bakedIndirectSamples = 512;
        [Tooltip("How often light bounces off surfaces in scenes with baked indirect light.")]
        [SerializeField, Range(1, 4)] private int bakedIndirectBounces = 2;
        [Tooltip("Removes noise from baked indirect light. When off, the light is only blurred.")]
        [SerializeField] private bool bakedIndirectDenoise = true;
        [Tooltip("Blur radius in texels for baked indirect light.")]
        [SerializeField, Range(0f, 5f)] private float bakedIndirectFilterRadius = 1f;

        [Header("Light probes (racing lines)")]
        [Tooltip("Distance in metres between groups of light probes along every racing line.")]
        [SerializeField] private float probeSpacing = 8f;
        [Tooltip("Distance of the side probes from the racing line as a share of the road width. 0.5 puts them on the road's edge.")]
        [SerializeField, Range(0f, 0.5f)] private float probeLateral = 0.35f;
        [Tooltip("Heights in metres above the ground where probes are placed. The lowest should be below the middle of a kart and the highest above the driver.")]
        [SerializeField] private float[] probeHeights = { 0.1f, 2.5f };
        [Tooltip("Probes closer than this many metres to another probe are left out. Keep it smaller than the steps between the probe heights.")]
        [SerializeField] private float probeMergeDistance = 1f;
        [Tooltip("Foliage larger than this many metres uses no light probes, because one probe cannot light an object spread over the track.")]
        [SerializeField] private float foliageProbeMaxSize = 30f;
        [Tooltip("Height in metres at which walls between the racing line and a side probe are looked for. It should be above kerbs.")]
        [SerializeField] private float probeWallCheckHeight = 1f;
        [Tooltip("The search for the ground starts this many metres above the racing line. Keep it below tunnel ceilings.")]
        [SerializeField] private float groundSearchLift = 1.5f;
        [Tooltip("How many metres down the ground is searched. A probe without ground uses the height of the racing line.")]
        [SerializeField] private float groundSearchDepth = 8f;

        public float ShadowStrength => shadowStrength;
        public float BakedShadowAngle => bakedShadowAngle;
        public int LightmapSize => lightmapSize;
        public float LightmapBudget => lightmapBudget;
        public float PackingEfficiency => packingEfficiency;
        public Vector2 TexelDensityRange => texelDensityRange;
        public float FarDistance => farDistance;
        public float FarScale => farScale;
        public int Padding => padding;
        public float IslandMarginTexels => islandMarginTexels;
        public float UnwrapHardAngle => unwrapHardAngle;
        public LightmapCompression Compression => compression;
        public int ColorLightmapMaxSize => colorLightmapMaxSize;
        public int DirectSamples => directSamples;
        public int IndirectSamples => indirectSamples;
        public LightingSettings.Lightmapper Lightmapper => lightmapper;
        public double AtlasFillSafety => atlasFillSafety;
        public double MinCoverageFloor => minCoverageFloor;
        public int UnwrapIterations => unwrapIterations;
        public float MarginConvergence => marginConvergence;
        public int BakedIndirectSamples => bakedIndirectSamples;
        public int BakedIndirectBounces => bakedIndirectBounces;
        public bool BakedIndirectDenoise => bakedIndirectDenoise;
        public float BakedIndirectFilterRadius => bakedIndirectFilterRadius;
        public float ProbeSpacing => probeSpacing;
        public float ProbeLateral => probeLateral;
        public IReadOnlyList<float> ProbeHeights => probeHeights;
        public float ProbeMergeDistance => probeMergeDistance;
        public float FoliageProbeMaxSize => foliageProbeMaxSize;
        public float ProbeWallCheckHeight => probeWallCheckHeight;
        public float GroundSearchLift => groundSearchLift;
        public float GroundSearchDepth => groundSearchDepth;

        public static TrackBakeSettings Load()
        {
            var settings = AssetDatabase.LoadAssetAtPath<TrackBakeSettings>(AssetPath);
            if (settings != null) return settings;
            settings = CreateInstance<TrackBakeSettings>();
            AssetDatabase.CreateAsset(settings, AssetPath);
            AssetDatabase.SaveAssets();
            return settings;
        }
    }
}
