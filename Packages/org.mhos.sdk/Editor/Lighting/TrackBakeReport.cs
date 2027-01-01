using System.Collections.Generic;
using System.Text;
using UnityEditor;

namespace MHK.Editor.Lighting
{
    /// <summary>Result of preparing or baking one track scene, ready to be logged.</summary>
    public sealed class TrackBakeReport
    {
        internal const double BytesPerMB = 1048576.0;

        public string scenePath;
        public int staticRenderers, dynamicRenderers, realtimeCutouts, cutoutSplits, meshesUnwrapped, meshesSkipped, probes, lights;
        public bool bakedIndirect;
        /// <summary>Lights baked into the lightmaps, and static renderers that let the baked light through.</summary>
        public int bakedLights, passThrough;
        /// <summary>Renderers that got less lightmap space so they fit into one lightmap.</summary>
        public int cappedRenderers;
        /// <summary>What the scene's <see cref="TrackLightingProfile"/> changed. Null without a profile.</summary>
        public string profile;
        /// <summary>Static surfaces that are too large for a lightmap and stay lit in realtime.</summary>
        public int oversized;
        public double staticArea;
        public float texelDensity;
        public readonly List<string> warnings = new();
        public bool baked;
        public double bakeSeconds;
        public int lightmapCount;
        public string lightmapSizes = "";
        /// <summary>Lightmap memory for the active platform, and an estimate of the shadowmask memory on Android.</summary>
        public long shadowmaskBytes, colorBytes, shadowmaskAndroidBytes;

        public override string ToString()
        {
            var sb = new StringBuilder($"[Lighting] {scenePath}: {staticRenderers} static renderers ({staticArea / 1000.0:0} k m², " +
                                       $"{texelDensity:0.00} texels/m near the road), {dynamicRenderers} dynamic ({realtimeCutouts} static cut-outs, " +
                                       $"{cutoutSplits} split off, {oversized} too large to bake), {meshesUnwrapped} meshes unwrapped, {cappedRenderers} capped to one atlas, {probes} light probes, {lights} shadowed lights");
            if (bakedIndirect) sb.Append($"; baked indirect light: {bakedLights} baked lights, {passThrough} static renderers letting light through");
            if (profile != null) sb.Append("; " + profile);
            if (baked)
                sb.Append($"; baked in {bakeSeconds:0} s: {lightmapCount} lightmaps {lightmapSizes}, shadowmask {shadowmaskBytes / BytesPerMB:0.00} MB + " +
                          $"colour {colorBytes / BytesPerMB:0.00} MB ({EditorUserBuildSettings.activeBuildTarget}), shadowmask on Android ≈ {shadowmaskAndroidBytes / BytesPerMB:0.00} MB");
            foreach (var w in warnings) sb.Append("\n  " + w);
            return sb.ToString();
        }
    }
}
