using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Lighting
{
    /// <summary>Sets up the lighting settings that all track scenes share.</summary>
    internal static class TrackLightingSettingsSetup
    {
        const string QualitySettingsPath = "ProjectSettings/QualitySettings.asset";

        /// <summary>
        /// Returns one of two shared settings assets, depending on whether the scene bakes indirect light.
        /// </summary>
        public static LightingSettings Configure(TrackBakeSettings settings, bool indirect)
        {
            var ls = LoadOrCreate(indirect ? SdkPaths.TrackLightingIndirect : SdkPaths.TrackLighting);
            ApplyShadowmaskBase(ls, settings);
            if (indirect) ApplyIndirectOverrides(ls, settings);
            EditorUtility.SetDirty(ls);
            return ls;
        }

        /// <summary>Turns on Shadowmask mode in every quality level, so baked objects cast no realtime shadows.</summary>
        public static void ConfigureQualityShadowmask()
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath(QualitySettingsPath).FirstOrDefault();
            if (asset == null) return;
            using var so = new SerializedObject(asset);
            var levels = so.FindProperty("m_QualitySettings");
            for (var i = 0; i < levels.arraySize; i++)
                levels.GetArrayElementAtIndex(i).FindPropertyRelative("shadowmaskMode").intValue = (int)ShadowmaskMode.Shadowmask;
            if (so.ApplyModifiedPropertiesWithoutUndo()) QualitySettings.shadowmaskMode = ShadowmaskMode.Shadowmask;
        }

        static LightingSettings LoadOrCreate(string path)
        {
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (ls != null) return ls;
            ls = new LightingSettings { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(ls, path);
            return ls;
        }

        /// <summary>
        /// The resolution must stay at 1 texel per metre, because the renderers carry the density of each track in
        /// their lightmap scale.
        /// </summary>
        static void ApplyShadowmaskBase(LightingSettings ls, TrackBakeSettings settings)
        {
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.mixedBakeMode = MixedLightingMode.Shadowmask;
            ls.lightmapper = settings.Lightmapper;
            ls.directionalityMode = LightmapsMode.NonDirectional;
            ls.lightmapMaxSize = settings.LightmapSize;
            ls.lightmapResolution = 1f;
            ls.lightmapPadding = settings.Padding;
            ls.lightmapCompression = settings.Compression;
            ls.ao = false;
            ls.directSampleCount = settings.DirectSamples;
            ls.indirectSampleCount = settings.IndirectSamples;
            ls.environmentSampleCount = settings.IndirectSamples;
            ls.maxBounces = 1;
            ls.minBounces = 1;
            ls.prioritizeView = false;
            ls.filteringMode = LightingSettings.FilterMode.Advanced;
            ls.denoiserTypeDirect = LightingSettings.DenoiserType.None;
            ls.filterTypeDirect = LightingSettings.FilterType.Gaussian;
            ls.filteringGaussianRadiusDirect = 1f;
            ls.denoiserTypeIndirect = LightingSettings.DenoiserType.None;
            ls.filterTypeIndirect = LightingSettings.FilterType.Gaussian;
        }

        static void ApplyIndirectOverrides(LightingSettings ls, TrackBakeSettings settings)
        {
            ls.indirectSampleCount = settings.BakedIndirectSamples;
            ls.environmentSampleCount = settings.BakedIndirectSamples;
            ls.maxBounces = settings.BakedIndirectBounces;
            ls.denoiserTypeIndirect = settings.BakedIndirectDenoise ? LightingSettings.DenoiserType.OpenImage : LightingSettings.DenoiserType.None;
            ls.filteringGaussianRadiusIndirect = settings.BakedIndirectFilterRadius;
        }
    }
}
