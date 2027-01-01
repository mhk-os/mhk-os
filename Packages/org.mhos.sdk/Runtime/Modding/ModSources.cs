using System;
using System.Collections.Generic;
using System.Threading;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Installs and updates mods and asset packs from the releases of GitHub repositories. A finished install is used
    /// after the next content reload.
    /// </summary>
    public static partial class ModSources
    {
        /// <summary>
        /// What the last check found or what is running now. NeedsNewerGame and NeedsModUpdate mean that no release works with
        /// this game. Paused also covers a download that lost its connection.
        /// </summary>
        public enum State { Unknown, Checking, NotInstalled, UpToDate, UpdateAvailable, Downloading, Installing, NeedsNewerGame, NoRelease, Offline, Error, NeedsModUpdate, Paused }

        /// <summary>What a source publishes. An added source is Unknown until a check finds a release.</summary>
        public enum Kind { Unknown, Mod, AssetPack }

        /// <summary>A GitHub repository and what the last check found. Read it on the main thread.</summary>
        public sealed class Source
        {
            /// <summary>Owner and name, separated by a slash.</summary>
            public string repo;
            public bool builtIn;
            public Kind kind;
            /// <summary>The title is the repository name and the others are null until they are known.</summary>
            public string packId, title, description;
            public State state;
            /// <summary>
            /// Commits of the installed copy and of the release an install would take. An asset pack without a commit uses the
            /// release tag. The error is a one-line reason for the state, null if there is none.
            /// </summary>
            public string installedCommit, latestCommit, error;
            /// <summary>Size of the release's zip and how much of it a running or paused download already has.</summary>
            public long downloadBytes, downloadedBytes;
            /// <summary>Also true for a disabled copy and for one the player installed by hand.</summary>
            public bool installed;
            /// <summary>True if the installed copy came from this source.</summary>
            public bool managed;
            /// <summary>
            /// True if an install finished but the game still runs what it loaded before. The state already describes the new
            /// copy.
            /// </summary>
            public bool pendingReload;

            internal Release latest;
            internal bool newestNeedsNewerGame, newestNeedsModUpdate, busy;
            internal bool installedModProblem;
            internal string installedTag;
            internal CancellationTokenSource pause;

            /// <summary>True for a built-in mod, which the game offers to download at the first start.</summary>
            public bool BaseMod => builtIn && kind == Kind.Mod;
        }

        /// <summary>Command-line option with another GitHub API address, such as a local test server.</summary>
        public const string ApiOption = "-modSourcesApi";
        public const string DefaultApi = "https://api.github.com";

        static readonly (string repo, Kind kind, string packId, string title)[] BuiltIns =
        {
            ("moorhuhn-os/mhk2-mod", Kind.Mod, "mhk2", "Moorhuhn Kart 2"),
            ("moorhuhn-os/mhk3-mod", Kind.Mod, "mhk3", "Moorhuhn Kart 3"),
            ("moorhuhn-os/mhke-mod", Kind.Mod, "mhke", "Moorhuhn Kart Extra"),
            ("moorhuhn-os/mhkt-mod", Kind.Mod, "mhkt", "Moorhuhn Kart Thunder"),
            ("moorhuhn-os/tincan-mod", Kind.Mod, "tincan", "TINcan Race"),
            ("moorhuhn-os/music-asset-pack", Kind.AssetPack, "music", "Music Pack"),
            ("moorhuhn-os/hd-textures-asset-pack", Kind.AssetPack, "hd-textures", "HD Textures"),
        };

        [AutoStaticsCleanup] static List<Source> sources;
        [AutoStaticsCleanup] static bool checking, retried, pendingChanges;
        [AutoStaticsCleanup] static float lastChanged;

        /// <summary>Raised on the main thread when a source, its download progress or the search for mods changes.</summary>
        public static event Action Changed;

        /// <summary>Editor only. Whether play mode checks the sources at start.</summary>
        [NoAutoStaticsCleanup] public static Func<bool> EditorAutomatic { get; set; }

        /// <summary>Editor only. Another GitHub API address, empty for the default.</summary>
        [NoAutoStaticsCleanup] public static Func<string> EditorApiBase { get; set; }

        /// <summary>The built-in sources come first, then the ones the player added.</summary>
        public static IReadOnlyList<Source> All => sources ??= LoadSources();

        /// <summary>True if the sources are checked at game start. The editor has a setting for it.</summary>
        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                return EditorAutomatic != null && EditorAutomatic();
#else
                return true;
#endif
            }
        }

        /// <summary>True while the whole list is checked. The check of a newly added source doesn't count.</summary>
        public static bool Checking => checking;

        /// <summary>Also true while installing. Paused downloads don't count.</summary>
        public static bool AnyDownloading
        {
            get
            {
                foreach (var s in All)
                    if (s.state is State.Downloading or State.Installing) return true;
                return false;
            }
        }

        /// <summary>True if an installed source has an update, even if its download is paused.</summary>
        public static bool HasUpdates(Kind kind)
        {
            foreach (var s in All)
                if (s.kind == kind && s.installed && s.state is State.UpdateAvailable or State.Paused) return true;
            return false;
        }

        /// <summary>True if an install or deletion waits for the next content reload.</summary>
        public static bool PendingChanges => pendingChanges;

        /// <summary>True if a built-in mod in the list isn't installed. Disabled mods count as installed.</summary>
        public static bool BaseGamesMissing
        {
            get
            {
                foreach (var s in All)
                    if (s.BaseMod && FindAvailable(s.packId) == null) return true;
                return false;
            }
        }

        /// <summary>Ignores case. Returns null if the repository isn't in the list.</summary>
        public static Source Find(string repo)
        {
            foreach (var s in All)
                if (string.Equals(s.repo, repo, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        /// <summary>
        /// Adds a repository from a GitHub link or from its owner and name, then checks it. Returns false with an error to
        /// show if that isn't possible.
        /// </summary>
        public static bool TryAdd(string input, out string error)
        {
            if (!RepoLink.TryParse(input, out var repo))
            {
                error = "Paste a GitHub repository link like github.com/owner/name.";
                return false;
            }
            if (Find(repo) != null)
            {
                error = "This repository is already in the list.";
                return false;
            }
            error = null;
            List(repo);
            var root = GameRoot.Instance;
            if (root != null) CheckQuietlyAsync(Find(repo), null, InSession(root.destroyCancellationToken)).LogExceptionsAndForget();
            return true;
        }

        static void List(string repo)
        {
            var builtIn = BuiltInRepo(repo);
            if (builtIn != null) RemoveIgnoreCase(Settings?.removedModSources, builtIn);
            else Settings?.modSources.Add(repo);
            Save();
            sources = LoadSources();
            RaiseChanged();
        }

        /// <summary>Also deletes a paused download. A built-in source stays removed until the player adds it again.</summary>
        public static void Remove(string repo, bool deleteInstalledMod)
        {
            var source = Find(repo);
            if (source == null) return;
            if (source.builtIn)
            {
                if (Settings != null && !ContainsIgnoreCase(Settings.removedModSources, source.repo)) Settings.removedModSources.Add(source.repo);
            }
            else RemoveIgnoreCase(Settings?.modSources, source.repo);
            Save();
            source.pause?.Cancel();
            DeletePartial(source.repo);
            if (deleteInstalledMod) DeleteInstalled(source);
            sources.Remove(source);
            RaiseChanged();
        }

        /// <summary>
        /// Repeats the checks that failed or never ran, at most once per game run. Returns true if it started. The Mods page
        /// calls it when it opens.
        /// </summary>
        public static bool RetryFailedChecks()
        {
            var root = GameRoot.Instance;
            if (retried || checking || !Enabled || root == null) return false;
            var failed = false;
            foreach (var s in All)
                failed |= Failed(s);
            if (!failed) return false;
            retried = true;
            CheckAllQuietlyAsync(true, InSession(root.destroyCancellationToken)).LogExceptionsAndForget();
            return true;
        }

        /// <summary>Checks every source, even if <see cref="Enabled"/> is false. Returns true if it started.</summary>
        public static bool CheckAll()
        {
            var root = GameRoot.Instance;
            if (checking || root == null) return false;
            CheckAllQuietlyAsync(false, InSession(root.destroyCancellationToken)).LogExceptionsAndForget();
            return true;
        }

        static bool Failed(Source s) => !s.busy && s.state is State.Unknown or State.Offline or State.Error;

        static async Awaitable CheckAllQuietlyAsync(bool onlyFailed, CancellationToken ct)
        {
            if (checking) return;
            checking = true;
            RaiseChanged();
            try
            {
                var running = new int[1];
                foreach (var s in All)
                    if (!s.busy && (!onlyFailed || Failed(s))) CheckQuietlyAsync(s, running, ct).LogExceptionsAndForget();
                while (running[0] > 0) await Awaitable.NextFrameAsync(ct);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                checking = false;
                RaiseChanged();
            }
        }

        static async Awaitable CheckQuietlyAsync(Source s, int[] running, CancellationToken ct)
        {
            if (running != null) running[0]++;
            try
            {
                await CheckAsync(s, ct);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                if (running != null) running[0]--;
            }
        }

        /// <summary>
        /// Installs the release the last check chose and continues its paused download if there is one. Returns false if it
        /// failed or was paused. The new copy is used after the next content reload.
        /// </summary>
        public static async Awaitable<bool> InstallAsync(string repo, CancellationToken ct)
        {
            var s = Find(repo);
            if (s == null || s.busy || !Application.isPlaying) return false;
            ct = InSession(ct);
            if (s.latest == null) await CheckAsync(s, ct);
            ct.ThrowIfCancellationRequested();
            if (s.latest == null || s.busy) return false;
            return await InstallLatestAsync(s, ct);
        }

        /// <summary>Stops the download and keeps the bytes it has. Returns true if a download was running.</summary>
        public static bool Pause(string repo)
        {
            var s = Find(repo);
            if (s == null || s.state != State.Downloading || s.pause == null) return false;
            s.pause.Cancel();
            return true;
        }

        /// <summary>Starts an install or continues a paused one in the background. Returns true if it started.</summary>
        public static bool Resume(string repo)
        {
            var s = Find(repo);
            var root = GameRoot.Instance;
            if (s == null || s.busy || root == null || !Application.isPlaying) return false;
            InstallQuietlyAsync(repo, root.destroyCancellationToken).LogExceptionsAndForget();
            return true;
        }

        static async Awaitable InstallQuietlyAsync(string repo, CancellationToken ct)
        {
            try
            {
                await InstallAsync(repo, ct);
            }
            catch (OperationCanceledException)
            {
            }
        }

        [NoAutoStaticsCleanup] static CancellationTokenSource session = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void NewSession()
        {
            session.Cancel();
            session = new CancellationTokenSource();
            Application.quitting -= EndSession;
            Application.quitting += EndSession;
        }

        static void EndSession() => session.Cancel();

        /// <summary>Ends an operation with its play session. Without a domain reload it would go on in the next one.</summary>
        static CancellationToken InSession(CancellationToken ct) => CancellationTokenSource.CreateLinkedTokenSource(ct, session.Token).Token;

        /// <summary>
        /// GameRoot calls it once the mods are loaded. The game's own update check goes first, because the sources can use up
        /// GitHub's hourly request limit.
        /// </summary>
        internal static void Startup(CancellationToken ct)
        {
            PruneDownloads();
            if (!Enabled) return;
            GameUpdate.Check(InSession(ct));
            FetchListsQuietlyAsync(InSession(ct)).LogExceptionsAndForget();
            CheckAllQuietlyAsync(false, InSession(ct)).LogExceptionsAndForget();
        }

        static UserSettings Settings
        {
            get
            {
                var root = GameRoot.Instance;
                return root != null ? root.Settings : null;
            }
        }

        static void Save()
        {
            var root = GameRoot.Instance;
            if (root != null) root.SaveSettings();
        }

        /// <summary>Keeps the objects of sources that are already listed, so the results of their checks aren't lost.</summary>
        static List<Source> LoadSources()
        {
            var list = new List<Source>();
            var settings = Settings;
            foreach (var (repo, kind, packId, title) in BuiltIns)
                if (settings == null || !ContainsIgnoreCase(settings.removedModSources, repo))
                    list.Add(Listed(repo) ?? NewSource(repo, kind, packId, title));
            if (settings != null)
                foreach (var repo in settings.modSources)
                    if (RepoLink.TryParse(repo, out var r) && BuiltInRepo(r) == null && list.Find(s => SameRepo(s.repo, r)) == null)
                        list.Add(Listed(r) ?? NewSource(r, Kind.Unknown, null, null));
            return list;
        }

        static Source Listed(string repo) => sources?.Find(s => SameRepo(s.repo, repo));

        static Source NewSource(string repo, Kind kind, string packId, string title)
        {
            var s = new Source
            {
                repo = repo, builtIn = kind != Kind.Unknown, kind = kind, packId = packId,
                title = title ?? repo.Substring(repo.IndexOf('/') + 1),
            };
            if (packId == null) RememberPackId(s);
            RefreshInstalled(s);
            return s;
        }

        static string BuiltInRepo(string repo)
        {
            foreach (var b in BuiltIns)
                if (SameRepo(b.repo, repo)) return b.repo;
            return null;
        }

        static bool SameRepo(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        static bool ContainsIgnoreCase(List<string> list, string value) => list != null && list.FindIndex(x => SameRepo(x, value)) >= 0;

        static void RemoveIgnoreCase(List<string> list, string value) => list?.RemoveAll(x => SameRepo(x, value));

        static ContentPack FindAvailable(string packId)
        {
            if (string.IsNullOrEmpty(packId)) return null;
            foreach (var p in ModLoader.AvailablePacks)
                if (p != null && string.Equals(p.packId, packId, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        static void RaiseChanged(bool progressOnly = false)
        {
            if (progressOnly && Time.realtimeSinceStartup - lastChanged < ProgressSeconds) return;
            lastChanged = Time.realtimeSinceStartup;
            Changed?.Invoke();
        }
    }
}
