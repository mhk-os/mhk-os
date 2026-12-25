using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Ghosts;
using MHK.Modding;
using MHK.Online;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Page with the records of one track, both the stored ghosts and the online leaderboard. The player picks ghosts here
    /// and races them.
    /// </summary>
    public partial class TrackRecordsScreen : GhostListScreen
    {
        [SerializeField, Tooltip("Chip of the engine classes and sections (Templates/Chip.uxml).")]
        VisualTreeAsset chipTemplate;
        [SerializeField, Tooltip("Row of a stored ghost (Templates/GhostRow.uxml).")]
        VisualTreeAsset ghostRowTemplate;
        [SerializeField, Tooltip("Row of the leaderboard (Templates/LeaderRow.uxml).")]
        VisualTreeAsset leaderRowTemplate;
        [SerializeField, Tooltip("Row of a track option (Templates/SettingRow.uxml).")]
        VisualTreeAsset settingRowTemplate;
        [SerializeField, Tooltip("Page width in panel units below which only one of the two sections shows at a time.")]
        float narrowWidth = 1560f;

        [Header("Texts")]
        [SerializeField, Tooltip("Names of the two sections on narrow screens.")]
        string localTab = "Your ghosts", globalTab = "Leaderboard";
        [SerializeField, Tooltip("Laps values for one lap and for the track's own count. {0} is the number of laps.")]
        string oneLapText = "1 lap", lapsFormat = "{0} laps";
        [SerializeField, Tooltip("Number of picked ghosts. {0} is the current count and {1} the most.")]
        string pickFormat = "{0} / {1}";
        [SerializeField, Tooltip("Tooltip of the number of picked ghosts. {0} is the most.")]
        string pickTipFormat = "Picked ghosts to race (up to {0})";
        [SerializeField, Tooltip("Tooltips of your best race and best lap.")]
        string bestRaceTip = "Your best race", bestLapTip = "Your best lap";
        [SerializeField, Tooltip("Tooltip of the Race button on a battle arena.")]
        string arenaTip = "Time trials run on circuits only.";
        [SerializeField, Tooltip("Status after an import. {0} is the number of ghosts.")]
        string importedCountFormat = "Ghosts imported: {0}";
        [SerializeField, Tooltip("Added when import files could not be read. {0} is the number of files.")]
        string unreadableFormat = "Unreadable files: {0}";
        [SerializeField, Tooltip("Status when a reload found nothing new.")]
        string nothingNewText = "No new ghosts.";
        [SerializeField, Tooltip("Status after exporting. {0} is the file.")]
        string exportedFormat = "Exported: {0}";
        [SerializeField, Tooltip("Status when exporting failed.")]
        string exportFailedText = "Export failed (see the log).";
        [SerializeField, Tooltip("Question before deleting a ghost. {0} is its time.")]
        string confirmDeleteQuestion = "Delete the ghost {0}?";
        [SerializeField, Tooltip("Question before deleting a ghost that is also on the leaderboard. {0} is its time.")]
        string confirmDeleteUploadedQuestion = "Delete the ghost {0} from this device? It stays on the leaderboard.";
        [SerializeField, Tooltip("Confirm button of the delete question.")]
        string deleteText = "Delete";
        [SerializeField, Tooltip("Status after deleting.")]
        string deletedText = "Ghost deleted.";
        [SerializeField, Tooltip("Tooltips of the upload button when logged in, when logged out and while uploading.")]
        string uploadTip = "Upload to the leaderboard", loginToUploadTip = "Log in to upload your ghosts", uploadingTip = "Uploading...";
        [SerializeField, Tooltip("Status when Upload is pressed while logged out.")]
        string loginToUploadText = "Log in to upload your ghosts to the leaderboards.";
        [SerializeField, Tooltip("Rank of an uploaded ghost and its tooltip, with {0} as the rank, and the tooltip of a hidden run.")]
        string uploadedRankFormat = "#{0}", uploadedRankTip = "On the leaderboard: rank {0}",
            uploadedHiddenTip = "Uploaded, but hidden by a moderator.";
        [SerializeField, Tooltip("Status after uploading a personal best with {0} as the rank, a ghost that was already uploaded and a run without a rank.")]
        string uploadedFormat = "Uploaded: rank {0} on the leaderboard.", duplicateText = "This ghost was already uploaded.",
            uploadedUnrankedText = "Uploaded without a rank.";
        [SerializeField, Tooltip("Status while the picked ghosts download. {0} is the number done and {1} the total.")]
        string downloadingFormat = "Downloading ghosts: {0} of {1}";
        [SerializeField, Tooltip("Status when downloads failed. {0} is the number failed, {1} the total and {2} the reason.")]
        string downloadsFailedFormat = "Downloads failed ({0} / {1}): {2}";
        [SerializeField, Tooltip("Status when a downloaded ghost cannot be read.")]
        string unreadableDownloadText = "The downloaded ghost could not be read.";

        string trackId;
        Difficulty engineClass;
        string variantKey = "";
        bool singleLap;
        bool showGlobal, busy;
        VisualElement page, ghostList;
        Label status, pickCount;
        Button race;
        readonly List<(GhostEntry entry, VisualElement row)> localRows = new();
        readonly List<string> pickOrder = new();
        readonly Dictionary<string, RunEntry> pickedRuns = new();
        readonly HashSet<string> uploading = new();

        static int MaxGhosts => Mathf.Max(1, GameRoot.Instance.Config.maxGhosts);
        TrackDefinition Track => Content.Get<TrackDefinition>(trackId);
        int Laps => singleLap ? 1 : Track != null ? Track.defaultLaps : 0;

        /// <summary>
        /// Values left out keep the last choice. A different track, class, variant or lap count picks the personal best
        /// again.
        /// </summary>
        public void Open(string id, Difficulty? engineClass = null, string variant = null, bool? singleLap = null)
        {
            var same = id == trackId;
            var track = Content.Get<TrackDefinition>(id);
            var saved = Settings.RaceFor(GameMode.TimeTrial).ChoiceFor(id);
            var key = variant ?? (same ? variantKey : saved?.variant ?? "");
            if (track != null) key = (TrackVariants.ForMode(track, key, false) ?? TrackVariants.ForMode(track, "", false))?.Key ?? "";
            var oneLap = (singleLap ?? (same ? this.singleLap : saved?.singleLap == true)) && (track == null || track.defaultLaps > 1);
            var cls = engineClass ?? (same ? this.engineClass : BestClass(id, key, oneLap));
            SetSlot(id, cls, key, oneLap);
            tab = BoardTab.Best;
            search = "";
            offset = 0;
            Flow.Show(this);
        }

        internal void SetSlot(string id, Difficulty cls, string key, bool oneLap)
        {
            if (id != trackId || cls != engineClass || key != variantKey || oneLap != singleLap)
            {
                trackId = id;
                engineClass = cls;
                variantKey = key;
                singleLap = oneLap;
                ClearPicks();
                PickOwnBest();
                ResetLeaderboard();
            }
        }

        /// <summary>Keeps a later return to the menu from opening the same page again.</summary>
        [AutoStaticsCleanup] static GameSession returnedFrom;

        /// <summary>
        /// Opens the track's page after a time trial or replay. False when the last session was something else.
        /// </summary>
        public static bool ReturnAfterRace(MenuFlow flow)
        {
            var session = GameRoot.Instance.Session;
            if (session == null || session == returnedFrom || session.mode != GameMode.TimeTrial || string.IsNullOrEmpty(session.CurrentTrackId))
                return false;
            returnedFrom = session;
            var hub = flow.Get<RecordsScreen>();
            var page = flow.Get<TrackRecordsScreen>();
            if (hub == null || page == null) return false;
            hub.FocusTrack(session.CurrentTrackId, session.difficulty);
            flow.Show(hub);
            page.Open(session.CurrentTrackId, session.difficulty, session.CurrentVariantKey, !session.lapsFromTrack && session.laps == 1);
            return true;
        }

        void PickOwnBest()
        {
            var best = Store.Best(trackId, variantKey, Laps, engineClass);
            if (best != null && best.IsCurrent && !pickOrder.Contains(best.Id)) pickOrder.Add(best.Id);
        }

        Difficulty BestClass(string id, string key, bool oneLap)
        {
            var track = Content.Get<TrackDefinition>(id);
            var laps = oneLap ? 1 : track != null ? track.defaultLaps : 0;
            var best = Store.List(id).Where(e => e.kind == GhostKind.Best && e.IsCurrent && GhostCompatibilityRules.Matches(e.header, key, laps))
                .OrderBy(e => e.header.finishTime).FirstOrDefault();
            return ClassOf(best != null ? best.header.engineClass : (int)MenuSelection.TimeTrialClass);
        }

        static Difficulty ClassOf(int engineClass) =>
            (Difficulty)Mathf.Clamp(engineClass, 0, Mathf.Max(0, GameRoot.Instance.Config.difficulties.Length - 1));

        protected override void Bind()
        {
            page = Q<VisualElement>("page");
            ghostList = Q<VisualElement>("ghost-list");
            status = Q<Label>("status");
            pickCount = Q<Label>("pick-count");
            race = OnClick("race", Race, click: false);
            SetStatus("");
            Q<Label>("track-name").text = ContentDisplay.TrackName(trackId);
            Q<Label>("track-game").text = ContentDisplay.TrackGame(trackId);
            var track = Track;
            Q<VisualElement>("track-picture").SetImage(track != null ? track.Picture : null);
            LeaderRows.KeepFocusedRowInView(Q<ScrollView>("ghost-scroll"), ghostList);
            BindClasses();
            BindBoardRows(track);
            BindSections();
            OnClick("pick-clear", () =>
            {
                ClearPicks();
                ShowPicks();
            });
            OnClick("reload", () => ImportNow(true));
            OnClick("open-import", () => GhostUi.Reveal(GhostUi.ImportFolder));
            OnClick("reports", () => Flow.Show<FlaggedRunsScreen>());
            page.RegisterCallback<GeometryChangedEvent>(_ => ApplyLayout());
            LeaderRows.NoWrap(Root);
            LeaderRows.UpFromTopTo(Q<VisualElement>("local-panel"), () => LeaderRows.SelectedChip(Q<VisualElement>("classes")));
            LeaderRows.UpFromTopTo(Q<VisualElement>("global-panel"), () => Q<VisualElement>("version").Q<Button>());
            LeaderRows.DownFromTo(Q<VisualElement>("classes"), () => ghostList.Q<Button>("ghost-main"));
            LeaderRows.DownFromTo(Q<VisualElement>("version"), () => Q<TextField>("lb-search"));
            OnlineTimeTrials.Changed += ShowUploadMarks;
            BindLeaderboard();
            FocusTarget = (VisualElement)FillLocal() ?? race;
            UpdateRace();
            StartAutoImport();
            LoadMyRuns();
        }

        protected override void Unbind()
        {
            base.Unbind();
            StopAutoImport();
            OnlineTimeTrials.Changed -= ShowUploadMarks;
            UnbindLeaderboard();
            GameRoot.Instance.SaveSettings();
            localRows.Clear();
            page = ghostList = null;
            status = pickCount = null;
            race = null;
            busy = false;
        }

        protected override void OnImported(int imported, int failed)
        {
            if (ghostList == null) return;
            InfoChips.Set(status, imported + failed == 0 ? nothingNewText : string.Format(importedCountFormat, imported));
            if (failed > 0) InfoChips.AddFormat(status, unreadableFormat, failed);
            FillLocal();
        }

        void SetStatus(string text)
        {
            if (status == null) return;
            status.Clear();
            status.text = text ?? "";
            status.SetVisible(!string.IsNullOrEmpty(text));
        }

        void BindClasses()
        {
            var labels = GameRoot.Instance.Config.difficulties.Select(d => d.label).ToList();
            ChipGroup.Fill(Q<VisualElement>("classes"), chipTemplate, labels, (int)engineClass, index =>
            {
                Click();
                if ((Difficulty)index == engineClass) return;
                engineClass = (Difficulty)index;
                SlotChanged();
            });
        }

        void BindBoardRows(TrackDefinition track)
        {
            var variants = new TrackVariantRows(Q<VisualElement>("board-filters"), Root, settingRowTemplate, Click,
                Q<VisualElement>("laps"));
            variants.Show(track, variantKey);
            variants.Changed += v =>
            {
                if (v.Key == variantKey) return;
                variantKey = v.Key;
                SlotChanged();
            };
            var lapChoice = track != null && track.defaultLaps > 1;
            SetVisible("laps", lapChoice);
            if (!lapChoice) return;
            BindChoice("laps", () => 2, () => singleLap ? 0 : 1,
                i => i == 0 ? oneLapText : string.Format(lapsFormat, track.defaultLaps), i =>
                {
                    if (singleLap == (i == 0)) return;
                    singleLap = i == 0;
                    SlotChanged();
                });
        }

        void SlotChanged()
        {
            var trial = Settings.RaceFor(GameMode.TimeTrial);
            trial.difficulty = engineClass;
            trial.RememberTrack(trackId, variantKey, singleLap);
            Flow.Get<RecordsScreen>().FocusTrack(trackId, engineClass);
            ClearPicks();
            PickOwnBest();
            SetStatus("");
            ResetLeaderboard();
            RefreshVersions();
            FillLocal();
            LoadBoards();
            UpdatePickCount();
        }

        void BindSections()
        {
            ChipGroup.Fill(Q<VisualElement>("sections"), chipTemplate, new[] { localTab, globalTab }, showGlobal ? 1 : 0, index =>
            {
                Click();
                showGlobal = index == 1;
                ApplyLayout();
            });
        }

        void ApplyLayout()
        {
            if (page == null) return;
            var narrow = page.layout.width > 0f && page.layout.width < narrowWidth;
            page.EnableInClassList("narrow", narrow);
            page.EnableInClassList("show-global", showGlobal);
            page.EnableInClassList("show-local", !showGlobal);
        }

        Button FillLocal()
        {
            if (ghostList == null) return null;
            ghostList.Clear();
            localRows.Clear();
            var entries = LocalEntries().Where(InSelectedVersion).OrderBy(e => e.header.finishTime).ToList();
            ShowLocalChips(entries);
            Button first = null;
            foreach (var entry in entries)
            {
                var row = SpawnLocalRow(entry);
                if (row == null) break;
                first ??= row.Q<Button>("ghost-main");
            }
            ShowEmptyState(entries.Count == 0);
            ShowPicks();
            return first;
        }

        IEnumerable<GhostEntry> LocalEntries() => Store.List(trackId).Where(e => e.header.engineClass == (int)engineClass
            && (Track == null || GhostCompatibilityRules.Matches(e.header, variantKey, Laps)));

        void ShowLocalChips(List<GhostEntry> entries)
        {
            var chips = Q<VisualElement>("local-chips");
            chips.Clear();
            if (entries.Count == 0) return;
            InfoChips.Add(chips, "sports_score", UiText.Clock(entries[0].header.finishTime), bestRaceTip, InfoChipState.On);
            var lap = entries.SelectMany(e => e.header.lapTimes ?? System.Array.Empty<float>()).Where(t => t > 0f).DefaultIfEmpty(0f).Min();
            if (lap > 0f) InfoChips.Add(chips, "timer", UiText.Clock(lap), bestLapTip);
        }

        VisualElement SpawnLocalRow(GhostEntry entry)
        {
            var row = UiTree.Spawn<VisualElement>(ghostRowTemplate, ghostList);
            if (row == null) return null;
            FillGhostRow(row, entry);
            localRows.Add((entry, row));
            var watch = row.Q<Button>("ghost-watch");
            var delete = row.Q<Button>("ghost-delete");
            var loaded = Track != null;
            watch.SetEnabled(loaded);
            if (!loaded) watch.tooltip = ContentDisplay.MissingTrackText;
            row.Q<Button>("ghost-main").clicked += () =>
            {
                Click();
                TogglePick(entry.Id, null);
            };
            watch.clicked += () => Watch(entry);
            row.Q<Button>("ghost-upload").clicked += () => Upload(entry);
            row.Q<Button>("ghost-export").clicked += () =>
            {
                Click();
                SetStatus(GhostUi.ExportStatus(entry, exportedFormat, exportFailedText));
            };
            delete.clicked += () =>
            {
                Click();
                var question = OnlineTimeTrials.TryGetUploaded(entry.Id, out _) ? confirmDeleteUploadedQuestion : confirmDeleteQuestion;
                ConfirmPrompt.Show(delete, string.Format(question, UiText.Clock(entry.header.finishTime)), deleteText, () => Delete(entry));
            };
            ShowUploadMark(entry, row);
            return row;
        }

        void ShowUploadMarks()
        {
            foreach (var (entry, row) in localRows) ShowUploadMark(entry, row);
        }

        void ShowUploadMark(GhostEntry entry, VisualElement row)
        {
            var upload = row.Q<Button>("ghost-upload");
            var uploaded = row.Q<VisualElement>("ghost-uploaded");
            var own = entry.kind is GhostKind.Best or GhostKind.LastRun or GhostKind.Saved;
            RunEntry run = null;
            var isUploaded = own && OnlineTimeTrials.TryGetUploaded(entry.Id, out run);
            upload.SetVisible(own && !isUploaded);
            uploaded.SetVisible(isUploaded);
            if (isUploaded)
            {
                row.SetText("ghost-uploaded-label", run.rank > 0 ? string.Format(uploadedRankFormat, run.rank) : "");
                if (run.hidden)
                {
                    HiddenReasons.Attach(uploaded, run.runId, uploadedHiddenTip, row);
                    return;
                }
                HiddenReasons.Detach(uploaded);
                uploaded.tooltip = run.rank > 0 ? string.Format(uploadedRankTip, run.rank) : uploadedUnrankedText;
                return;
            }
            var running = uploading.Contains(entry.Id) ||
                          (OnlineTimeTrials.TryGetAutoUpload(entry.Id, out var auto) && !auto.IsCompleted);
            upload.SetEnabled(!running);
            upload.tooltip = running ? uploadingTip : OnlineService.IsLoggedIn ? uploadTip : loginToUploadTip;
        }

        void Upload(GhostEntry entry)
        {
            Click();
            if (!OnlineService.IsLoggedIn)
            {
                SetStatus(loginToUploadText);
                Flow.Show<AccountScreen>();
                return;
            }
            if (!uploading.Add(entry.Id)) return;
            ShowUploadMarks();
            UploadAsync(entry).LogExceptionsAndForget();
        }

        async Awaitable UploadAsync(GhostEntry entry)
        {
            var r = await OnlineTimeTrials.Upload(entry);
            uploading.Remove(entry.Id);
            if (!IsBound) return;
            if (r.Ok)
            {
                var u = r.value;
                SetStatus(u.duplicate ? duplicateText : u.run.rank > 0 ? string.Format(uploadedFormat, u.run.rank) : uploadedUnrankedText);
                ReloadBoardsAfterUpload(u.run.boardId);
            }
            else SetStatus(r.result.message);
            ShowUploadMarks();
        }

        void LoadMyRuns()
        {
            if (OnlineService.IsLoggedIn) LoadMyRunsAsync(trackId).LogExceptionsAndForget();
        }

        static async Awaitable LoadMyRunsAsync(string id)
        {
            var r = await OnlineTimeTrials.MyRuns(id);
            if (!r.Ok && r.result.status != Status.NotLoggedIn) Debug.Log($"[Records] My runs of {id}: {r.result.message}");
        }

        void Delete(GhostEntry entry)
        {
            Store.Delete(entry);
            if (!pickedRuns.ContainsKey(entry.Id) && pickOrder.Remove(entry.Id)) UpdatePickCount();
            SetStatus(deletedText);
            FocusLater(FillLocal());
        }

        void Watch(GhostEntry entry)
        {
            if (SceneFlow.Busy || busy || Track == null) return;
            Click();
            SceneFlow.StartSession(TimeTrialRun.ReplaySession(entry));
        }

        void TogglePick(string ghostId, RunEntry run)
        {
            if (string.IsNullOrEmpty(ghostId) || busy) return;
            if (pickOrder.Remove(ghostId)) pickedRuns.Remove(ghostId);
            else
            {
                if (pickOrder.Count >= MaxGhosts)
                {
                    if (Settings.graphics.animateUi) UiAnim.Pop(pickCount, 1.4f, 320);
                    return;
                }
                pickOrder.Add(ghostId);
                if (run != null) pickedRuns[ghostId] = run;
            }
            ShowPicks();
        }

        void ClearPicks()
        {
            pickOrder.Clear();
            pickedRuns.Clear();
        }

        void ShowPicks()
        {
            foreach (var (entry, row) in localRows) row.EnableInClassList("selected", pickOrder.Contains(entry.Id));
            ShowLeaderboardPicks();
            UpdatePickCount();
        }

        void UpdatePickCount()
        {
            if (pickCount == null) return;
            pickCount.text = string.Format(pickFormat, pickOrder.Count, MaxGhosts);
            var full = pickOrder.Count >= MaxGhosts;
            Q<VisualElement>("pick-pill").EnableInClassList("full", full);
            Q<VisualElement>("pick-pill").EnableInClassList("empty", pickOrder.Count == 0);
            Q<VisualElement>("pick-pill").tooltip = string.Format(pickTipFormat, MaxGhosts);
            Q<Button>("pick-clear").SetEnabled(pickOrder.Count > 0);
        }

        void UpdateRace()
        {
            if (race == null) return;
            var track = Track;
            var hostsRaces = track != null && track.HostsRaces;
            race.SetEnabled(hostsRaces && !busy);
            race.tooltip = track == null ? ContentDisplay.MissingTrackText : hostsRaces ? "" : arenaTip;
        }

        void Race()
        {
            var track = Track;
            if (track == null || !track.HostsRaces || SceneFlow.Busy || busy) return;
            Click();
            RaceAsync(track).LogExceptionsAndForget();
        }

        async Awaitable RaceAsync(TrackDefinition track)
        {
            var missing = pickOrder.Where(id => pickedRuns.ContainsKey(id) && !localRows.Exists(l => l.entry.Id == id) && !OnlineTimeTrials.IsCached(pickedRuns[id]))
                .Select(id => pickedRuns[id]).ToList();
            if (missing.Count > 0)
            {
                busy = true;
                UpdateRace();
                var failure = await DownloadAll(missing);
                busy = false;
                if (!IsBound) return;
                UpdateRace();
                if (failure != null)
                {
                    SetStatus(failure);
                    return;
                }
                SetStatus("");
            }
            var best = Store.Best(track.Id, variantKey, Laps, engineClass);
            var selection = Selection;
            selection.SelectMode(GameMode.TimeTrial, Settings, Content);
            selection.track = track;
            selection.variantKey = variantKey;
            selection.timeTrialLaps = singleLap ? 1 : 0;
            selection.difficulty = engineClass;
            selection.trackFixed = true;
            selection.raceOwnBest = best != null && pickOrder.Contains(best.Id);
            selection.ghostIds.AddRange(pickOrder.Where(id => best == null || id != best.Id));
            Flow.Show<CharacterScreen>();
        }

        async Task<string> DownloadAll(List<RunEntry> runs)
        {
            var pending = runs.Select(OnlineTimeTrials.Download).ToList();
            var all = pending.Count;
            var failed = 0;
            string reason = null;
            SetStatus(string.Format(downloadingFormat, 0, all));
            while (pending.Count > 0)
            {
                var done = await Task.WhenAny(pending);
                pending.Remove(done);
                var r = done.Result;
                if (!r.Ok)
                {
                    failed++;
                    reason ??= r.result.message;
                }
                if (IsBound) SetStatus(string.Format(downloadingFormat, all - pending.Count, all));
            }
            return failed == 0 ? null : string.Format(downloadsFailedFormat, failed, all, reason);
        }

        void WatchRun(RunEntry run)
        {
            if (SceneFlow.Busy || busy || run == null) return;
            if (Content.Get<TrackDefinition>(run.trackId) == null)
            {
                SetStatus(ContentDisplay.MissingTrackText);
                return;
            }
            Click();
            WatchRunAsync(run).LogExceptionsAndForget();
        }

        async Awaitable WatchRunAsync(RunEntry run)
        {
            busy = true;
            UpdateRace();
            SetStatus(string.Format(downloadingFormat, 0, 1));
            var r = await OnlineTimeTrials.Download(run);
            busy = false;
            if (!IsBound) return;
            UpdateRace();
            if (!r.Ok)
            {
                SetStatus(r.result.message);
                return;
            }
            var entry = Store.Find(r.value.ghostId);
            if (entry == null)
            {
                SetStatus(unreadableDownloadText);
                return;
            }
            SetStatus("");
            if (!SceneFlow.Busy) SceneFlow.StartSession(TimeTrialRun.ReplaySession(entry));
        }
    }
}
