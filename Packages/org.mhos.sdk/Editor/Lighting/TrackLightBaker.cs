using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MHK.Editor.Tracks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace MHK.Editor.Lighting
{
    /// <summary>Bakes the lighting of track scenes and prepares the scenes for it.</summary>
    public static class TrackLightBaker
    {
        const string MenuRoot = "MHK/Lighting/";
        const string LightmapFilter = "Lightmap- t:Texture2D";

        /// <summary>
        /// Sets up the open track scenes for a bake. This covers lights, static objects, lightmap UVs and light probes,
        /// but bakes nothing and leaves the scenes unsaved.
        /// </summary>
        [MenuItem(MenuRoot + "Prepare Open Track Scenes")]
        static void PrepareOpenMenu() => TrackScenes.ForEachLoaded(s => PrepareScene(s));

        /// <summary>Prepares and bakes the lighting of the open track scenes one after the other and saves them.</summary>
        [MenuItem(MenuRoot + "Bake Open Track Scenes")]
        static void BakeOpenMenu()
        {
            var paths = TrackScenes.Loaded().Select(s => s.path).Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (paths.Count == 0 || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BakeTracks(paths);
        }

        /// <summary>Prepares every track scene of the project for a bake and saves it without baking.</summary>
        [MenuItem(MenuRoot + "Prepare All Tracks")]
        static void PrepareAllMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PrepareAllTracks();
        }

        /// <summary>Prepares every track scene of the project and bakes its lighting. This can take a long time.</summary>
        [MenuItem(MenuRoot + "Bake All Tracks")]
        static void BakeAllMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BakeAllTracks();
        }

        /// <summary>
        /// Sets the shadow strength from the bake settings on the shadow-casting lights of every track scene. Scenes
        /// with baked indirect light use their own value, and nothing is baked again.
        /// </summary>
        [MenuItem(MenuRoot + "Apply Shadow Strength to All Tracks")]
        static void StrengthAllMenu() => ApplyShadowStrengthToAllTracks();

        /// <summary>
        /// Rewrites the unused colour lightmaps of already baked tracks at a tiny size to save space. Scenes with baked
        /// indirect light are skipped.
        /// </summary>
        [MenuItem(MenuRoot + "Shrink Unused Lightmaps of All Tracks")]
        static void ShrinkAllMenu() => ShrinkUnusedLightmapsOfAllTracks();

        /// <summary>Unsaved changes in open scenes are lost, so ask the user to save first.</summary>
        public static List<TrackBakeReport> BakeAllTracks() => BakeTracks(TrackScenes.AllPaths());

        /// <summary>Opens each track scene in turn, prepares it and saves it.</summary>
        public static List<TrackBakeReport> PrepareAllTracks()
        {
            var reports = new List<TrackBakeReport>();
            var paths = TrackScenes.AllPaths();
            using (var progress = new EditorProgressScope("Prepare track lighting"))
                for (var i = 0; i < paths.Count; i++)
                {
                    if (progress.Step(i, paths.Count, paths[i])) break;
                    reports.Add(TrackScenes.WithAdditive(paths[i], s => PrepareScene(s), SceneSave.Always));
                }
            AssetDatabase.SaveAssets();
            foreach (var r in reports) Debug.Log(r);
            return reports;
        }

        /// <summary>
        /// Changes only the shadow strength of lights that cast shadows. Returns the number of scenes changed.
        /// </summary>
        public static int ApplyShadowStrengthToAllTracks()
        {
            var settings = TrackBakeSettings.Load();
            var changed = TrackScenes.AllPaths()
                .Count(path => TrackScenes.WithAdditive(path, scene => ApplyShadowStrength(scene, settings), SceneSave.IfDirtyAndOpenedHere));
            Debug.Log($"[Lighting] Shadow strength {settings.ShadowStrength} (or the scene's BakedIndirectLighting value) applied: {changed} track scenes changed.");
            return changed;
        }

        /// <summary>
        /// Prepares and bakes each scene alone and saves it, then opens the previous scenes again from disk. Unsaved
        /// changes in open scenes are lost.
        /// </summary>
        public static List<TrackBakeReport> BakeTracks(IList<string> scenePaths, bool regenerateLightmapUVs = false)
        {
            var total = Stopwatch.StartNew();
            var reports = TrackScenes.RunSingle(scenePaths, "Bake track lighting", scene =>
            {
                var report = BakeScene(scene, regenerateLightmapUVs);
                Debug.Log(report);
                return report;
            });
            var baked = reports.Where(r => r.baked).ToList();
            Debug.Log($"[Lighting] Baked {baked.Count}/{reports.Count} tracks in {total.Elapsed.TotalMinutes:0.0} min " +
                      $"(bake {baked.Sum(r => r.bakeSeconds) / 60.0:0.0} min); lightmaps {baked.Sum(r => r.lightmapCount)}, " +
                      $"shadowmask {baked.Sum(r => r.shadowmaskBytes) / TrackBakeReport.BytesPerMB:0.0} MB (Android ≈ {baked.Sum(r => r.shadowmaskAndroidBytes) / TrackBakeReport.BytesPerMB:0.0} MB), " +
                      $"colour {baked.Sum(r => r.colorBytes) / TrackBakeReport.BytesPerMB:0.0} MB.");
            return reports;
        }

        /// <summary>Closes all other scenes first, because Unity bakes all loaded scenes together.</summary>
        public static TrackBakeReport BakeTrack(string scenePath, bool regenerateLightmapUVs = false) =>
            BakeScene(EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single), regenerateLightmapUVs);

        /// <summary>Returns the size of the files in bytes before and after.</summary>
        public static (long before, long after) ShrinkUnusedLightmapsOfAllTracks()
        {
            var settings = TrackBakeSettings.Load();
            long before = 0, after = 0;
            foreach (var scenePath in TrackScenes.AllPaths())
            {
                var folder = Path.ChangeExtension(scenePath, null);
                if (!AssetDatabase.IsValidFolder(folder) || TrackBakePreparer.UsesBakedIndirect(scenePath)) continue;
                foreach (var path in EditorAssets.FindPaths(LightmapFilter, folder))
                {
                    var name = Path.GetFileNameWithoutExtension(path);
                    if (!name.EndsWith("_light") && !name.EndsWith("_dir")) continue;
                    before += new FileInfo(path).Length;
                    LightmapPostProcess.ShrinkUnusedLightmap(path, settings.ColorLightmapMaxSize);
                    after += new FileInfo(path).Length;
                }
            }
            Debug.Log($"[Lighting] Unused lightmaps rewritten at ≤{settings.ColorLightmapMaxSize} px: {before / TrackBakeReport.BytesPerMB:0.0} MB → {after / TrackBakeReport.BytesPerMB:0.00} MB on disk.");
            return (before, after);
        }

        /// <summary>
        /// Applies the scene's <see cref="TrackLightingProfile"/> and everything else a bake needs. Running it again is
        /// safe. Existing lightmap UVs are kept unless they are to be created again.
        /// </summary>
        public static TrackBakeReport PrepareScene(Scene scene, bool regenerateLightmapUVs = false) =>
            TrackBakePreparer.Prepare(scene, regenerateLightmapUVs);

        static bool ApplyShadowStrength(Scene scene, TrackBakeSettings settings)
        {
            var n = 0;
            var strength = TrackBakePreparer.ShadowStrength(scene, settings);
            foreach (var light in TrackBakePreparer.SceneLights(scene).Where(l => l.shadows != LightShadows.None))
            {
                if (Mathf.Approximately(light.shadowStrength, strength)) continue;
                Undo.RecordObject(light, "Shadow strength");
                light.shadowStrength = strength;
                n++;
            }
            if (n > 0) EditorSceneManager.MarkSceneDirty(scene);
            return n > 0;
        }

        /// <summary>
        /// Checks for missing lightmaps too, because Unity reports success even when the lightmapper refused to start.
        /// </summary>
        static TrackBakeReport BakeScene(Scene scene, bool regenerateLightmapUVs)
        {
            var report = PrepareScene(scene, regenerateLightmapUVs);
            var faces = CollisionWinding.FixScene(scene);
            if (faces > 0) report.warnings.Add($"collision made double-sided again ({faces} faces added)");
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            var watch = Stopwatch.StartNew();
            if (!Lightmapping.Bake() || (report.staticRenderers > 0 && LightmapSettings.lightmaps.Length == 0))
            {
                report.warnings.Add("bake failed, was cancelled or produced no lightmaps (see the console)");
                return report;
            }
            report.bakeSeconds = watch.Elapsed.TotalSeconds;
            report.baked = true;
            LightmapPostProcess.Run(report, scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return report;
        }
    }
}
