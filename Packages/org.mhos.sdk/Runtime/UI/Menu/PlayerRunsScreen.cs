using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MHK.Core;
using MHK.Ghosts;
using MHK.Modding;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Page with the time trial runs of one player.</summary>
    public class PlayerRunsScreen : MenuScreen
    {
        [SerializeField, Tooltip("Row of a run (Templates/LeaderRow.uxml).")]
        VisualTreeAsset rowTemplate;
        [SerializeField, Tooltip("Runs per page, from 1 to 100.")]
        int pageSize = 100;

        [Header("Texts")]
        [SerializeField, Tooltip("Text of a row. {0} is the engine class with the track variant and laps when they are not the usual ones, and {1} the upload date.")]
        string rowFormat = "{0} | {1}";
        [SerializeField, Tooltip("Laps of a run that does not use the track's own count. {0} is the number of laps.")]
        string lapsFormat = "{0} laps";
        [SerializeField, Tooltip(".NET date format of the rows.")]
        string dateFormat = "d MMM yyyy";
        [SerializeField, Tooltip("Tooltip of a row, which opens the track's leaderboard.")]
        string openTrackTip = "Open the track's leaderboard";
        [SerializeField, Tooltip("Number of runs on a track, with {0} as the count, and the text for a single run.")]
        string trackRunsFormat = "{0} runs", oneTrackRunText = "1 run";
        [SerializeField, Tooltip("Texts while loading, without runs and while offline.")]
        string stateLoading = "Loading", stateNone = "No runs uploaded yet", stateOffline = "Offline";
        [SerializeField, Tooltip("Page range. {0} is the first run, {1} the last run and {2} the number of runs.")]
        string pageRangeFormat = "Runs {0} to {1} of {2}";
        [SerializeField, Tooltip("Status while a run downloads.")]
        string downloadingText = "Downloading the ghost...";
        [SerializeField, Tooltip("Status when a downloaded ghost cannot be read.")]
        string unreadableDownloadText = "The downloaded ghost could not be read.";

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        long accountId;
        string username = "";
        int request, offset;
        int Size => Mathf.Clamp(pageSize, 1, LeaderboardPage.MaxLimit);
        bool busy;
        VisualElement list, state, stateIcon;
        ScrollView scroll;
        Label stateLabel, status;
        Button retry, prev, next;
        readonly RankTags ranks = new();
        PlayerCardOptions cardOptions;

        void Reset() => showcaseVisible = false;

        /// <summary><paramref name="name"/> is shown until the server answers.</summary>
        public void Open(long id, string name)
        {
            accountId = id;
            username = name ?? "";
            offset = 0;
            Flow.Show(this);
        }

        protected override void Bind()
        {
            list = Q<VisualElement>("pr-list");
            state = Q<VisualElement>("pr-state");
            stateIcon = Q<VisualElement>("pr-state-icon");
            stateLabel = Q<Label>("pr-state-label");
            scroll = Q<ScrollView>("pr-scroll");
            status = Q<Label>("status");
            SetStatus("", true);
            LeaderRows.KeepFocusedRowInView(scroll, list);
            LeaderRows.NoWrap(Root);
            retry = OnClick("pr-retry", () =>
            {
                OnlineService.Connect();
                Load();
            });
            OnClick("refresh", Load);
            prev = OnClick("pr-prev", () => Page(-1));
            next = OnClick("pr-next", () => Page(1));
            cardOptions = new PlayerCardOptions { report = SetStatus, changed = Load };
            ranks.Attach(Root);
            var name = Q<Label>("pr-name");
            name.text = username;
            ranks.Add(Q<Label>("pr-rank"), accountId);
            PlayerCard.Attach(name, accountId, username, cardOptions);
            Load();
        }

        protected override void Unbind()
        {
            base.Unbind();
            ranks.Detach();
            PlayerCard.Close();
            cardOptions = null;
            request++;
            busy = false;
            list = state = stateIcon = null;
            scroll = null;
            stateLabel = status = null;
            retry = prev = next = null;
        }

        void SetStatus(string text, bool good)
        {
            if (status == null) return;
            status.text = text ?? "";
            status.SetVisible(!string.IsNullOrEmpty(text));
        }

        void Load()
        {
            if (list != null) LoadAsync(++request).LogExceptionsAndForget();
        }

        void Page(int direction)
        {
            offset = Mathf.Max(0, offset + direction * Size);
            Load();
        }

        async Awaitable LoadAsync(int id)
        {
            ShowState("sync", stateLoading, false);
            var r = await OnlineProfiles.PlayerRuns(accountId, offset, Size);
            if (id != request || list == null) return;
            if (!r.Ok)
            {
                if (r.result.status == null) ShowState("cloud_off", stateOffline, true, r.result.message);
                else ShowState("error", r.result.message, true);
                return;
            }
            var (total, runs) = r.value;
            if (LeaderRows.NeedsEarlierPage(ref offset, total, Size))
            {
                Load();
                return;
            }
            if (runs.Count > 0 && runs[0].username.Length > 0)
            {
                username = runs[0].username;
                Q<Label>("pr-name").text = username;
            }
            Fill(runs, total);
        }

        void ShowState(string icon, string text, bool showRetry, string tip = "")
        {
            if (state == null) return;
            state.SetVisible(true);
            stateIcon.SetIcon(icon);
            stateLabel.text = text;
            stateLabel.tooltip = tip ?? "";
            retry.SetVisible(showRetry);
            scroll.SetVisible(false);
            ShowPager(false);
        }

        void ShowPager(bool visible)
        {
            Q<Label>("pr-note").SetVisible(visible);
            prev.SetVisible(visible);
            next.SetVisible(visible);
        }

        void Fill(List<RunEntry> runs, int total)
        {
            list.Clear();
            if (runs.Count == 0)
            {
                ShowState("timer", stateNone, false);
                return;
            }
            state.SetVisible(false);
            scroll.SetVisible(true);
            scroll.scrollOffset = Vector2.zero;
            ShowPager(total > runs.Count);
            Q<Label>("pr-note").text = string.Format(Invariant, pageRangeFormat, offset + 1, offset + runs.Count, total);
            prev.SetEnabled(offset > 0);
            next.SetEnabled(offset + runs.Count < total);
            var mod = OnlineService.IsModerator;
            list.EnableInClassList("lb-list-mod", mod);
            var groups = runs.GroupBy(r => r.trackId.ToLowerInvariant()).OrderBy(g => ContentDisplay.TrackName(g.First().trackId));
            Button first = null;
            foreach (var g in groups)
            {
                var sorted = g.OrderBy(r => r.engineClass).ThenBy(r => r.rank > 0 ? 0 : 1).ThenBy(r => r.finishMs).ToList();
                var head = GroupHead(sorted[0].trackId, sorted.Count);
                head.EnableInClassList("first", list.childCount == 0);
                list.Add(head);
                for (var i = 0; i < sorted.Count; i++)
                {
                    var row = SpawnRow(sorted[i], i % 2 == 1);
                    first ??= row?.Q<Button>("lb-main");
                }
            }
            FocusLater(first);
        }

        VisualElement GroupHead(string trackId, int count)
        {
            var head = new VisualElement();
            head.AddToClassList("pr-group");
            var name = new Label(ContentDisplay.TrackName(trackId));
            name.AddToClassList("pr-group-name");
            head.Add(name);
            var game = new Label(ContentDisplay.TrackGame(trackId));
            game.AddToClassList("pr-group-game");
            head.Add(game);
            var runs = new Label(count == 1 ? oneTrackRunText : string.Format(Invariant, trackRunsFormat, count));
            runs.AddToClassList("pr-group-count");
            head.Add(runs);
            return head;
        }

        VisualElement SpawnRow(RunEntry run, bool alt)
        {
            var row = UiTree.Spawn<VisualElement>(rowTemplate, list);
            if (row == null) return null;
            var uploaded = run.uploaded == default ? "-" : run.uploaded.ToLocalTime().ToString(dateFormat, Invariant);
            LeaderRows.Fill(row, run, alt);
            var summary = row.Q<Label>("lb-sub");
            InfoChips.SetFormat(summary, rowFormat, ClassLabel(run.engineClass), uploaded);
            InfoChips.AddSetup(summary, run.trackId, run.variant, run.laps, lapsFormat);
            row.AddToClassList("pr-row");
            row.EnableInClassList("pole", !run.hidden && run.rank == 1);
            row.Q("lb-profile").SetVisible(false);
            row.Q("lb-account").SetVisible(false);
            var main = row.Q<Button>("lb-main");
            main.tooltip = openTrackTip;
            main.clicked += () =>
            {
                Click();
                Flow.Get<TrackRecordsScreen>()?.OpenSearched(run);
            };
            var watch = row.Q<Button>("lb-watch");
            watch.SetEnabled(Content.Get<TrackDefinition>(run.trackId) != null);
            if (!watch.enabledSelf) watch.tooltip = ContentDisplay.MissingTrackText;
            watch.clicked += () => Watch(run);
            var hide = row.Q<Button>("lb-hide");
            hide.clicked += () =>
            {
                Click();
                ModerationPrompts.ToggleHidden(hide, run, SetStatus, Load);
            };
            return row;
        }

        static string ClassLabel(int engineClass)
        {
            var classes = GameRoot.Instance.Config.difficulties;
            return engineClass >= 0 && engineClass < classes.Length ? classes[engineClass].label : engineClass.ToString(Invariant);
        }

        void Watch(RunEntry run)
        {
            if (busy || SceneFlow.Busy || Content.Get<TrackDefinition>(run.trackId) == null) return;
            Click();
            WatchAsync(run).LogExceptionsAndForget();
        }

        async Awaitable WatchAsync(RunEntry run)
        {
            busy = true;
            SetStatus(downloadingText, true);
            var r = await OnlineTimeTrials.Download(run);
            busy = false;
            if (list == null) return;
            if (!r.Ok)
            {
                SetStatus(r.result.message, false);
                return;
            }
            var entry = GhostStores.Current.Find(r.value.ghostId);
            if (entry == null)
            {
                SetStatus(unreadableDownloadText, false);
                return;
            }
            SetStatus("", true);
            if (!SceneFlow.Busy) SceneFlow.StartSession(TimeTrialRun.ReplaySession(entry));
        }
    }
}
