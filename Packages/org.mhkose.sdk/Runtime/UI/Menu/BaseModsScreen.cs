using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Page to download the built-in mods while some are missing. Continue loads what was downloaded.</summary>
    public partial class BaseModsScreen : MenuScreen
    {
        [SerializeField, Tooltip("Row of a built-in mod (Templates/BaseModRow.uxml).")]
        VisualTreeAsset rowTemplate;
        [SerializeField, Tooltip("Texts for the state and size of the mods.")]
        ModSourceTexts texts = new();
        [SerializeField, Tooltip("State of an installed mod.")]
        string installedText = "Installed";
        [SerializeField, Tooltip("Status before the download. {0} is the number of mods and {1} the total size.")]
        string readyFormat = "{0} mods | {1}";
        [SerializeField, Tooltip("Status before the download while the sizes are unknown. {0} is the number of mods.")]
        string readyNoSizeFormat = "{0} mods";
        [SerializeField, Tooltip("Status during the download. {0} is the number of finished mods, {1} the number of mods and {2} the total percentage.")]
        string progressFormat = "{0} of {1} mods | {2}";
        [SerializeField, Tooltip("Status when GitHub could not be reached.")]
        string offlineLine = "No internet connection.";
        [SerializeField, Tooltip("Status when a download failed for another reason. The mod's tooltip tells why.")]
        string failedLine = "Some mods could not be downloaded.";
        [SerializeField, Tooltip("Status when every built-in mod is installed.")]
        string doneLine = "All mods installed.";
        [SerializeField, Tooltip("Status when the missing mods have no release for this version of the game.")]
        string unavailableLine = "No downloads available yet.";
        [SerializeField, Tooltip("Download button before the first try and after a failed one.")]
        string downloadAllText = "Download All", retryText = "Retry";
        [SerializeField, Tooltip("Button of a row before the download, after a failed one and once installed.")]
        string rowDownloadText = "Download", rowRetryText = "Retry", rowInstalledText = "Installed";
        [SerializeField, Tooltip("Footer button before anything was downloaded and after a download.")]
        string continueWithoutText = "Continue Without", continueText = "Continue";
        [SerializeField, Tooltip("Tooltips of the footer button before anything was downloaded and after a download.")]
        string continueWithoutTip = "Starts with the core game only. The title screen offers the download later.",
            continueTip = "Loads the downloaded mods.";
        [SerializeField, Tooltip("Seconds between the rows' entry animations.")]
        float rowStep = 0.06f;
        [SerializeField, Tooltip("Delay in seconds before the first row enters.")]
        float rowFirst = 0.12f;

        [AutoStaticsCleanup] static bool downloading;
        [AutoStaticsCleanup] static readonly List<string> targets = new();
        [AutoStaticsCleanup] static readonly HashSet<string> finished = new(StringComparer.OrdinalIgnoreCase);
        [AutoStaticsCleanup] static readonly HashSet<string> rowDownloads = new(StringComparer.OrdinalIgnoreCase);
        [AutoStaticsCleanup] static readonly HashSet<string> tried = new(StringComparer.OrdinalIgnoreCase);

        readonly List<(string repo, VisualElement row)> rows = new();
        Button download;

        void Reset() => showcaseVisible = false;

        protected override void Bind()
        {
            var list = Q<VisualElement>("base-list");
            list.Clear();
            foreach (var s in ModSources.All)
            {
                if (!s.BaseMod) continue;
                var row = UiTree.Spawn<VisualElement>(rowTemplate, list);
                if (row == null) break;
                rows.Add((s.repo, row));
                var repo = s.repo;
                row.Q<Button>("base-action").clicked += () =>
                {
                    Click();
                    DownloadOne(repo);
                };
                ModSourceTexts.BindPause(row.Q("base-progress"), repo, Click);
            }
            if (Settings.graphics.animateUi) UiAnim.Stagger(list, rowStep, rowFirst, "from-left");
            list.RegisterCallback<NavigationMoveEvent>(OnRowsNavigate);
            download = OnClick("download", DownloadAll);
            OnClick("skip", Continue);
            FocusTarget = download;
            ModSources.Changed += Refresh;
            Refresh();
        }

        protected override void Unbind()
        {
            base.Unbind();
            ModSources.Changed -= Refresh;
            BackgroundRun.Keep(this, false);
            rows.Clear();
            download = null;
        }

        void OnRowsNavigate(NavigationMoveEvent e)
        {
            var up = e.direction == NavigationMoveEvent.Direction.Up;
            if ((!up && e.direction != NavigationMoveEvent.Direction.Down) || e.target is not Button from) return;
            var index = -1;
            for (var i = 0; i < rows.Count; i++)
                if (rows[i].row.Contains(from)) index = i;
            for (var i = index + (up ? -1 : 1); i >= 0 && i < rows.Count; i += up ? -1 : 1)
            {
                var to = RowButton(rows[i].row, from.name);
                if (to == null) continue;
                to.Focus();
                e.StopPropagation();
                from.focusController?.IgnoreEvent(e);
                return;
            }
            if (!up) return;
            e.StopPropagation();
            from.focusController?.IgnoreEvent(e);
        }

        static Button RowButton(VisualElement row, string name)
        {
            var same = row.Q<Button>(name);
            return same != null && Usable(same) ? same : row.Query<Button>().Where(Usable).First();
        }

        static bool Usable(Button b) =>
            b.enabledInHierarchy && b.resolvedStyle.display != DisplayStyle.None && b.resolvedStyle.visibility == Visibility.Visible;

        static bool Needed(ModSources.Source s) => s.BaseMod && !s.installed && !ModSourceTexts.Busy(s) && Downloadable(s);

        static bool Downloadable(ModSources.Source s) =>
            s.state is not (ModSources.State.NoRelease or ModSources.State.NeedsNewerGame or ModSources.State.NeedsModUpdate);

        void DownloadAll()
        {
            if (downloading) return;
            targets.Clear();
            finished.Clear();
            foreach (var s in ModSources.All)
                if (Needed(s) && !rowDownloads.Contains(s.repo)) targets.Add(s.repo);
            if (targets.Count == 0) return;
            downloading = true;
            foreach (var repo in targets) tried.Add(repo);
            Refresh();
            foreach (var repo in targets) DownloadTarget(repo);
        }

        async void DownloadTarget(string repo)
        {
            await ModInstalls.InstallAsync(repo);
            finished.Add(repo);
            if (finished.Count == targets.Count) downloading = false;
            AfterDownload();
        }

        async void DownloadOne(string repo)
        {
            if (rowDownloads.Contains(repo) || ModSources.Find(repo) is not { } s || s.installed || ModSourceTexts.InProgress(s)) return;
            rowDownloads.Add(repo);
            tried.Add(repo);
            Refresh();
            await ModInstalls.InstallAsync(repo);
            rowDownloads.Remove(repo);
            AfterDownload();
        }

        void AfterDownload()
        {
            if (this != null && IsBound) Refresh();
        }

        static bool MissingDownloadable()
        {
            foreach (var s in ModSources.All)
                if (s.BaseMod && !s.installed && Downloadable(s)) return true;
            return false;
        }

        static bool Failed(bool offlineOnly)
        {
            foreach (var s in ModSources.All)
                if (s.BaseMod && FailedDownload(s) && (!offlineOnly || s.state == ModSources.State.Offline)) return true;
            return false;
        }

        static bool FailedDownload(ModSources.Source s) =>
            !s.installed && tried.Contains(s.repo) && s.state is ModSources.State.Offline or ModSources.State.Error;

        void Continue()
        {
            Settings.baseModsSkipped = MissingDownloadable();
            if (ModSources.PendingChanges) ModInstalls.ReloadContent();
            else
            {
                GameRoot.Instance.SaveSettings();
                Flow.ShowTitle();
            }
        }

        void Refresh()
        {
            BackgroundRun.Keep(this, download != null && ModSources.AnyDownloading);
            if (download == null) return;
            int needed = 0, unavailable = 0;
            long bytes = 0;
            foreach (var (repo, row) in rows)
            {
                var s = ModSources.Find(repo);
                if (s == null) continue;
                ShowRow(row, s);
                if (s.installed) continue;
                if (!Downloadable(s)) unavailable++;
                else
                {
                    needed++;
                    bytes += Math.Max(0, s.downloadBytes);
                }
            }
            ShowTotal(needed, unavailable, bytes);
            var canDownload = !downloading && needed > 0;
            if (!canDownload && download.focusController?.focusedElement == download) FocusLater(Q<Button>("skip"));
            download.SetEnabled(canDownload);
            var retry = Failed(false) && !downloading;
            download.SetText("download-label", retry ? retryText : downloadAllText);
            download.Q("download-icon")?.SetIcon(retry ? "replay" : "download");
            var skip = Q<Button>("skip");
            var loads = ModSources.PendingChanges;
            skip.SetText("skip-label", loads ? continueText : continueWithoutText);
            skip.tooltip = loads ? continueTip : continueWithoutTip;
        }

        void ShowRow(VisualElement row, ModSources.Source s)
        {
            row.SetText("base-title", string.IsNullOrEmpty(s.title) ? s.repo : s.title);
            var present = s.installed && !ModSourceTexts.InProgress(s);
            var state = row.Q("base-state");
            texts.ShowState(state, s);
            if (present)
            {
                InfoChips.Set(state.Q<Label>(), installedText);
                state.Q(className: "icon")?.SetIcon("cloud_done");
                state.SetExclusiveClass(Array.IndexOf(Tones, "src-good"), Tones);
                state.tooltip = null;
            }
            texts.ShowProgress(row.Q("base-progress"), s);
            if (!s.installed && rowDownloads.Contains(s.repo)) row.Q("base-progress").SetVisible(true);
            row.SetText("base-size", present ? "" : texts.Size(s.downloadBytes) ?? "");
            ShowRowAction(row.Q<Button>("base-action"), s, present);
        }

        void ShowRowAction(Button action, ModSources.Source s, bool present)
        {
            var busy = !present && (ModSourceTexts.InProgress(s) || rowDownloads.Contains(s.repo));
            var retry = !busy && FailedDownload(s);
            string text = rowDownloadText, icon = "download";
            if (present) (text, icon) = (rowInstalledText, "check");
            else if (retry) (text, icon) = (rowRetryText, "replay");
            action.SetText("base-action-label", text);
            action.Q("base-action-icon")?.SetIcon(icon);
            var enabled = !present && !busy && Downloadable(s);
            action.tooltip = enabled || present ? null : texts.StateTip(s);
            action.style.visibility = busy ? Visibility.Hidden : Visibility.Visible;
            if ((!enabled || busy) && action.focusController?.focusedElement == action) FocusLater(FocusAfter(action, busy));
            action.SetEnabled(enabled);
        }

        VisualElement FocusAfter(Button action, bool busy)
        {
            var pause = busy ? action.parent?.Q<Button>(className: "src-pause") : null;
            if (pause != null) return pause;
            return download.enabledSelf ? download : Q<Button>("skip");
        }

        void ShowTotal(int needed, int unavailable, long bytes)
        {
            var total = Q<VisualElement>("base-total");
            var bar = Q<VisualElement>("base-total-bar");
            bar.SetVisible(downloading);
            string text, icon, tone;
            string[] parts = null;
            if (downloading)
            {
                var progress = OverallProgress();
                parts = InfoChips.FormatParts(progressFormat, finished.Count, targets.Count, UiText.Percent(Mathf.Round(progress * 100f)));
                (text, icon, tone) = ("", "download", "src-accent");
                bar.Q(className: "src-bar-fill").style.width = Length.Percent(progress * 100f);
            }
            else if (Failed(true)) (text, icon, tone) = (offlineLine, "cloud_off", "src-bad");
            else if (Failed(false)) (text, icon, tone) = (failedLine, "error", "src-bad");
            else if (needed == 0 && unavailable > 0) (text, icon, tone) = (unavailableLine, "warning", "src-muted");
            else if (needed == 0) (text, icon, tone) = (doneLine, "cloud_done", "src-good");
            else
            {
                var size = texts.Size(bytes);
                parts = size != null ? InfoChips.FormatParts(readyFormat, needed, size) : InfoChips.FormatParts(readyNoSizeFormat, needed);
                (text, icon, tone) = ("", "cloud_download", "src-muted");
            }
            InfoChips.Set(total.Q<Label>("base-total-label"), parts ?? new[] { text });
            total.Q(className: "icon")?.SetIcon(icon);
            total.SetExclusiveClass(Array.IndexOf(Tones, tone), Tones);
        }

        static readonly string[] Tones = { "src-muted", "src-good", "src-accent", "src-bad" };

        static float OverallProgress()
        {
            double known = 0;
            var sized = 0;
            foreach (var repo in targets)
                if (ModSources.Find(repo) is { downloadBytes: > 0 } k)
                {
                    known += k.downloadBytes;
                    sized++;
                }
            var fallback = sized > 0 ? known / sized : 1.0;
            double done = 0, all = 0;
            foreach (var repo in targets)
            {
                var s = ModSources.Find(repo);
                var ended = finished.Contains(repo);
                if (s == null || (ended && !s.installed)) continue;
                var weight = s.downloadBytes > 0 ? s.downloadBytes : fallback;
                all += weight;
                done += weight * (ended || s.state == ModSources.State.Installing ? 1f : ModSourceTexts.Progress(s));
            }
            return all > 0 ? (float)(done / all) : 0f;
        }
    }
}
