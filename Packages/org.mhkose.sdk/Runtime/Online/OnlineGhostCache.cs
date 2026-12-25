using System;
using System.Collections.Generic;
using System.IO;
using MHK.Core;
using MHK.Ghosts;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>What the leaderboard said about a ghost when it was downloaded.</summary>
    [Serializable]
    public sealed class OnlineGhostInfo
    {
        /// <summary>The id from the ghost file's header.</summary>
        public string ghostId;
        public long runId;
        public long boardId;
        /// <summary>Account name of the uploader. The ghost shows it because the name in the file can be faked.</summary>
        public string username;
        public string country;
        public string trackId;
        public int finishMs;
        /// <summary>Number of accounts that reported the run.</summary>
        public int flags;
        /// <summary>When the ghost was stored, in UTC ticks. The oldest ones are deleted first.</summary>
        public long storedTicks;
    }

    /// <summary>Keeps downloaded ghosts on disk. Use it only on the main thread.</summary>
    public static partial class OnlineGhostCache
    {
        /// <summary>Folder inside <see cref="DataPaths.Ghosts"/>. Players already have it, so never rename it.</summary>
        public const string FolderName = "Online";
        const string IndexFile = "index.json";
        /// <summary>Most ghosts to keep. The oldest ones are deleted when there are more.</summary>
        public const int MaxEntries = 1000;

        [Serializable]
        sealed class Index
        {
            public List<OnlineGhostInfo> ghosts = new();
        }

        [AutoStaticsCleanup] static Dictionary<string, OnlineGhostInfo> byId;

        public static string Folder => Path.Combine(DataPaths.Ghosts, FolderName);

        /// <summary>Returns the path a ghost has in the cache, even if it is not there.</summary>
        public static string PathFor(string ghostId) => Path.Combine(Folder, SafeId(ghostId) + GhostFile.Extension);

        /// <summary>Returns true only if both the file and its info exist.</summary>
        public static bool TryGet(string ghostId, out OnlineGhostInfo info)
        {
            info = null;
            if (string.IsNullOrEmpty(ghostId)) return false;
            return Entries.TryGetValue(ghostId, out info) && File.Exists(PathFor(ghostId));
        }

        /// <summary>Stores a ghost, replaces an older copy of it, and deletes the oldest ghosts over the limit.</summary>
        public static void Store(OnlineGhostInfo info, byte[] file)
        {
            if (info == null || string.IsNullOrEmpty(info.ghostId)) throw new ArgumentException("ghost id missing", nameof(info));
            SafeFile.Write(PathFor(info.ghostId), s => s.Write(file, 0, file.Length));
            info.storedTicks = DateTime.UtcNow.Ticks;
            Entries[info.ghostId] = info;
            Evict();
            Save();
        }

        /// <summary>Replaces the info of a cached ghost and leaves its file alone.</summary>
        public static void Update(OnlineGhostInfo info)
        {
            if (info == null || !Entries.ContainsKey(info.ghostId)) return;
            Entries[info.ghostId] = info;
            Save();
        }

        public static void Remove(string ghostId)
        {
            if (string.IsNullOrEmpty(ghostId)) return;
            Entries.Remove(ghostId);
            TryDelete(PathFor(ghostId));
            Save();
        }

        static Dictionary<string, OnlineGhostInfo> Entries => byId ??= Load();

        static Dictionary<string, OnlineGhostInfo> Load()
        {
            var map = new Dictionary<string, OnlineGhostInfo>(StringComparer.OrdinalIgnoreCase);
            var path = Path.Combine(Folder, IndexFile);
            if (!File.Exists(path)) return map;
            try
            {
                var index = JsonUtility.FromJson<Index>(File.ReadAllText(path));
                if (index?.ghosts != null)
                    foreach (var g in index.ghosts)
                        if (g != null && !string.IsNullOrEmpty(g.ghostId)) map[g.ghostId] = g;
            }
            catch (Exception e)
            {
                var kept = SafeFile.Quarantine(path);
                Debug.LogWarning($"[Online] Ghost cache index unreadable ({e.Message}), starting empty" +
                                 (kept != null ? $"; kept as {kept}." : "."));
            }
            return map;
        }

        static void Save()
        {
            var index = new Index();
            index.ghosts.AddRange(Entries.Values);
            try
            {
                SafeFile.WriteAllText(Path.Combine(Folder, IndexFile), JsonUtility.ToJson(index));
            }
            catch (Exception e)
            {
                Debug.LogError($"[Online] Could not write the ghost cache index: {e.Message}");
            }
        }

        static void Evict()
        {
            if (Entries.Count <= MaxEntries) return;
            var oldest = new List<OnlineGhostInfo>(Entries.Values);
            oldest.Sort((a, b) => a.storedTicks.CompareTo(b.storedTicks));
            for (var i = 0; i < oldest.Count - MaxEntries; i++)
            {
                Entries.Remove(oldest[i].ghostId);
                TryDelete(PathFor(oldest[i].ghostId));
            }
        }

        static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException e)
            {
                Debug.LogWarning($"[Online] Could not delete {path}: {e.Message}");
            }
            catch (UnauthorizedAccessException e)
            {
                Debug.LogWarning($"[Online] Could not delete {path}: {e.Message}");
            }
        }

        /// <summary>Ids come from the server, so this keeps them from pointing outside the folder.</summary>
        static string SafeId(string id)
        {
            var chars = id.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i])) chars[i] = '_';
            return new string(chars);
        }
    }
}
