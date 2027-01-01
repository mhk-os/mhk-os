using System;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>Loads and saves JSON files in the player's data folder. A file that can't be read is kept as a .corrupt copy.</summary>
    public static partial class JsonStore
    {
        /// <summary>Overrides the data folder, so that tests don't touch the player's files. Null means the normal folder.</summary>
        [AutoStaticsCleanup] public static string Folder { get; set; }

        static string PathOf(string file) => Folder != null ? Path.Combine(Folder, file) : DataPaths.File(file);

        public static T Load<T>(string file) where T : new()
        {
            var path = PathOf(file);
            if (!File.Exists(path)) return new T();
            try
            {
                return JsonUtility.FromJson<T>(File.ReadAllText(path)) ?? new T();
            }
            catch (Exception e)
            {
                var kept = SafeFile.Quarantine(path);
                Debug.LogError($"[Save] Could not read {path} ({e.Message}); using defaults" +
                               (kept != null ? $", the file is kept as {kept}." : "."));
                return new T();
            }
        }

        public static void Save<T>(string file, T data)
        {
            var path = PathOf(file);
            try
            {
                SafeFile.WriteAllText(path, JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                Debug.LogError($"[Save] Could not write {path}: {e.Message}");
            }
        }
    }
}
