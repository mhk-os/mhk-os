using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>How the game's administrators rate a mod repository.</summary>
    public enum ModLabel { None, Featured, Inappropriate, Harmful }

    public static partial class ModSources
    {
        /// <summary>GitHub topic a mod's repository needs to show up in the game.</summary>
        public const string Topic = "mhk-os-mod";
        /// <summary>Command-line option with another address of the featured and flagged lists.</summary>
        public const string ListsOption = "-modLists";
        public const string DefaultLists = "https://mhk-os.moorhuhn.online/mods";

        const string FeaturedFile = "featured.txt", FlaggedFile = "flagged.txt";
        const string GitHubSite = "https://github.com";
        const string SearchQuota = "search";
        const int SearchPageSize = 100, MaxSearchPages = 3, ParallelManifests = 6;
        const float SearchAgainSeconds = 600f;

        /// <summary>A mod found on GitHub or on the featured list.</summary>
        public sealed class DiscoveredMod
        {
            public string repo, title, description;
            public int stars;
        }

        [AutoStaticsCleanup] static List<DiscoveredMod> discovered;
        [AutoStaticsCleanup] static Dictionary<string, (ModLabel label, string reason)> labels;
        [AutoStaticsCleanup] static bool discovering;
        [AutoStaticsCleanup] static float discoveredAt;
        [AutoStaticsCleanup] static string discoveryError;

        /// <summary>Editor only. Another address of the featured and flagged lists, empty for the default.</summary>
        [NoAutoStaticsCleanup] public static Func<string> EditorListsBase { get; set; }

        /// <summary>Mods found by the last search. Featured mods come first and flagged ones last.</summary>
        public static IReadOnlyList<DiscoveredMod> Discovered => (IReadOnlyList<DiscoveredMod>)discovered ?? Array.Empty<DiscoveredMod>();

        public static bool Discovering => discovering;

        /// <summary>Why the last search is incomplete, null when everything loaded.</summary>
        public static string DiscoveryError => discoveryError;

        static Dictionary<string, (ModLabel label, string reason)> Labels =>
            labels ??= ParseLabels(ReadText(ListPath(FeaturedFile)), ReadText(ListPath(FlaggedFile)));

        public static ModLabel LabelOf(string repo) => Labels.TryGetValue(repo, out var l) ? l.label : ModLabel.None;

        /// <summary>The administrators' reason for flagging <paramref name="repo"/>, null when it isn't flagged.</summary>
        public static string FlagReason(string repo) => IsFlagged(repo) ? Labels[repo].reason : null;

        public static bool IsFlagged(string repo) => LabelOf(repo) is ModLabel.Harmful or ModLabel.Inappropriate;

        /// <summary>Searches GitHub for mods. Recent results are kept unless <paramref name="refresh"/> is set.</summary>
        public static void Discover(bool refresh)
        {
            var root = GameRoot.Instance;
            var recent = discovered != null && discoveryError == null && Time.realtimeSinceStartup - discoveredAt < SearchAgainSeconds;
            if (discovering || root == null || (recent && !refresh)) return;
            DiscoverAsync(InSession(root.destroyCancellationToken)).LogExceptionsAndForget();
        }

        /// <summary>Lists <paramref name="repo"/> as a source if needed and installs its newest release that works with this game.</summary>
        public static async Awaitable<bool> AddAndInstallAsync(string repo, CancellationToken ct)
        {
            if (Find(repo) == null) List(repo);
            return await InstallAsync(repo, ct);
        }

        static async Awaitable DiscoverAsync(CancellationToken ct)
        {
            discovering = true;
            discoveryError = null;
            RaiseChanged();
            try
            {
                await FetchListsAsync(ct);
                var found = await SearchAsync(ct);
                foreach (var (repo, l) in Labels)
                    if (l.label == ModLabel.Featured && !found.Exists(m => SameRepo(m.repo, repo))) found.Add(new DiscoveredMod { repo = repo });
                await DescribeAllAsync(found, ct);
                found.RemoveAll(m => m.title == null);
                found.Sort(CompareDiscovered);
                if (discoveryError == null || found.Count >= Discovered.Count) discovered = found;
                discoveredAt = Time.realtimeSinceStartup;
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                discovering = false;
                RaiseChanged();
            }
        }

        static int CompareDiscovered(DiscoveredMod a, DiscoveredMod b)
        {
            static int Rank(DiscoveredMod m) => LabelOf(m.repo) switch
            {
                ModLabel.Featured => 0,
                ModLabel.Inappropriate => 2,
                ModLabel.Harmful => 3,
                _ => 1,
            };
            var order = Rank(a).CompareTo(Rank(b));
            if (order == 0) order = b.stars.CompareTo(a.stars);
            return order != 0 ? order : string.Compare(a.title, b.title, StringComparison.OrdinalIgnoreCase);
        }

        static async Awaitable<List<DiscoveredMod>> SearchAsync(CancellationToken ct)
        {
            var found = new List<DiscoveredMod>();
            try
            {
                for (var page = 1; page <= MaxSearchPages; page++)
                {
                    var url = $"{ApiBase}/search/repositories?q=topic:{Topic}&sort=stars&per_page={SearchPageSize}&page={page}";
                    var items = ParseSearch(await FetchAsync(url, new RepoCache(), ct, SearchQuota));
                    foreach (var r in items)
                        if (r != null && !r.archived && RepoLink.TryParse(r.full_name, out var repo))
                            found.Add(new DiscoveredMod { repo = repo, description = r.description, stars = r.stargazers_count });
                    if (items.Length < SearchPageSize) break;
                }
            }
            catch (SourceException e)
            {
                discoveryError = e.Message;
            }
            return found;
        }

        static FoundRepository[] ParseSearch(string body)
        {
            try
            {
                var result = JsonUtility.FromJson<SearchResult>(body);
                if (result?.items != null) return result.items;
            }
            catch (ArgumentException)
            {
            }
            throw new SourceException(State.Error, "GitHub sent an unexpected answer.");
        }

        static async Awaitable DescribeAllAsync(List<DiscoveredMod> mods, CancellationToken ct)
        {
            var next = 0;
            var running = 0;
            async Awaitable DescribeNext()
            {
                running++;
                try
                {
                    while (next < mods.Count) await DescribeAsync(mods[next++], ct);
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    running--;
                }
            }
            for (var i = 0; i < ParallelManifests; i++) DescribeNext().LogExceptionsAndForget();
            while (running > 0) await Awaitable.NextFrameAsync(ct);
        }

        /// <summary>Reads the newest release's mod.json from the website, which doesn't count towards the API's hourly limit.</summary>
        static async Awaitable DescribeAsync(DiscoveredMod mod, CancellationToken ct)
        {
            var site = ApiBase == DefaultApi ? GitHubSite : ApiBase;
            using var r = Request($"{site}/{mod.repo}/releases/latest/download/{ManifestFile}", false);
            await SendAsync(r, null, ct);
            if (r.responseCode == 404) return;
            if (r.responseCode != 200)
            {
                discoveryError ??= "GitHub didn't answer for some mods.";
                return;
            }
            var manifest = ModManifest.Parse(r.downloadHandler.text);
            if (manifest == null) return;
            mod.title = string.IsNullOrEmpty(manifest.title) ? mod.repo.Substring(mod.repo.IndexOf('/') + 1) : manifest.title;
            if (!string.IsNullOrEmpty(manifest.description)) mod.description = manifest.description;
        }

        static string ListsBase
        {
            get
            {
                var url = CommandLine.Value(ListsOption);
                if (string.IsNullOrWhiteSpace(url)) url = EditorListsBase?.Invoke();
                return (string.IsNullOrWhiteSpace(url) ? DefaultLists : url.Trim()).TrimEnd('/');
            }
        }

        static string ListPath(string file) => Path.Combine(DataPaths.Root, "Cache", "ModSources", file);

        static async Awaitable FetchListsQuietlyAsync(CancellationToken ct)
        {
            try
            {
                await FetchListsAsync(ct);
                RaiseChanged();
            }
            catch (OperationCanceledException)
            {
            }
        }

        static async Awaitable FetchListsAsync(CancellationToken ct)
        {
            await FetchListAsync(FeaturedFile, ct);
            if (!await FetchListAsync(FlaggedFile, ct) && !File.Exists(ListPath(FlaggedFile)))
                discoveryError = "The list of flagged mods could not be loaded.";
            labels = null;
        }

        /// <summary>Keeps the last copy when the server is unreachable or answers with a web page.</summary>
        static async Awaitable<bool> FetchListAsync(string file, CancellationToken ct)
        {
            using var r = Request($"{ListsBase}/{file}", false);
            await SendAsync(r, null, ct);
            var type = r.GetResponseHeader("Content-Type");
            if (r.responseCode != 200 || type == null || !type.StartsWith("text/plain", StringComparison.OrdinalIgnoreCase))
            {
                Debug.Log($"[ModSources] {r.url} is not available: HTTP {r.responseCode} {type} {r.error}");
                return false;
            }
            try
            {
                SafeFile.WriteAllText(ListPath(file), r.downloadHandler.text);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[ModSources] Cannot save {file}: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// Reads the two lists. A flagged line is "owner/name label reason", and an unknown label counts as harmful.
        /// Without a featured list the built-in mods are featured.
        /// </summary>
        static Dictionary<string, (ModLabel label, string reason)> ParseLabels(string featured, string flagged)
        {
            var result = new Dictionary<string, (ModLabel, string)>(StringComparer.OrdinalIgnoreCase);
            if (featured == null)
            {
                foreach (var b in BuiltIns)
                    if (b.kind == Kind.Mod) result[b.repo] = (ModLabel.Featured, null);
            }
            else
            {
                foreach (var line in featured.Split('\n'))
                    if (RepoLink.TryParse(line, out var repo)) result[repo] = (ModLabel.Featured, null);
            }
            foreach (var line in (flagged ?? "").Split('\n'))
            {
                var parts = line.Trim().Split(' ', 3);
                if (!RepoLink.TryParse(parts[0], out var repo)) continue;
                var label = parts.Length > 1 && parts[1] == "inappropriate" ? ModLabel.Inappropriate : ModLabel.Harmful;
                result[repo] = (label, parts.Length > 2 ? parts[2] : "");
            }
            return result;
        }

        [Serializable]
        sealed class SearchResult
        {
            public FoundRepository[] items;
        }

        [Serializable]
        sealed class FoundRepository
        {
            public string full_name, description;
            public int stargazers_count;
            public bool archived;
        }
    }
}
