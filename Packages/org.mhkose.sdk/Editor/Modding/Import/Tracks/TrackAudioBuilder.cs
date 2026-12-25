using System.IO;
using MHK.Audio;
using MHK.Effects;
using MHK.Race;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MHK.Editor.Modding.Import
{
    /// <summary>
    /// Adds the ambient sounds of an imported track. Sounds loop unless the export gives them a time in the race.
    /// </summary>
    public static class TrackAudioBuilder
    {
        public static void BuildSounds(TrackImportContext c, Transform root)
        {
            if (c.Json["sounds"] is not JArray sounds || sounds.Count == 0) return;
            var group = ImportHierarchy.CreateChild(root, "Sounds");
            foreach (var snd in sounds)
            {
                var file = ExportJson.Str(snd["sound"]);
                if (file == null) continue;
                var go = ImportHierarchy.CreateChild(group, ExportJson.Str(snd["name"]) ?? Path.GetFileNameWithoutExtension(file));
                go.localPosition = ExportJson.Pos(snd["pos"], c.Scale);
                if (snd["event"] is JObject ev) AddEventSound(c, go.gameObject, file, ev);
                else AddLoopSound(c, go.gameObject, file, snd);
            }
        }

        static AudioClip ImportClip(TrackImportContext c, string file)
        {
            var src = Path.GetFullPath(Path.Combine(c.Dir, file));
            return ImportAssets.ImportAudio(src, $"{ImportAssets.PackFolder(c.Settings.pack)}/Audio/{AssetPaths.SafeFileName(Path.GetFileNameWithoutExtension(src))}", false);
        }

        static void AddEventSound(TrackImportContext c, GameObject host, string file, JObject ev)
        {
            var clip = ImportClip(c, file);
            if (clip == null) return;
            var window = ExportJson.Items(ev["window"]);
            var shot = host.AddComponent<TrackEventSound>();
            shot.clip = clip;
            shot.period = ExportJson.F(ev["period"], 1f);
            shot.windowStart = window.Count > 0 ? ExportJson.F(window[0]) : 0f;
            shot.windowEnd = window.Count > 1 ? ExportJson.F(window[1]) : shot.windowStart + 0.1f;
            shot.volume = Mathf.Clamp01(ExportJson.F(ev["volume"], 1f));
            shot.range = new SoundRange
            {
                fullVolumeDistance = c.Settings.ambienceMinDistance * c.Scale,
                fadeDistance = ExportJson.F(ev["maxDistance"], c.Settings.ambienceMaxDistance) * c.Scale,
            };
        }

        /// <summary>The file path is relative to the track's export folder.</summary>
        public static void AddLoopSound(TrackImportContext c, GameObject host, string file, JToken entry)
        {
            var s = c.Settings;
            var clip = ImportClip(c, file);
            if (clip == null) return;
            host.AddComponent<EffectLoopSound>().Configure(clip,
                Mathf.Clamp01(ExportJson.F(entry["volume"], s.ambienceVolume)),
                ExportJson.F(entry["minDistance"], s.ambienceMinDistance) * c.Scale,
                ExportJson.F(entry["maxDistance"], s.ambienceMaxDistance) * c.Scale);
        }
    }
}
