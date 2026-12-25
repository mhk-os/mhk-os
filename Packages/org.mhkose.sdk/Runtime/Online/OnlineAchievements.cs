using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using AchievementList = MHK.Achievements.Achievements;

namespace MHK.Online
{
    /// <summary>Syncs achievement progress with the logged-in account, including progress made while logged out.</summary>
    public static partial class OnlineAchievements
    {
        const float RetrySeconds = 30f;

        [AutoStaticsCleanup] static ulong accountId;
        [AutoStaticsCleanup] static bool syncing;
        [AutoStaticsCleanup] static bool again;
        [AutoStaticsCleanup] static bool retryScheduled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Listen()
        {
            OnlineService.Changed -= OnOnlineChanged;
            OnlineService.Changed += OnOnlineChanged;
            OnOnlineChanged();
        }

        static void OnOnlineChanged()
        {
            var id = OnlineService.Account?.id ?? 0;
            if (id == accountId) return;
            accountId = id;
            AchievementList.SetAccountTotals(null);
            Sync();
        }

        /// <summary>Sends new progress and fetches the account's totals. Does nothing while logged out.</summary>
        internal static void Sync()
        {
            if (accountId == 0) return;
            if (syncing)
            {
                again = true;
                return;
            }
            RunSync().LogExceptionsAndForget();
        }

        static async Awaitable RunSync()
        {
            syncing = true;
            try
            {
                while (accountId != 0)
                {
                    var account = accountId;
                    again = false;
                    var batch = AchievementList.TakeBatch();
                    var r = await OnlineService.Call(MessageType.SyncAchievements, batch.Write, AchievementTotals.Read, true);
                    var refused = r.result.status == Status.BadRequest;
                    if (refused) Debug.LogWarning($"[Achievements] The server refused achievement progress, it is dropped: {r.result.message}");
                    if (r.Ok || refused) AchievementList.Delivered(batch);
                    if (account != accountId) continue;
                    if (!r.Ok)
                    {
                        if (refused && !batch.IsEmpty) continue;
                        if (Transient(r.result.status)) RetryLater().LogExceptionsAndForget();
                        else if (!refused) Debug.LogWarning($"[Achievements] Achievements not synced: {r.result.message}");
                        return;
                    }
                    AchievementList.SetAccountTotals(r.value);
                    if (!again && !AchievementList.HasPending) return;
                }
            }
            finally
            {
                syncing = false;
            }
        }

        static bool Transient(Status? status) => status is null or Status.ServerError or Status.RateLimited;

        static async Awaitable RetryLater()
        {
            if (retryScheduled) return;
            retryScheduled = true;
            try
            {
                await Awaitable.WaitForSecondsAsync(RetrySeconds, Application.exitCancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                retryScheduled = false;
            }
            Sync();
        }

        /// <summary>Fetches how many players unlocked these achievements. An empty list means all of them.</summary>
        internal static void FetchShares(List<string> ids) => FetchSharesAsync(ids).LogExceptionsAndForget();

        static async Awaitable FetchSharesAsync(List<string> ids)
        {
            var request = new AchievementSharesRequest();
            request.ids.AddRange(ids);
            var r = await OnlineService.Call(MessageType.AchievementShares, request.Write, AchievementShareCounts.Read, false);
            if (r.Ok) AchievementList.SetShares(r.value);
        }
    }
}
