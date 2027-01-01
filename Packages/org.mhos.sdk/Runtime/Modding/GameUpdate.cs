using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Checks GitHub for a newer build of the game, at start and then regularly while the game runs. Dev builds have
    /// build number 0 and never check.
    /// </summary>
    public static partial class GameUpdate
    {
        public const string Repo = "moorhuhn-os/mh-os";
        const string CacheKey = Repo + ".releases";
        const int ReleasesPerPage = 5;
        const float RecheckSeconds = 60f * 60f;
        const float RetrySeconds = 10f * 60f;

        static readonly Regex BuildName = new(@"^\s*Build\s+(\d+)", RegexOptions.CultureInvariant);

        [AutoStaticsCleanup] static int latestNumber;
        [AutoStaticsCleanup] static string releaseUrl;

        public static bool Available => latestNumber > BuildInfo.Number && BuildInfo.Number > 0 && !string.IsNullOrEmpty(releaseUrl);

        /// <summary>Web page of the newest release, null until a check finds one.</summary>
        public static string ReleaseUrl => releaseUrl;

        /// <summary>Raised on the main thread when a check finds a different newest release.</summary>
        public static event Action Changed;

        [Serializable]
        sealed class Release
        {
            public string name, html_url;
            public bool draft, prerelease;
        }

        [Serializable]
        sealed class ReleaseList
        {
            public Release[] items;
        }

        internal static void Check(CancellationToken ct)
        {
            if (BuildInfo.Number <= 0) return;
            CheckRepeatedlyAsync(ct).LogExceptionsAndForget();
        }

        /// <summary>Waits in real time, because game time stops while a race is paused.</summary>
        static async Awaitable CheckRepeatedlyAsync(CancellationToken ct)
        {
            try
            {
                while (true)
                {
                    var done = await CheckOnceAsync(ct);
                    await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(done ? RecheckSeconds : RetrySeconds), ct);
                    await Awaitable.MainThreadAsync();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        /// <summary>Returns false if the check failed and should be repeated sooner.</summary>
        static async Awaitable<bool> CheckOnceAsync(CancellationToken ct)
        {
            var cache = ModSources.RepoCache.Load(CacheKey);
            try
            {
                var body = await ModSources.FetchAsync($"{ModSources.ApiBase}/repos/{Repo}/releases?per_page={ReleasesPerPage}", cache, ct);
                cache.Save(CacheKey);
                var (number, url) = Newest(JsonUtility.FromJson<ReleaseList>("{\"items\":" + body + "}"));
                if (number <= 0)
                {
                    Debug.LogWarning("[GameUpdate] No release named \"Build <n>\" found.");
                    return true;
                }
                if (number == latestNumber && url == releaseUrl) return true;
                latestNumber = number;
                releaseUrl = url;
                Debug.Log($"[GameUpdate] Newest release build {number} ({url}), this is build {BuildInfo.Number}: {(Available ? "update available" : "up to date")}.");
                Changed?.Invoke();
                return true;
            }
            catch (ModSources.SourceException e)
            {
                Debug.Log($"[GameUpdate] Check failed: {e.Message}");
                return false;
            }
            catch (ArgumentException e)
            {
                Debug.LogWarning($"[GameUpdate] Unexpected answer: {e.Message}");
                return false;
            }
        }

        /// <summary>Picks the highest build number, because releases can be published out of order.</summary>
        static (int number, string url) Newest(ReleaseList list)
        {
            var newest = (number: 0, url: (string)null);
            if (list?.items == null) return newest;
            foreach (var r in list.items)
            {
                if (r == null || r.draft || r.prerelease || string.IsNullOrEmpty(r.html_url)) continue;
                var match = BuildName.Match(r.name ?? "");
                if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > newest.number)
                    newest = (n, r.html_url);
            }
            return newest;
        }
    }
}
