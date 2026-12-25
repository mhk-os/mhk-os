using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>
    /// Fetches player profiles and the score ranking. Screens ask for the players they show with <see cref="Want"/> and read
    /// them with <see cref="TryGetSummary"/> after <see cref="Changed"/>. Use it only on the main thread.
    /// </summary>
    public static partial class OnlineProfiles
    {
        /// <summary>Seconds until <see cref="Want"/> fetches a cached summary again.</summary>
        public const float SummaryMaxAge = 60f;
        /// <summary>Seconds until <see cref="Get"/> fetches a cached profile again.</summary>
        public const float ProfileMaxAge = 20f;
        const float RetryAfterFailure = 15f;

        /// <summary>Raised when new summaries arrived.</summary>
        public static event Action Changed;

        [AutoStaticsCleanup] static Dictionary<long, (PlayerSummary summary, float at)> summaries;
        [AutoStaticsCleanup] static Dictionary<long, (PlayerProfile profile, float at)> profiles;
        [AutoStaticsCleanup] static Dictionary<long, Task<OnlineResult<PlayerProfile>>> profileRequests;
        [AutoStaticsCleanup] static HashSet<long> pending, inFlight;
        [AutoStaticsCleanup] static bool flushScheduled;
        [AutoStaticsCleanup] static (ulong account, bool moderator) cacheFor;

        /// <summary>Lists the accounts that allow it. An empty search matches all of them.</summary>
        public static async Task<OnlineResult<PlayerPage>> ListPlayers(int offset, int limit, string search, PlayerSort sort)
        {
            var request = new PlayerListRequest { offset = Mathf.Max(0, offset), limit = Limit(limit), search = Search(search), sort = sort };
            var r = await OnlineService.Call(MessageType.ListPlayers, request.Write, PlayerPage.Read, false);
            if (r.Ok) Remember(r.value.players, null);
            return r;
        }

        /// <summary>Lists accounts by score, together with the logged-in account's own row.</summary>
        public static async Task<OnlineResult<PlayerPage>> ScoreLeaderboard(int offset, int limit, string search)
        {
            var request = new PlayerListRequest { offset = Mathf.Max(0, offset), limit = Limit(limit), search = Search(search) };
            var r = await OnlineService.Call(MessageType.ScoreLeaderboard, request.Write, PlayerPage.ReadRanked, false);
            if (r.Ok) Remember(r.value.players, r.value.mine);
            return r;
        }

        /// <summary>Fetches the summaries of the first <see cref="PlayerSummary.MaxList"/> accounts and leaves out unknown ones.</summary>
        public static async Task<OnlineResult<List<PlayerSummary>>> GetMany(IReadOnlyList<long> accountIds)
        {
            var request = new GetProfilesRequest();
            for (var i = 0; i < accountIds.Count && request.ids.Count < PlayerSummary.MaxList; i++)
                if (!request.ids.Contains(accountIds[i])) request.ids.Add(accountIds[i]);
            if (request.ids.Count == 0) return new OnlineResult<List<PlayerSummary>>(OnlineResult.Success, new List<PlayerSummary>());
            var r = await OnlineService.Call(MessageType.GetProfiles, request.Write, PlayerSummary.ReadSummaries, false);
            if (r.Ok) Remember(r.value, null);
            return r;
        }

        /// <summary>Gets a profile from the cache or the server. With <paramref name="fresh"/> it skips the cache.</summary>
        public static Task<OnlineResult<PlayerProfile>> Get(long accountId, bool fresh = false)
        {
            Validate();
            if (!fresh && profiles != null && profiles.TryGetValue(accountId, out var cached) && Time.realtimeSinceStartup - cached.at < ProfileMaxAge)
                return Task.FromResult(new OnlineResult<PlayerProfile>(OnlineResult.Success, cached.profile));
            profileRequests ??= new Dictionary<long, Task<OnlineResult<PlayerProfile>>>();
            if (profileRequests.TryGetValue(accountId, out var running)) return running;
            var task = GetAsync(accountId);
            if (!task.IsCompleted) profileRequests[accountId] = task;
            return task;
        }

        static async Task<OnlineResult<PlayerProfile>> GetAsync(long accountId)
        {
            try
            {
                var r = await OnlineService.Call(MessageType.GetProfile, w => w.I64(accountId), PlayerProfile.Read, false);
                if (r.Ok)
                {
                    Validate();
                    (profiles ??= new Dictionary<long, (PlayerProfile, float)>())[accountId] = (r.value, Time.realtimeSinceStartup);
                    Remember(new List<PlayerSummary> { r.value.player }, null);
                }
                return r;
            }
            finally
            {
                profileRequests?.Remove(accountId);
            }
        }

        /// <summary>Lists an account's runs on every board, with the latest upload first.</summary>
        public static Task<OnlineResult<(int total, List<RunEntry> runs)>> PlayerRuns(long accountId, int offset, int limit)
        {
            var request = new IdPageRequest { id = accountId, offset = Mathf.Max(0, offset), limit = (ushort)Mathf.Clamp(limit, 1, LeaderboardPage.MaxLimit) };
            return OnlineService.Call(MessageType.PlayerRuns, request.Write, ModListFlaggedRequest.ReadAnswer, false);
        }

        /// <summary>Sets whether the logged-in account appears in the players list.</summary>
        public static async Task<OnlineResult> SetListed(bool listed)
        {
            var r = await OnlineService.Call(MessageType.SetProfileListed, w => w.Bool(listed), true);
            var me = OnlineService.Account;
            if (r.Ok && me != null && profiles != null && profiles.TryGetValue((long)me.id, out var own)) own.profile.listed = listed;
            return r;
        }

        /// <summary>Reads a summary from the cache, no matter how old it is.</summary>
        public static bool TryGetSummary(long accountId, out PlayerSummary summary)
        {
            Validate();
            summary = null;
            return summaries != null && summaries.TryGetValue(accountId, out var e) && (summary = e.summary) != null;
        }

        /// <summary>Fetches a summary on the next frame if it is missing or old. Ignores the id 0, which AI karts have.</summary>
        public static void Want(long accountId)
        {
            if (accountId <= 0) return;
            Validate();
            if (summaries != null && summaries.TryGetValue(accountId, out var e) && Time.realtimeSinceStartup - e.at < SummaryMaxAge) return;
            if (inFlight != null && inFlight.Contains(accountId)) return;
            (pending ??= new HashSet<long>()).Add(accountId);
            if (flushScheduled) return;
            flushScheduled = true;
            FlushAsync().ContinueWith(t => Debug.LogException(t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        /// <summary>Removes an account from the cache, for example after a moderator changed it.</summary>
        public static void Invalidate(long accountId)
        {
            summaries?.Remove(accountId);
            profiles?.Remove(accountId);
        }

        static async Task FlushAsync()
        {
            await Awaitable.NextFrameAsync();
            flushScheduled = false;
            if (pending == null || pending.Count == 0) return;
            var ids = new List<long>(pending);
            pending.Clear();
            inFlight ??= new HashSet<long>();
            foreach (var id in ids) inFlight.Add(id);
            var batches = new List<Task>();
            for (var start = 0; start < ids.Count; start += PlayerSummary.MaxList)
                batches.Add(FetchAsync(ids.GetRange(start, Mathf.Min(PlayerSummary.MaxList, ids.Count - start))));
            await Task.WhenAll(batches);
        }

        static async Task FetchAsync(List<long> ids)
        {
            var r = await GetMany(ids);
            foreach (var id in ids) inFlight?.Remove(id);
            summaries ??= new Dictionary<long, (PlayerSummary, float)>();
            var now = Time.realtimeSinceStartup;
            var answered = new HashSet<long>();
            if (r.Ok)
                foreach (var s in r.value) answered.Add(s.accountId);
            foreach (var id in ids)
            {
                if (answered.Contains(id)) continue;
                summaries.TryGetValue(id, out var old);
                summaries[id] = r.Ok ? ((PlayerSummary)null, now) : (old.summary, now - SummaryMaxAge + RetryAfterFailure);
            }
        }

        static void Remember(List<PlayerSummary> players, PlayerSummary mine)
        {
            Validate();
            summaries ??= new Dictionary<long, (PlayerSummary, float)>();
            var now = Time.realtimeSinceStartup;
            foreach (var p in players)
                if (p != null) summaries[p.accountId] = (p, now);
            if (mine != null) summaries[mine.accountId] = (mine, now);
            Changed?.Invoke();
        }

        static void Validate()
        {
            var me = OnlineService.Account;
            var key = (me?.id ?? 0, me?.IsModerator ?? false);
            if (key == cacheFor) return;
            cacheFor = key;
            summaries?.Clear();
            profiles?.Clear();
        }

        static ushort Limit(int limit) => (ushort)Mathf.Clamp(limit, 1, PlayerSummary.MaxList);

        static string Search(string search) => OnlineTimeTrials.Clip(search?.Trim(), Account.MaxUsername);
    }
}
