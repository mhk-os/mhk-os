using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Imports textures and sounds as tiny placeholders while a desktop build with separate files runs. The import
    /// settings are restored on dispose, or at the next start of the editor after a crash.
    /// </summary>
    public sealed class PlaceholderImportScope : IDisposable
    {
        /// <summary>Largest side in texels. Unity has no smaller limit.</summary>
        public const int TextureSize = 32;
        public const int AudioSampleRate = 8000;
        public const float AudioQuality = 0.01f;

        /// <summary>
        /// A build can open a second scope inside the first. That one leaves the assets of the first alone.
        /// </summary>
        static readonly HashSet<string> Active = new(StringComparer.Ordinal);

        readonly BuildRestoreJournal journal = new();
        readonly List<string> owned = new();

        public PlaceholderImportScope(IEnumerable<string> assetPaths, BuildTarget target)
        {
            var platform = BuildPipeline.GetBuildTargetGroup(target).ToString();
            var started = EditorApplication.timeSinceStartup;
            try
            {
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (var path in assetPaths) Apply(path, platform);
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }
            }
            catch
            {
                Dispose();
                throw;
            }
            Debug.Log($"[Assets] {owned.Count} placeholders for {platform} imported in {EditorApplication.timeSinceStartup - started:0.0} s.");
        }

        void Apply(string path, string platform)
        {
            if (!Active.Add(path)) return;
            owned.Add(path);
            journal.Save(path + ".meta");
            switch (AssetImporter.GetAtPath(path))
            {
                case TextureImporter t:
                    t.SetPlatformTextureSettings(TextureSettings(t, platform));
                    t.SaveAndReimport();
                    break;
                case AudioImporter a:
                    var audio = a.GetOverrideSampleSettings(platform);
                    audio.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                    audio.sampleRateOverride = AudioSampleRate;
                    audio.compressionFormat = AudioCompressionFormat.Vorbis;
                    audio.quality = AudioQuality;
                    a.SetOverrideSampleSettings(platform, audio);
                    a.forceToMono = true;
                    a.SaveAndReimport();
                    break;
            }
        }

        /// <summary>
        /// Compressed textures become DXT5 or DXT1, because these are the only compressed formats that the game can
        /// replace while it runs.
        /// </summary>
        static TextureImporterPlatformSettings TextureSettings(TextureImporter t, string platform)
        {
            var s = t.GetPlatformTextureSettings(platform);
            var compressed = s.overridden && s.format != TextureImporterFormat.Automatic
                ? (int)s.format >= 0 && GraphicsFormatUtility.IsCompressedFormat((TextureFormat)s.format)
                : (s.overridden ? s.textureCompression : t.textureCompression) != TextureImporterCompression.Uncompressed;
            if (compressed)
            {
                var alpha = t.alphaSource == TextureImporterAlphaSource.FromGrayScale ||
                            t.alphaSource == TextureImporterAlphaSource.FromInput && t.DoesSourceTextureHaveAlpha();
                s.format = alpha ? TextureImporterFormat.DXT5 : TextureImporterFormat.DXT1;
                s.crunchedCompression = false;
            }
            s.overridden = true;
            s.maxTextureSize = TextureSize;
            return s;
        }

        public void Dispose()
        {
            var started = EditorApplication.timeSinceStartup;
            journal.Dispose();
            foreach (var path in owned) Active.Remove(path);
            Debug.Log($"[Assets] {owned.Count} import settings restored in {EditorApplication.timeSinceStartup - started:0.0} s.");
            owned.Clear();
        }
    }
}
