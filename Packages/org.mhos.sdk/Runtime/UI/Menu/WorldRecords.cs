using System.Collections.Generic;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.UI
{
    /// <summary>
    /// The world records of all tracks and engine classes. One request covers every track and its answer is kept for a
    /// minute.
    /// </summary>
    public static partial class WorldRecords
    {
        const float MaxAgeSeconds = 60f;

        [AutoStaticsCleanup] static Dictionary<(string, int), BoardInfo> boards;
        [AutoStaticsCleanup] static float fetchedAt = -1f;
        /// <summary>Not cleaned up automatically, because disposing a running task throws.</summary>
        [NoAutoStaticsCleanup] static Task<bool> pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetRequests() => pending = null;

        /// <summary>False before the first request and after a failed one.</summary>
        public static bool Online { get; private set; }

        /// <summary>Empty after a successful request.</summary>
        public static string LastError { get; private set; } = "";

        /// <summary>False when no record is known.</summary>
        public static bool TryGet(string trackId, int engineClass, out BoardInfo board)
        {
            board = null;
            return boards != null && !string.IsNullOrEmpty(trackId) && boards.TryGetValue((trackId.ToLowerInvariant(), engineClass), out board);
        }

        /// <summary>
        /// Asks the server when the records are out of date. Returns true when they are current and never throws.
        /// </summary>
        public static Task<bool> Load()
        {
            if (pending != null && !pending.IsCompleted) return pending;
            if (boards != null && fetchedAt >= 0f && Time.realtimeSinceStartup - fetchedAt < MaxAgeSeconds) return Task.FromResult(true);
            return pending = FetchAsync();
        }

        static async Task<bool> FetchAsync()
        {
            var r = await OnlineTimeTrials.ListBoards("", ListBoardsRequest.AnyEngineClass, RulesVersion.Current, "");
            if (!r.Ok)
            {
                Online = false;
                LastError = r.result.message ?? "";
                return false;
            }
            var content = GameRoot.Instance.Content;
            var map = new Dictionary<(string, int), BoardInfo>();
            foreach (var b in r.value)
            {
                if (b.bestMs <= 0 || string.IsNullOrEmpty(b.trackId)) continue;
                var track = content.Get<TrackDefinition>(b.trackId);
                var variant = track != null ? TrackVariants.ForMode(track, "", false) : null;
                if (variant == null || (b.variant ?? "") != variant.Key || b.laps != track.defaultLaps
                    || b.trackVersion != variant.ContentVersion) continue;
                map[(b.trackId.ToLowerInvariant(), b.engineClass)] = b;
            }
            boards = map;
            fetchedAt = Time.realtimeSinceStartup;
            Online = true;
            LastError = "";
            return true;
        }
    }
}
