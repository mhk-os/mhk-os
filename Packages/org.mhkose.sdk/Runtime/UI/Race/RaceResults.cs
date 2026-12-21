using System.Globalization;
using System.Threading.Tasks;
using MHK.Audio;
using MHK.Core;
using MHK.Ghosts;
using MHK.Online;
using MHK.Race;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Results layer (Results.uxml) with the result table or time-trial lap table, the record plate and the next-step
    /// buttons. Championships have two steps. The race's result table comes first with Next, then the standings page
    /// (<see cref="StandingsTable"/>) takes its place, and its Next race button (Menu and the champion plate after the
    /// last race) goes on. Online set races keep the Standings button beside Back to lobby. Results or Cancel go back to
    /// the table.
    /// </summary>
    public class RaceResults : RaceLayer
    {
        [SerializeField, Range(0f, 1f), Tooltip("Music volume on the final championship standings page.")]
        float finaleMusicVolume = 0.7f;
        MusicPlayer.Resume raceMusic;
        [SerializeField, Tooltip("One result table row (Race/Templates/ResultRow.uxml).")]
        VisualTreeAsset resultRowTemplate;
        [SerializeField, Tooltip("One time-trial lap row (Race/Templates/LapRow.uxml).")]
        VisualTreeAsset lapRowTemplate;
        [SerializeField, Tooltip("The standings page after a cup race or an online set race (row template, texts, timing).")]
        StandingsTable standings = new();

        [Header("Texts")]
        [SerializeField, Tooltip("Info line in championships ({0} = race number, {1} = races in the cup). The cup name is appended.")]
        string raceOfCupFormat = "Race {0} of {1}";
        [SerializeField, FormerlySerializedAs("battleSubtitle"), Tooltip("Info line in battles.")]
        string battleInfo = "Battle";
        [SerializeField, Tooltip("Info line in Last Man Standing.")]
        string lastManStandingInfo = "Last Man Standing";
        [SerializeField, Tooltip("Info line in single races.")]
        string raceInfo = "Single Race";
        [SerializeField, Tooltip("Status of a racer still in the game at the end of a battle or Last Man Standing.")]
        string survivorText = "Survivor";
        [SerializeField, Tooltip("Status of a racer knocked out of a battle or Last Man Standing.")]
        string outText = "Out";
        [SerializeField, Tooltip("Time column of a racer that finished one lap behind the winner (end at the line).")]
        string lapDownText = "+1 lap";
        [SerializeField, Tooltip("Time column of a racer that finished laps behind the winner ({0} = laps).")]
        string lapsDownFormat = "+{0} laps";

        [Header("Time trial texts")]
        [SerializeField, Tooltip("Info line of a time trial ({0} = engine class, with the track variant and laps when not the track's usual race).")]
        string timeTrialInfoFormat = "Time Trial | {0}";
        [SerializeField, Tooltip("Info line of a replay ({0} = player name, {1} = engine class, with the track variant and laps when not the track's usual race).")]
        string replayInfoFormat = "Replay | {0} | {1}";
        [SerializeField, Tooltip("Laps of a time trial that are not the track's, in the info line ({0} = laps).")]
        string timeTrialLapsFormat = "{0} laps";
        [SerializeField, Tooltip("Race again button in time trials.")]
        string retryText = "Retry";
        [SerializeField, Tooltip("Race again button in replays.")]
        string watchAgainText = "Watch again";
        [SerializeField, Tooltip("Lap row caption ({0} = lap number).")]
        string lapFormat = "Lap {0}";
        [SerializeField, Tooltip("Caption of the finish row.")]
        string totalText = "Total";
        [SerializeField, Tooltip("Delta column header against the personal best.")]
        string vsBestText = "vs Your best";
        [SerializeField, Tooltip("Delta column header against another ghost ({0} = its player).")]
        string vsGhostFormat = "vs {0}";
        [SerializeField, Tooltip("Plate of a new personal best without an earlier one.")]
        string newRecordText = "New record!";
        [SerializeField, Tooltip("Plate of a new personal best ({0} = time gained, e.g. -1.24).")]
        string newRecordFormat = "New record!  {0}";
        [SerializeField, Tooltip("Note when the run is the new personal best ({0} = track, {1} = engine class).")]
        string savedBestFormat = "Saved as your best on {0} ({1}).";
        [SerializeField, Tooltip("Note when the run missed the personal best ({0} = the best time, {1} = this run's gap to it).")]
        string savedLastFormat = "Your best stays {0} ({1}). This run is kept as your last run.";
        [SerializeField, Tooltip("Note when the run could not be stored.")]
        string notSavedText = "This run could not be saved.";
        [SerializeField, Tooltip("Note in a replay ({0} = date, {1} = version and commit it was recorded with).")]
        string recordedNoteFormat = "Recorded {0} | build {1}";
        [SerializeField, Tooltip("Appended to the replay note for a ghost recorded with a different version.")]
        string otherVersionNote = " | Other version";
        [SerializeField, Tooltip("Explains why a ghost from another version cannot set records.")]
        string otherVersionTip = "Recorded with another version. It can be raced but never counts as a record.";
        [SerializeField, Tooltip("Note after exporting ({0} = file).")]
        string exportedFormat = "Exported: {0}";
        [SerializeField, Tooltip("Note when exporting failed.")]
        string exportFailedText = "Export failed (see the log).";
        [SerializeField, Tooltip("Upload line while a new record uploads to the leaderboards.")]
        string uploadingText = "Uploading your record...";
        [SerializeField, Tooltip("Upload line once uploaded ({0} = rank on the online leaderboard).")]
        string uploadedFormat = "Uploaded: rank #{0} online.";
        [SerializeField, Tooltip("Upload line once uploaded when the run is not ranked (hidden by a moderator).")]
        string uploadedText = "Uploaded to the online leaderboard.";
        [SerializeField, Tooltip("Upload line when the upload failed ({0} = reason).")]
        string uploadFailedFormat = "Upload failed: {0}";
        [SerializeField, Tooltip("Upload line of a new record while no account is logged in.")]
        string loginHintText = "Log in on the Account screen to post your records online.";
        [SerializeField, Tooltip("Label and tooltip for the button that returns to the track's records.")]
        string leaderboardText = "Leaderboard", leaderboardTip = "This track's records and the online leaderboard";

        [Header("Online texts")]
        [SerializeField, Tooltip("Mode chips of the online results: race and battle.")]
        string onlineRaceText = "Online race", onlineBattleText = "Online battle";
        [SerializeField, Tooltip("Mode chip of an online Last Man Standing race.")]
        string onlineLastManStandingText = "Online Last Man Standing";
        [SerializeField, Tooltip("Race chip of an online race in a set ({0} = race number, {1} = races in the set).")]
        string onlineSetFormat = "Race {0}/{1}";
        [SerializeField, Tooltip("Chip of an online race outside a set (no points).")]
        string soloChipText = "vs AI";
        [SerializeField, Tooltip("Tooltip of the solo chip.")]
        string soloChipTip = "A race outside the set: no points.";
        [SerializeField, Tooltip("Tooltip of the computer icon after an online AI racer's name.")]
        string aiDriverTip = "Computer driver";
        [SerializeField, Tooltip("Button back to the lobby after an online race.")]
        string backToLobbyText = "Back to lobby";
        [SerializeField, Tooltip("Tooltip of the countdown on the lobby button.")]
        string autoReturnTip = "Back to the lobby by itself when the countdown ends.";
        [SerializeField, Tooltip("Info line while the server's result has not come (the player left the race or lost it).")]
        string noResultText = "No result";
        [SerializeField, Tooltip("Outcome badges of the online results: DNF, left, removed by a moderator, desync.")]
        string dnfText = "DNF", leftText = "Left", removedText = "Removed", desyncText = "Desync";
        [SerializeField, Tooltip("Outcome tooltips, in the same order.")]
        string dnfTip = "Did not finish in time.", leftTip = "Left the race.",
            removedTip = "Removed by a moderator.", desyncTip = "This racer's game data differed from the others'.";

        [Header("Timing (seconds)")]
        [SerializeField, Tooltip("Delay before the first result row enters.")]
        float rowsFirstDelay = 0.26f;
        [SerializeField, Tooltip("Delay between two result rows.")]
        float rowsStep = 0.11f;
        [SerializeField, Tooltip("Points gain pop, after its row started entering.")]
        float pointsPopDelay = 0.28f;
        [SerializeField, Tooltip("Buttons, after the last row started entering.")]
        float buttonsDelay = 0.2f;
        [SerializeField, Min(1), Tooltip("Number of rows that enter in sequence. The rest enter with the last one.")]
        int staggeredRows = 10;

        const float GainPopScale = 2f;
        const int GainPopMs = 420;

        protected override bool InsetBySafeArea => true;

        ChampionPreview celebration;
        VisualElement header, staggered, resultsPanel, standingsPage;
        Button standingsButton, nextButton, resultsButton, continueButton;
        Label title;
        VisualElement info, trackInfo, standingsInfo;
        string trackTitle, standingsTitle;
        bool standingsOpen, cupSteps;
        // Bumped on every unbind, so an upload finishing later leaves a closed screen alone.
        int bindVersion;

        // Keep the table readable even if the lobby already moved on. A solo race can go straight back to waiting.
        bool onlineReturnArmed;
        float onlineReturnAfter;
        Label returnCountdown;
        int shownCountdown = -1;
        const float MinOnlineResultsSeconds = 6f;

        protected override void Bind()
        {
            var race = Race;
            var session = race.Session;
            var champ = session.mode == GameMode.Championship;
            var online = race.IsOnline;
            var solo = online && race.Online != null && !race.Online.InSet;
            // Knockout modes (battle, Last Man Standing) show who survived instead of the best lap.
            var knockout = race.Battle != null || race.LastManStanding != null;
            var screen = Q<VisualElement>("results");
            screen.EnableInClassList("online", online);
            screen.EnableInClassList("solo", solo);
            BindHeader(race, session, champ, knockout);
            var rows = Q<VisualElement>("rows");
            var rowCount = FillResultRows(rows, race, champ || (online && !solo), knockout);
            var afterRows = RowDelay(rowCount);
            var laps = BindTimeTrial(race.TimeTrial);
            staggered = laps ?? rows;
            if (laps != null) afterRows = RowDelay(laps.childCount);
            BindStandings(race, session, champ && !online, online && !solo, rowCount);
            if (online) BindOnlineButtons(race, afterRows, rowCount);
            else BindButtons(race, champ, session.HasNextRace, afterRows);
            onlineReturnArmed = online;
            onlineReturnAfter = Time.unscaledTime + MinOnlineResultsSeconds;
            shownCountdown = -1;
        }

        // Entry delay of row <paramref name="index"/> (or, for the row count, of what follows the rows).
        long RowDelay(int index) => UiAnim.Ms(rowsFirstDelay) + UiAnim.Ms(rowsStep) * Mathf.Min(index, staggeredRows);

        void Update()
        {
            celebration?.Tick();
            if (!onlineReturnArmed || Race == null || SceneFlow.Busy) return;
            // A new race loads by itself.
            if (OnlineRace.Current != null && OnlineRace.Current != Race.Online)
            {
                onlineReturnArmed = false;
                return;
            }
            var lobby = OnlineLobby.Current;
            var resultsPhase = lobby != null && lobby.Phase is not (LobbyPhase.Waiting or LobbyPhase.Voting);
            var left = Mathf.Max(onlineReturnAfter - Time.unscaledTime, resultsPhase ? OnlineLobby.PhaseSecondsLeft : 0f);
            ShowCountdown(Mathf.CeilToInt(left));
            if (Time.unscaledTime < onlineReturnAfter || resultsPhase) return;
            onlineReturnArmed = false;
            Race.Continue();
        }

        void ShowCountdown(int seconds)
        {
            if (returnCountdown == null || seconds == shownCountdown) return;
            shownCountdown = seconds;
            returnCountdown.text = seconds.ToString(CultureInfo.InvariantCulture);
            returnCountdown.SetVisible(seconds > 0);
        }

        void BindOnlineButtons(RaceManager race, long afterRows, int rowCount)
        {
            Q<Button>("race-again").SetVisible(false);
            Q<Button>("next-race").SetVisible(false);
            var menu = Q<Button>("menu");
            menu.SetVisible(true);
            var icon = menu.Q<VisualElement>(className: "icon");
            if (icon != null) icon.SetIcon("group");
            var label = menu.Q<Label>(className: "button-label");
            if (label != null) label.text = backToLobbyText;
            menu.tooltip = "";
            returnCountdown.tooltip = autoReturnTip;
            menu.clicked += () => race.Continue();
            continueButton = menu;
            Q<VisualElement>("buttons").SetTransitionDelay(afterRows + UiAnim.Ms(buttonsDelay));
            Root.schedule.Execute(() => menu.Focus());
            if (rowCount == 0) InfoChips.Add(Q<VisualElement>("online-chips"), "cloud_off", noResultText, null, InfoChipState.Bad);
        }

        protected override void AfterBind() => UiAnim.Stagger(staggered, rowsStep, rowsFirstDelay, "from-left", staggeredRows);

        // Championships and online set races have the standings page, shown in place of the result table. After a cup
        // race it is the second step. Next opens it, and its Next race or Menu button goes on. An online set race keeps
        // the Standings button beside Back to lobby, whose countdown runs on both pages. Results and Cancel go back to
        // the table. An online race without the server's rows has no set points to show.
        void BindStandings(RaceManager race, GameSession session, bool cup, bool set, int rowCount)
        {
            resultsPanel = Q<VisualElement>("panel");
            standingsPage = Q<VisualElement>("standings-page");
            standingsButton = Q<Button>("standings");
            nextButton = Q<Button>("to-standings");
            resultsButton = Q<Button>("results-back");
            standingsOpen = false;
            cupSteps = cup;
            var setup = set && race.Online != null ? race.Online.Setup : null;
            set = setup != null && setup.setRace > 0 && rowCount > 0;
            standingsButton.SetVisible(set);
            nextButton.SetVisible(cup);
            resultsButton.SetVisible(false);
            standingsPage.SetVisible(false);
            if (!cup && !set) return;
            var summary = cup ? standings.FillAfterCupRace(standingsPage, session, race.Results, this)
                : standings.FillAfterSetRace(standingsPage, race.Results, setup.setRace, setup.setSize, this);
            standingsTitle = summary.title;
            standingsInfo = new VisualElement();
            InfoChips.Set(standingsInfo, summary.info);
            info.Add(standingsInfo);
            standingsInfo.SetVisible(false);
            OpenButton.clicked += () => ShowStandings(true);
            resultsButton.clicked += () => ShowStandings(false);
            Root.RegisterCallback<NavigationCancelEvent>(OnCancel);
        }

        // The button of the result table that opens the standings.
        Button OpenButton => cupSteps ? nextButton : standingsButton;

        void ShowStandings(bool show)
        {
            if (show == standingsOpen) return;
            standingsOpen = show;
            var winner = show && cupSteps ? standings.Champion : null;
            Q<VisualElement>("column").EnableInClassList("cup-finale", winner != null);
            if (winner != null)
            {
                raceMusic = MusicPlayer.PlayChampionshipFinale(finaleMusicVolume);
                celebration = ChampionPreview.Open(standingsPage, winner);
            }
            else
            {
                if (cupSteps && standings.Champion != null)
                {
                    MusicPlayer.ResumeRace(raceMusic);
                    raceMusic = null;
                }
                CloseCelebration();
            }
            resultsPanel.SetVisible(!show);
            standingsPage.SetVisible(show);
            resultsButton.SetVisible(show);
            OpenButton.SetVisible(!show);
            // After a cup race Next race (or Menu) belongs to the standings. Online, Back to lobby stays on both pages.
            if (cupSteps) continueButton.SetVisible(show);
            title.text = show ? standingsTitle : trackTitle;
            title.tooltip = title.text;
            trackInfo.SetVisible(!show);
            standingsInfo.SetVisible(show);
            info.SetVisible(true);
            UiAnim.AnimateIn(header, 0, "pop");
            if (show)
            {
                UiAnim.AnimateIn(standingsPage, 0, "from-right");
                standings.Show(standingsPage);
            }
            else UiAnim.AnimateIn(resultsPanel, 0, "pop");
            // A button shown just now takes the focus in the next frame, once its style applies.
            var focus = show ? continueButton : OpenButton;
            Root.schedule.Execute(() => focus.Focus());
        }

        void OnCancel(NavigationCancelEvent e)
        {
            if (!standingsOpen) return;
            e.StopPropagation();
            ShowStandings(false);
        }

        void CloseCelebration()
        {
            celebration?.Dispose();
            celebration = null;
        }

        protected override void Unbind()
        {
            CloseCelebration();
            raceMusic = null;
            Root.UnregisterCallback<NavigationCancelEvent>(OnCancel);
            onlineReturnArmed = false;
            header = staggered = resultsPanel = standingsPage = null;
            standingsButton = nextButton = resultsButton = continueButton = null;
            title = null;
            info = trackInfo = standingsInfo = null;
            standingsOpen = cupSteps = false;
            bindVersion++;
        }

        void BindHeader(RaceManager race, GameSession session, bool champ, bool battle)
        {
            header = Q<VisualElement>("header");
            title = Q<Label>("title");
            title.text = trackTitle = race.Track.DisplayName;
            title.tooltip = trackTitle;
            info = Q<VisualElement>("info");
            InfoChips.Clear(info);
            trackInfo = new VisualElement();
            InfoChips.Clear(trackInfo);
            info.Add(trackInfo);
            InfoChips.AddVariant(trackInfo, race.Variant);
            var chips = Q<VisualElement>("online-chips");
            returnCountdown = Q<Label>("return-countdown");
            returnCountdown.SetVisible(false);
            chips.Clear();
            var setup = race.Online != null ? race.Online.Setup : null;
            chips.SetVisible(race.IsOnline);
            info.SetVisible(true);
            if (race.IsOnline) AddOnlineChips(chips, setup, session, battle, race.LastManStanding != null);
            else if (champ) InfoChips.AddCup(trackInfo, session, raceOfCupFormat);
            else InfoChips.Add(trackInfo, null, race.LastManStanding != null ? lastManStandingInfo : battle ? battleInfo : raceInfo);
            Q<VisualElement>("head-best").SetVisible(!battle);
            Q<VisualElement>("head-status").SetVisible(battle);
            Q<VisualElement>("head-points").SetVisible(champ || (race.IsOnline && (setup == null || setup.setRace > 0)));
        }

        void AddOnlineChips(VisualElement chips, RaceSetup setup, GameSession session, bool knockout, bool lastManStanding)
        {
            var mode = lastManStanding ? onlineLastManStandingText : knockout ? onlineBattleText : onlineRaceText;
            InfoChips.Add(chips, lastManStanding ? "person" : knockout ? "swords" : "sports_score", mode, null, InfoChipState.On);
            if (setup != null && setup.setRace > 0)
                InfoChips.Add(chips, "flag", string.Format(onlineSetFormat, setup.setRace, setup.setSize));
            InfoChips.Add(chips, "speed", GameRoot.Instance.Config.GetDifficulty(session.difficulty).label);
            if (setup != null && setup.setRace == 0) InfoChips.Add(chips, "smart_toy", soloChipText, soloChipTip);
        }

        int FillResultRows(VisualElement rows, RaceManager race, bool points, bool battle)
        {
            rows.Clear();
            var index = 0;
            // Gaps are to the winner's time. The table is in finishing order.
            var leaderTime = race.Results.Count > 0 ? race.Results[0].time : 0f;
            VisualElement me = null;
            foreach (var r in race.Results)
            {
                var row = UiTree.Spawn<VisualElement>(resultRowTemplate, rows);
                if (row == null) break;
                FillResultRow(row, r, points, battle, leaderTime, RowDelay(Mathf.Min(index, staggeredRows - 1)) + UiAnim.Ms(pointsPopDelay));
                if (r.isHuman) me ??= row;
                index++;
            }
            if (me != null) Q<ScrollView>("rows-scroll").ScrollToWhenLaidOut(me);
            return index;
        }

        void FillResultRow(VisualElement row, RaceResult r, bool champ, bool battle, float leaderTime, long gainPopMs)
        {
            row.EnableInClassList("me", r.isHuman);
            var outcome = OutcomeBadge(r.outcome, battle);
            // Medals and the winner's burst only for racers who finished (online a leaver can be ranked 2nd of 3).
            var finished = outcome.icon == null;
            StandingsTable.SetRank(row, r.position, finished ? r.position : 0, finished && r.position == 1);
            row.SetText("name", r.name);
            ContentDisplay.SetDriver(row, r.characterId, r.kartId);
            AddPlatform(row, r);
            var timeLabel = row.Q<Label>("time");
            timeLabel.text = r.lapsDown > 0 ? LapsDownText(r.lapsDown) : r.time > 0f || !r.online ? UiText.Clock(r.time) : "-";
            // The gap to the winner under the time, for racers who finished on the winner's lap (not in knockout modes).
            var gap = row.Q<Label>("gap");
            var showGap = !battle && outcome.icon == null && r.lapsDown == 0 && r.position > 1 && leaderTime > 0f && r.time > leaderTime;
            gap.text = showGap ? UiText.SignedSeconds(r.time - leaderTime) : "";
            gap.SetVisible(showGap);
            if (outcome.icon != null)
            {
                // The outcome replaces the time for a racer who did not finish.
                var cell = new VisualElement { pickingMode = PickingMode.Position };
                cell.AddToClassList("hud-res-outcome");
                InfoChips.Add(cell, outcome.icon, outcome.text, outcome.tip, InfoChipState.Bad);
                timeLabel.parent.Insert(timeLabel.parent.IndexOf(timeLabel), cell);
                timeLabel.SetVisible(false);
            }
            var extra = row.Q<Label>("best");
            extra.text = battle ? (r.survived ? survivorText : outText) : outcome.icon == null && r.bestLap > 0 ? UiText.Clock(r.bestLap) : "";
            extra.EnableInClassList("good", battle && r.survived);
            extra.EnableInClassList("bad", battle && !r.survived);
            row.Q<VisualElement>("points").SetVisible(champ);
            if (!champ) return;
            var gain = row.Q<Label>("gain");
            // Online, a racer who gained nothing shows no points.
            gain.text = r.online && r.pointsGained == 0 ? "" : "+" + r.pointsGained.ToString(CultureInfo.InvariantCulture);
            gain.SetVisible(gain.text.Length > 0);
            if (r.pointsGained > 0) gain.schedule.Execute(() => UiAnim.Pop(gain, GainPopScale, GainPopMs)).ExecuteLater(gainPopMs);
        }

        // A racer that finished at the line laps behind the winner (end at the line) shows the laps instead of a time.
        string LapsDownText(int laps) => laps == 1 ? lapDownText : string.Format(CultureInfo.InvariantCulture, lapsDownFormat, laps);

        // Online racers with an unknown device get no icon.
        void AddPlatform(VisualElement row, RaceResult r)
        {
            if (!r.online) return;
            var (icon, tip) = r.ai ? ("smart_toy", aiDriverTip) : OnlineUi.PlatformIcon(r.platform);
            if (icon == null) return;
            var name = row.Q<Label>("name");
            var device = new VisualElement { tooltip = tip };
            device.AddToClassList("icon");
            device.AddToClassList("hud-res-platform");
            device.SetIcon(icon);
            name.parent.Insert(name.parent.IndexOf(name) + 1, device);
        }

        // Outcome badge of an online row (icon, label, tooltip), no icon for a finish.
        (string icon, string text, string tip) OutcomeBadge(Online.RaceOutcome? outcome, bool battle) => outcome switch
        {
            Online.RaceOutcome.Dnf when !battle => ("flag", dnfText, dnfTip),
            Online.RaceOutcome.Left => ("logout", leftText, leftTip),
            Online.RaceOutcome.KickedModerator => ("shield_person", removedText, removedTip),
            Online.RaceOutcome.Desync => ("sync_problem", desyncText, desyncTip),
            _ => (null, null, null),
        };

        void BindButtons(RaceManager race, bool champ, bool hasNext, long afterRows)
        {
            var raceAgain = Q<Button>("race-again");
            var next = Q<Button>("next-race");
            var menu = Q<Button>("menu");
            // After a cup race the table only has Next (to the standings). The standings show Next race, or Menu after
            // the last race.
            continueButton = champ && hasNext ? next : menu;
            // After the last cup race Menu is the standings' way on, so it gets the primary look of Next race.
            menu.EnableInClassList("go", champ && !hasNext);
            raceAgain.SetVisible(!champ);
            next.SetVisible(false);
            menu.SetVisible(!champ);
            raceAgain.clicked += () => race.Restart();
            next.clicked += () => race.Continue();
            menu.clicked += () => race.Continue();
            Q<VisualElement>("buttons").SetTransitionDelay(afterRows + UiAnim.Ms(buttonsDelay));
            var focus = champ ? nextButton : raceAgain;
            Root.schedule.Execute(() => focus.Focus());
        }

        // Returns the lap table (staggered in), or null outside time trials.
        VisualElement BindTimeTrial(TimeTrialRun tt)
        {
            var watch = Q<Button>("watch-replay");
            var export = Q<Button>("export");
            Q<VisualElement>("tt").SetVisible(tt != null);
            watch.SetVisible(false);
            export.SetVisible(false);
            if (tt == null) return null;
            Q<VisualElement>("head").SetVisible(false);
            Q<VisualElement>("rows-scroll").SetVisible(false);
            // The menu reopens this track's records page after a time trial (MenuFlow), so the button says where it goes.
            var menu = Q<Button>("menu");
            menu.Q<VisualElement>(className: "icon")?.SetIcon("leaderboard");
            var label = menu.Q<Label>(className: "button-label");
            if (label != null) label.text = leaderboardText;
            menu.tooltip = leaderboardTip;

            var replay = tt.IsReplay;
            var run = replay ? tt.Spectated != null ? tt.Spectated.Data.header : null : tt.Run != null ? tt.Run.header : null;
            var saved = tt.Saved;
            var entry = replay ? tt.Spectated != null ? tt.Spectated.Entry : null : saved != null ? saved.entry : null;
            var classLabel = GameRoot.Instance.Config.GetDifficulty(Race.Session.difficulty).label;
            BindTimeTrialHeader(replay, run, classLabel);
            // Deltas against the ghost raced (the personal best first), none in replays.
            var reference = !replay && tt.Reference != null ? tt.Reference.Data.header : null;
            BindDeltaHeader(tt, reference);
            var laps = FillLapRows(run, reference);
            BindRecordPlate(replay, saved, run);
            var note = Q<Label>("tt-note");
            InfoChips.Clear(note);
            if (replay && run != null)
            {
                InfoChips.AddFormat(note, recordedNoteFormat, run.Date.ToLocalTime().ToString("g"), run.gameBuild);
                if (entry != null && !entry.IsCurrent) InfoChips.AddFormat(note, otherVersionNote);
            }
            else note.text = NoteText(saved, run, classLabel);
            note.tooltip = replay && entry != null && !entry.IsCurrent ? otherVersionTip : "";
            BindGhostButtons(watch, export, note, entry, replay);
            BindUpload(replay, saved);
            return laps;
        }

        void BindTimeTrialHeader(bool replay, GhostHeader run, string classLabel)
        {
            InfoChips.Clear(trackInfo);
            if (replay && run != null)
            {
                InfoChips.AddFormat(trackInfo, replayInfoFormat, PlayerName(run), run.engineClassLabel);
                InfoChips.AddSetup(trackInfo, Race.Track.Id, run.variant, run.laps, timeTrialLapsFormat);
            }
            else
            {
                InfoChips.AddFormat(trackInfo, timeTrialInfoFormat, classLabel);
                InfoChips.AddSetup(trackInfo, Race.Track.Id, Race.Variant.Key, Race.Laps, timeTrialLapsFormat);
            }
            Q<Label>("race-again-label").text = replay ? watchAgainText : retryText;
        }

        void BindDeltaHeader(TimeTrialRun tt, GhostHeader reference)
        {
            var deltaHead = Q<Label>("tt-head-delta");
            deltaHead.SetVisible(reference != null);
            if (reference == null) return;
            deltaHead.text = tt.Reference.Entry != null && tt.Reference.Entry.kind == GhostKind.Best ? vsBestText : string.Format(vsGhostFormat, PlayerName(reference));
        }

        // Use the uploader's account name because the name inside the downloaded file is not trusted.
        static string PlayerName(GhostHeader h) => OnlineGhostCache.TryGet(h.id, out var online) ? online.username : h.playerName;

        VisualElement FillLapRows(GhostHeader run, GhostHeader reference)
        {
            var laps = Q<VisualElement>("tt-laps");
            laps.Clear();
            if (run == null) return laps;
            var best = run.BestLap;
            var hasReference = reference != null;
            for (var i = 0; i < run.lapTimes.Length; i++)
            {
                var t = run.lapTimes[i];
                var refLap = hasReference && i < reference.lapTimes.Length ? reference.lapTimes[i] : float.NaN;
                LapRow(laps, string.Format(lapFormat, i + 1), t, refLap, hasReference, t == best && run.lapTimes.Length > 1, false);
            }
            LapRow(laps, totalText, run.finishTime, hasReference ? reference.finishTime : float.NaN, hasReference, false, true);
            return laps;
        }

        void BindRecordPlate(bool replay, GhostSaveResult saved, GhostHeader run)
        {
            var newRecord = !replay && saved != null && saved.newRecord;
            Q<VisualElement>("tt-record").SetVisible(newRecord);
            if (!newRecord) return;
            Q<Label>("tt-record-label").text = saved.previousBest > 0f && run != null
                ? string.Format(newRecordFormat, UiText.SignedSeconds(run.finishTime - saved.previousBest))
                : newRecordText;
        }

        // Status of the automatic upload of a new record, followed until it ends.
        void BindUpload(bool replay, GhostSaveResult saved)
        {
            var label = Q<Label>("tt-upload");
            label.text = "";
            var newRecord = !replay && saved != null && saved.newRecord && saved.entry != null;
            if (newRecord && OnlineTimeTrials.TryGetAutoUpload(saved.entry.Id, out var upload))
            {
                label.text = upload.IsCompleted ? UploadText(upload.Result) : uploadingText;
                if (!upload.IsCompleted) _ = ShowUploadWhenDoneAsync(label, upload, bindVersion);
            }
            else if (newRecord && Settings.autoUploadBests && !OnlineService.IsLoggedIn) label.text = loginHintText;
            label.SetVisible(label.text.Length > 0);
        }

        async Task ShowUploadWhenDoneAsync(Label label, Task<OnlineResult<UploadResult>> upload, int version)
        {
            var r = await upload;
            if (version == bindVersion && label.panel != null) label.text = UploadText(r);
        }

        string UploadText(OnlineResult<UploadResult> r)
        {
            if (r.Ok) return r.value.run.rank > 0 ? string.Format(uploadedFormat, r.value.run.rank) : uploadedText;
            return r.result.status == Status.NotLoggedIn ? loginHintText : string.Format(uploadFailedFormat, r.result.message);
        }

        string NoteText(GhostSaveResult saved, GhostHeader run, string classLabel)
        {
            if (saved == null || saved.entry == null) return notSavedText;
            if (saved.newRecord) return string.Format(savedBestFormat, Race.Track.DisplayName, classLabel);
            return string.Format(savedLastFormat, UiText.Clock(saved.previousBest), UiText.SignedSeconds(run.finishTime - saved.previousBest));
        }

        void BindGhostButtons(Button watch, Button export, Label note, GhostEntry entry, bool replay)
        {
            watch.SetVisible(!replay && entry != null);
            export.SetVisible(entry != null);
            watch.clicked += () => SceneFlow.StartSession(TimeTrialRun.ReplaySession(entry));
            export.clicked += () =>
            {
                note.Clear();
                note.text = GhostUi.ExportStatus(entry, exportedFormat, exportFailedText);
            };
        }

        void LapRow(VisualElement parent, string caption, float time, float referenceTime, bool deltaColumn, bool best, bool total)
        {
            var row = UiTree.Spawn<VisualElement>(lapRowTemplate, parent);
            if (row == null) return;
            row.EnableInClassList("best", best);
            row.EnableInClassList("total", total);
            row.SetText("lap-name", caption);
            row.SetText("lap-time", UiText.Clock(time));
            var delta = row.Q<Label>("lap-delta");
            delta.SetVisible(deltaColumn);
            var has = !float.IsNaN(referenceTime);
            delta.text = has ? UiText.SignedSeconds(time - referenceTime) : "";
            delta.EnableInClassList("good", has && time < referenceTime);
            delta.EnableInClassList("bad", has && time > referenceTime);
        }
    }
}
