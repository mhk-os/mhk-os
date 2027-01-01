using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Ghosts;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>Reads the time trial leaderboards, and uploads and downloads their ghosts. Use it only on the main thread.</summary>
    public static partial class OnlineTimeTrials
    {
        /// <summary>Most downloads at the same time. The others wait.</summary>
        public const int MaxConcurrentDownloads = 6;
        static readonly TimeSpan TransferTimeout = TimeSpan.FromSeconds(90);

        /// <summary>Raised when <see cref="TryGetUploaded"/> can have new results.</summary>
        public static event Action Changed;

        [AutoStaticsCleanup] static Dictionary<string, RunEntry> uploaded;
        [AutoStaticsCleanup] static ulong uploadedFor;
        [AutoStaticsCleanup] static Dictionary<string, Task<OnlineResult<OnlineGhostInfo>>> downloads;
        [AutoStaticsCleanup] static Queue<TaskCompletionSource<bool>> waitingDownloads;
        [AutoStaticsCleanup] static int activeDownloads;
        [AutoStaticsCleanup] static string autoUploadGhost;
        [NoAutoStaticsCleanup] static Task<OnlineResult<UploadResult>> autoUpload;

        /// <summary>The generated cleanup would dispose the task, which throws while it is still running.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetRequests() => autoUpload = null;

        /// <summary>
        /// Lists the leaderboards of a track, with the latest upload first. <see cref="ListBoardsRequest"/> has the values that
        /// match everything.
        /// </summary>
        public static Task<OnlineResult<List<BoardInfo>>> ListBoards(string trackId, int engineClass, int rulesVersion, string variant)
        {
            var request = new ListBoardsRequest
            {
                trackId = trackId ?? "", engineClass = (byte)Mathf.Clamp(engineClass, 0, 255), rulesVersion = rulesVersion,
                variant = variant ?? BoardInfo.AnyVariant,
            };
            return OnlineService.Call(MessageType.ListBoards, request.Write, ListBoardsRequest.ReadAnswer, false);
        }

        /// <summary>Gets a page of a leaderboard. The filter can be null.</summary>
        public static Task<OnlineResult<LeaderboardPage>> GetLeaderboard(long boardId, int offset, int limit, LeaderboardFilter filter)
        {
            var request = new GetLeaderboardRequest
            {
                boardId = boardId, offset = Mathf.Max(0, offset), limit = (ushort)Mathf.Clamp(limit, 1, LeaderboardPage.MaxLimit),
                filter = filter ?? new LeaderboardFilter(),
            };
            return OnlineService.Call(MessageType.GetLeaderboard, request.Write, LeaderboardPage.Read, false);
        }

        /// <summary>Uploads a stored ghost. Fails if a mod replaces any of the content it was driven with.</summary>
        public static async Task<OnlineResult<UploadResult>> Upload(GhostEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.location)) return OnlineResult.Failed("This ghost has no file to upload.");
            var modified = ModifiedContent(entry.header);
            if (modified != null) return new OnlineResult(Status.Forbidden, modified);
            var login = await OnlineService.EnsureLoggedIn();
            if (!login.Ok) return login;
            var content = await OnlineLobby.EnsureContent();
            if (!content.Ok) return content;
            byte[] file;
            try
            {
                file = File.ReadAllBytes(entry.location);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return OnlineResult.Failed($"Could not read the ghost file: {e.Message}");
            }
            if (file.Length > UploadRunRequest.MaxFile) return new OnlineResult(Status.TooLarge, "The ghost file is too large to upload.");
            var r = await OnlineService.Call(MessageType.UploadRun, new UploadRunRequest { file = file }.Write, UploadResult.Read, true, TransferTimeout);
            if (r.Ok)
            {
                var run = r.value.run;
                Remember(run);
                if (r.value.personalBest && uploaded != null)
                    foreach (var previous in uploaded.Values)
                        if (previous.boardId == run.boardId && previous.runId != run.runId)
                            previous.rank = 0;
                Achievements.AchievementStats.Add(Achievements.AchievementStats.TimeTrialsUploaded);
                Changed?.Invoke();
            }
            return r;
        }

        static string ModifiedContent(GhostHeader h)
        {
            var registry = GameRoot.Instance != null ? GameRoot.Instance.Content : null;
            if (registry == null || h == null) return null;
            return Replaced(registry, h.kartId) ?? Replaced(registry, h.characterId) ?? Replaced(registry, h.trackId)
                ?? ModifiedVariant(registry, h);
        }

        static string ModifiedVariant(Modding.ContentRegistry registry, GhostHeader h)
        {
            var variant = Modding.TrackVariants.Of(registry.Get<Modding.TrackDefinition>(h.trackId), registry)?.Resolve(h.variant);
            if (variant == null) return null;
            var replaced = Modding.TrackVariants.ReplacedOverlays(registry);
            for (var i = 0; i < variant.Selected.Count; i++)
            {
                var overlay = variant.Selected[i];
                var modified = ReplacedInLoadOrder(registry, variant.OptionOf(i)) ?? ReplacedInLoadOrder(registry, overlay);
                if (modified != null) return modified;
                foreach (var (old, by) in replaced)
                    if (by == overlay)
                        return $"This run uses {old.Id} replaced by {by.OwnerPackId}. Runs with modified content can't be uploaded.";
            }
            return null;
        }

        static string ReplacedInLoadOrder(Modding.ContentRegistry registry, Modding.ContentDefinition effective)
        {
            foreach (var pack in registry.Packs)
            {
                if (pack == null || pack == effective.OwnerPack) continue;
                foreach (var def in pack.content)
                    if (def != null && string.Equals(def.Id, effective.Id, StringComparison.OrdinalIgnoreCase))
                        return $"This run uses {effective.Id} replaced by {effective.OwnerPackId}. Runs with modified content can't be uploaded.";
            }
            return null;
        }

        static string Replaced(Modding.ContentRegistry registry, string id)
        {
            var by = ContentManifests.OverriddenBy(registry, id);
            return by != null ? $"This run uses {id} replaced by {by}. Runs with modified content can't be uploaded." : null;
        }

        /// <summary>Downloads a run's ghost into the <see cref="OnlineGhostCache"/>, unless it is already there.</summary>
        public static Task<OnlineResult<OnlineGhostInfo>> Download(RunEntry run)
        {
            var cached = CachedInfo(run);
            if (cached != null)
            {
                if (!string.IsNullOrEmpty(run.username) && cached.username != run.username)
                {
                    cached.username = run.username;
                    OnlineGhostCache.Update(cached);
                }
                return Task.FromResult(new OnlineResult<OnlineGhostInfo>(OnlineResult.Success, cached));
            }
            downloads ??= new Dictionary<string, Task<OnlineResult<OnlineGhostInfo>>>(StringComparer.OrdinalIgnoreCase);
            if (downloads.TryGetValue(run.ghostId, out var running)) return running;
            var task = DownloadAsync(run);
            if (!task.IsCompleted) downloads[run.ghostId] = task;
            return task;
        }

        /// <summary>Whether the run's ghost is in the cache. The run id has to match too, because another server can have the same ghost.</summary>
        public static bool IsCached(RunEntry run) => CachedInfo(run) != null;

        static OnlineGhostInfo CachedInfo(RunEntry run) =>
            run != null && OnlineGhostCache.TryGet(run.ghostId, out var info) && info.runId == run.runId ? info : null;

        /// <summary>Reports a problem in a downloaded ghost and returns how many accounts have reported the run.</summary>
        public static async Task<OnlineResult<int>> ReportRun(string ghostId, long runId, FlagReason reason, float atSeconds, string detail)
        {
            var request = new ReportRunRequest
            {
                runId = runId, reason = reason, atSeconds = float.IsFinite(atSeconds) ? atSeconds : 0f, detail = Clip(detail, RunReport.MaxDetail),
            };
            var r = await OnlineService.Call<int>(MessageType.ReportRun, request.Write, TimeTrialWire.U32, true);
            if (r.Ok && OnlineGhostCache.TryGet(ghostId, out var info) && info.runId == runId && info.flags != r.value)
            {
                info.flags = r.value;
                OnlineGhostCache.Update(info);
            }
            return r;
        }

        /// <summary>Gets why a run is hidden. Only moderators and the run's owner can ask.</summary>
        public static Task<OnlineResult<RunHiddenInfo>> HiddenReason(long runId) =>
            OnlineService.Call(MessageType.RunHiddenReason, new IdRequest { id = runId }.Write, RunHiddenInfo.Read, true);

        /// <summary>Lists the account's runs on a track, including hidden ones.</summary>
        public static async Task<OnlineResult<List<RunEntry>>> MyRuns(string trackId)
        {
            var r = await OnlineService.Call(MessageType.MyRuns, w => w.String(trackId ?? "", BoardInfo.MaxTrackId), ListAnswers.ReadRuns, true);
            if (r.Ok)
            {
                foreach (var run in r.value) Remember(run);
                Changed?.Invoke();
            }
            return r;
        }

        /// <summary>Finds the run of a local ghost, if it was uploaded or listed by <see cref="MyRuns"/> since the game started.</summary>
        public static bool TryGetUploaded(string ghostId, out RunEntry run)
        {
            run = null;
            var account = OnlineService.Account;
            if (account == null || uploaded == null || account.id != uploadedFor || string.IsNullOrEmpty(ghostId)) return false;
            return uploaded.TryGetValue(ghostId, out run);
        }

        /// <summary>Uploads a new personal best in the background if the player's settings allow it.</summary>
        public static void AutoUploadBest(GhostEntry entry)
        {
            var root = GameRoot.Instance;
            if (entry == null || root == null || !root.Settings.autoUploadBests || OnlineService.Username == null) return;
            autoUploadGhost = entry.Id;
            autoUpload = Upload(entry);
            LogAutoUpload(entry.Id, autoUpload).ContinueWith(t => Debug.LogException(t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        static async Task LogAutoUpload(string ghostId, Task<OnlineResult<UploadResult>> upload)
        {
            var r = await upload;
            if (r.Ok) Debug.Log($"[Online] Uploaded record {ghostId}: run {r.value.run.runId}, rank {r.value.run.rank}.");
            else Debug.Log($"[Online] Record upload of {ghostId} failed: {r.result.message}");
        }

        /// <summary>Finds the automatic upload of a ghost, which can still be running.</summary>
        public static bool TryGetAutoUpload(string ghostId, out Task<OnlineResult<UploadResult>> upload)
        {
            upload = autoUploadGhost != null && autoUploadGhost == ghostId ? autoUpload : null;
            return upload != null;
        }

        static void Remember(RunEntry run)
        {
            var account = OnlineService.Account;
            if (run == null || account == null || string.IsNullOrEmpty(run.ghostId)) return;
            if (uploaded == null || uploadedFor != account.id)
            {
                uploaded = new Dictionary<string, RunEntry>(StringComparer.OrdinalIgnoreCase);
                uploadedFor = account.id;
            }
            uploaded[run.ghostId] = run;
        }

        static async Task<OnlineResult<OnlineGhostInfo>> DownloadAsync(RunEntry run)
        {
            try
            {
                await AcquireDownloadSlot();
                OnlineResult<DownloadRunResponse> r;
                try
                {
                    r = await OnlineService.Call(MessageType.DownloadRun, new IdRequest { id = run.runId }.Write, DownloadRunResponse.Read, false, TransferTimeout);
                }
                finally
                {
                    ReleaseDownloadSlot();
                }
                return r.Ok ? StoreDownload(r.value) : r.result;
            }
            finally
            {
                downloads?.Remove(run.ghostId);
            }
        }

        static OnlineResult<OnlineGhostInfo> StoreDownload(DownloadRunResponse d)
        {
            GhostHeader header;
            try
            {
                using var stream = new MemoryStream(d.file, false);
                header = GhostFile.Read(stream, true).header;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException || e is FormatException)
            {
                return OnlineResult.Failed($"The server sent a damaged ghost ({e.Message}).");
            }
            if (header == null || string.IsNullOrEmpty(header.id) || !string.Equals(header.id, d.run.ghostId, StringComparison.OrdinalIgnoreCase))
                return OnlineResult.Failed("The server sent another ghost than the run it named.");
            var info = new OnlineGhostInfo
            {
                ghostId = header.id, runId = d.run.runId, boardId = d.run.boardId, username = d.run.username, country = d.run.country,
                trackId = header.trackId, finishMs = d.run.finishMs, flags = d.run.flags,
            };
            try
            {
                OnlineGhostCache.Store(info, d.file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return OnlineResult.Failed($"Could not store the ghost: {e.Message}");
            }
            return new OnlineResult<OnlineGhostInfo>(OnlineResult.Success, info);
        }

        static Task AcquireDownloadSlot()
        {
            if (activeDownloads < MaxConcurrentDownloads)
            {
                activeDownloads++;
                return Task.CompletedTask;
            }
            var wait = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            (waitingDownloads ??= new Queue<TaskCompletionSource<bool>>()).Enqueue(wait);
            return wait.Task;
        }

        static void ReleaseDownloadSlot()
        {
            if (waitingDownloads != null && waitingDownloads.Count > 0) waitingDownloads.Dequeue().SetResult(true);
            else activeDownloads--;
        }

        internal static string Clip(string s, int maxBytes)
        {
            s ??= "";
            var bytes = 0;
            for (var i = 0; i < s.Length; i++)
            {
                var pair = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]);
                var size = pair ? 4 : s[i] < 0x80 ? 1 : s[i] < 0x800 ? 2 : char.IsSurrogate(s[i]) ? 0 : 3;
                if (size == 0 || bytes + size > maxBytes) return s.Substring(0, i);
                bytes += size;
                if (pair) i++;
            }
            return s;
        }
    }
}
