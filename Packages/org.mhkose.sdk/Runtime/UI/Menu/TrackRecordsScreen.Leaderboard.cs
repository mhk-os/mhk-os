using System;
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
    /// <summary>
    /// The Version dropdown and the leaderboard of the track records page. Versions come from the track's boards of the
    /// shown class, variant and laps and from the stored ghosts: one entry per rules and track version, Current (this
    /// game's rules version and the variant's <see cref="TrackVariant.ContentVersion"/>) first. The chosen one filters both
    /// lists. The leaderboard shows each player's best matching time or all runs in pages of
    /// <see cref="pageSize"/> rows with the player's best pinned. Players can watch or pick ghosts and open
    /// player cards. Moderators also see hidden runs and moderation actions. Browsing needs no login.
    /// </summary>
    public partial class TrackRecordsScreen
    {
        [Header("Leaderboard")]
        [SerializeField, Tooltip("Rows per leaderboard page (1-100).")]
        int pageSize = 25;
        [SerializeField, Tooltip("Current and older version labels ({0} = rules and track version, e.g. 1.3).")]
        string currentVersionLabel = "Current version", olderVersionLabel = "Version {0}";
        [SerializeField, Tooltip("Version entry tooltip parts: one player, players ({0}), ghosts stored on this device only.")]
        string onePlayerText = "1 player", playersFormat = "{0} players", localOnlyText = "Only on this device";
        [SerializeField, Tooltip("Tooltips of the board chips: players, last upload.")]
        string playersTip = "Players on this board", lastUploadTip = "Last upload";
        [SerializeField, Tooltip("Region filter: everywhere, the player's continent ({0}), the player's country ({0}).")]
        string worldText = "World", myContinentFormat = "My continent: {0}", myCountryFormat = "My country: {0}";
        [SerializeField, Tooltip("Kart and driver filters without a choice.")]
        string anyKartText = "Any kart", anyDriverText = "Any driver";
        [SerializeField, Tooltip("Placeholder of the player search.")]
        string searchHint = "Player";
        [SerializeField, Tooltip("Leaderboard states: loading, no runs, no rows matching the filters, offline (the reason is the tooltip).")]
        string stateLoading = "Loading", stateNoRuns = "No runs yet", stateNoMatch = "No matches", stateOffline = "Offline";
        [SerializeField, Tooltip("Pager text ({0} = first row, {1} = last row, {2} = all rows).")]
        string pageRangeFormat = "{0}-{1} / {2}";
        [SerializeField, Tooltip("Leaderboard tabs. Only moderators see Hidden.")]
        string bestTab = "Personal bests", allTab = "All runs", hiddenTab = "Hidden";
        [SerializeField, Tooltip("Hidden tab state without hidden runs on the board.")]
        string stateNoHidden = "No hidden runs";
        [SerializeField, Tooltip("Second line of a leaderboard row: when the run was submitted ({0} = date), the date format.")]
        string submittedFormat = "Submitted {0}", submittedDateFormat = "d MMM yyyy";

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly (string code, string name)[] Continents =
        {
            ("AF", "Africa"), ("AN", "Antarctica"), ("AS", "Asia"), ("EU", "Europe"), ("NA", "North America"), ("OC", "Oceania"), ("SA", "South America"),
        };

        /// <summary>One entry of the Version dropdown: a rules and track version (one board of the shown class, variant and laps).</summary>
        sealed class VersionEntry
        {
            public int rulesVersion, trackVersion;
            /// <summary>The leaderboard, null when nobody uploaded.</summary>
            public BoardInfo board;
            public DateTime last;

            public bool Matches(int rules, int track) => rulesVersion == rules && trackVersion == track;
        }

        // Kept while the page is left for a race and back; reset per track and class.
        List<BoardInfo> boards;
        VersionEntry version;
        bool versionPicked;
        int offset;
        // Filters, kept for the whole visit.
        string search = "", scopeContinent = "", scopeCountry = "", kartFilter = "", characterFilter = "";
        int request;
        enum BoardTab { Best, All, Hidden }
        BoardTab tab;
        bool shownLoggedIn, shownModerator, shownOnline, offlineShown;
        readonly RankTags ranks = new();
        PlayerCardOptions cardOptions;

        VisualElement lbList, lbMine, lbState, lbPager, lbStateIcon, boardChips;
        ScrollView lbScroll;
        Label lbStateLabel, lbRange;
        Button lbRetry, lbPrev, lbNext;
        TextField lbSearch;
        SettingChoice versionChoice, scopeChoice, kartChoice, characterChoice;
        IVisualElementScheduledItem searchApply;
        readonly List<VersionEntry> versions = new();
        readonly List<(RunEntry run, VisualElement row)> globalRows = new();
        readonly List<(string label, string continent, string country)> scopes = new();
        readonly List<KartDefinition> karts = new();
        readonly List<CharacterDefinition> characters = new();
        readonly List<string> kartNames = new(), characterNames = new();

        long BoardId => version?.board?.boardId ?? 0;

        /// <summary>Opens the player's runs on the selected run's board, including archived versions.</summary>
        public void OpenSearched(RunEntry run)
        {
            SetSlot(run.trackId, ClassOf(run.engineClass), run.variant, run.laps == 1);
            version = new VersionEntry { rulesVersion = run.rulesVersion, trackVersion = run.trackVersion };
            versionPicked = true;
            search = run.username;
            scopeContinent = scopeCountry = kartFilter = characterFilter = "";
            tab = BoardTab.All;
            showGlobal = true;
            offset = 0;
            Flow.Show(this);
        }

        void BindLeaderboard()
        {
            lbList = Q<VisualElement>("lb-list");
            lbMine = Q<VisualElement>("lb-mine");
            lbState = Q<VisualElement>("lb-state");
            lbPager = Q<VisualElement>("lb-pager");
            lbScroll = Q<ScrollView>("lb-scroll");
            lbStateLabel = Q<Label>("lb-state-label");
            lbStateIcon = Q<VisualElement>("lb-state-icon");
            lbRange = Q<Label>("lb-range");
            boardChips = Q<VisualElement>("board-chips");
            LeaderRows.KeepFocusedRowInView(lbScroll, lbList);
            lbRetry = OnClick("lb-retry", () =>
            {
                OnlineService.Connect();
                Reload();
            });
            lbPrev = OnClick("lb-prev", () => Page(-1));
            lbNext = OnClick("lb-next", () => Page(1));
            versionChoice = BindChoice("version", () => Mathf.Max(1, versions.Count), () => Mathf.Max(0, versions.IndexOf(version)), VersionText, i =>
            {
                if (i >= versions.Count) return;
                version = versions[i];
                versionPicked = true;
                offset = 0;
                FillLocal();
                LoadPage();
            }, VersionTip);
            versionChoice.AlwaysList = true;
            versionChoice.Metadata = VersionParts;
            BindFilters();
            shownLoggedIn = OnlineService.IsLoggedIn;
            shownModerator = OnlineService.IsModerator;
            shownOnline = OnlineService.State >= OnlineState.Connected;
            SetVisible("reports", shownModerator);
            cardOptions = new PlayerCardOptions { runsFlow = Flow, report = Report, changed = LoadPage };
            ranks.Attach(Root);
            BindTabs();
            OnlineService.Changed += OnOnlineChanged;
            RefreshVersions();
            Reload();
        }

        void BindTabs()
        {
            if (!shownModerator && tab == BoardTab.Hidden)
            {
                tab = BoardTab.Best;
                offset = 0;
            }
            var tabs = Q<VisualElement>("lb-tabs");
            tabs.SetVisible(true);
            var labels = shownModerator ? new[] { bestTab, allTab, hiddenTab } : new[] { bestTab, allTab };
            ChipGroup.Fill(tabs, chipTemplate, labels, (int)tab, index =>
            {
                Click();
                if (tab == (BoardTab)index) return;
                tab = (BoardTab)index;
                FilterChanged();
            });
            Q<VisualElement>("lb-filters").SetVisible(tab != BoardTab.Hidden);
        }

        void UnbindLeaderboard()
        {
            OnlineService.Changed -= OnOnlineChanged;
            ranks.Detach();
            PlayerCard.Close();
            cardOptions = null;
            searchApply?.Pause();
            searchApply = null;
            request++;
            globalRows.Clear();
            lbList = lbMine = lbState = lbPager = lbStateIcon = boardChips = null;
            lbScroll = null;
            lbStateLabel = lbRange = null;
            lbRetry = lbPrev = lbNext = null;
            lbSearch = null;
            versionChoice = scopeChoice = kartChoice = characterChoice = null;
        }

        void ResetLeaderboard()
        {
            boards = null;
            version = null;
            versionPicked = false;
            offset = 0;
            request++;
        }

        // ---- Versions ----

        // Rebuilds the entries from the boards of the shown laps (when loaded) and the stored ghosts; keeps the chosen
        // entry, else picks Current.
        void RefreshVersions()
        {
            var kept = version;
            versions.Clear();
            var laps = Laps;
            if (boards == null && versionPicked) Entry(kept.rulesVersion, kept.trackVersion);
            if (boards != null)
                foreach (var b in boards)
                {
                    if (b.variant != variantKey || (laps > 0 && b.laps != laps)) continue;
                    var v = Entry(b.rulesVersion, b.trackVersion);
                    v.board = b;
                    if (b.lastUpload > v.last) v.last = b.lastUpload;
                }
            foreach (var e in LocalEntries())
            {
                var v = Entry(e.header.rulesVersion, e.header.trackVersion);
                if (e.header.Date > v.last) v.last = e.header.Date;
            }
            var current = CurrentTrackVersion;
            if (!versions.Exists(v => IsCurrent(v)))
                versions.Add(new VersionEntry { rulesVersion = RulesVersion.Current, trackVersion = current });
            versions.Sort((a, b) =>
            {
                if (IsCurrent(a) != IsCurrent(b)) return IsCurrent(a) ? -1 : 1;
                return a.rulesVersion != b.rulesVersion ? b.rulesVersion.CompareTo(a.rulesVersion) : b.trackVersion.CompareTo(a.trackVersion);
            });
            version = versionPicked && kept != null ? versions.Find(v => v.Matches(kept.rulesVersion, kept.trackVersion)) : null;
            if (version == null)
            {
                version = versions[0];
                versionPicked = false;
            }
            versionChoice?.Refresh();
            ShowBoardChips();
        }

        // Content version of the shown variant, 0 while the track is not installed.
        int CurrentTrackVersion => Track is { } t && TrackVariants.Resolve(t, variantKey) is { } v ? v.ContentVersion : 0;

        bool IsCurrent(VersionEntry v) => v.rulesVersion == RulesVersion.Current && v.trackVersion == CurrentTrackVersion;

        VersionEntry Entry(int rulesVersion, int trackVersion)
        {
            var v = versions.Find(x => x.Matches(rulesVersion, trackVersion));
            if (v != null) return v;
            v = new VersionEntry { rulesVersion = rulesVersion, trackVersion = trackVersion };
            versions.Add(v);
            return v;
        }

        string VersionText(int i) => string.Join(" ", VersionParts(i));

        string[] VersionParts(int i)
        {
            if (i >= versions.Count || IsCurrent(versions[i])) return InfoChips.FormatParts(currentVersionLabel);
            var v = versions[i];
            var parts = new List<string>(InfoChips.FormatParts(olderVersionLabel, $"{v.rulesVersion}.{v.trackVersion}"));
            if (v.last != default) parts.Add(v.last.ToLocalTime().ToString("MMM yyyy", Invariant));
            return parts.ToArray();
        }

        // Players (or that only this device has ghosts of it) and the last activity, as the entry's tooltip.
        string VersionTip(int i)
        {
            if (i >= versions.Count) return "";
            var v = versions[i];
            var parts = new List<string>();
            if (v.board != null) parts.Add(v.board.players == 1 ? onePlayerText : string.Format(Invariant, playersFormat, v.board.players));
            else if (v.last != default) parts.Add(localOnlyText);
            if (v.last != default) parts.Add(v.last.ToLocalTime().ToString("d MMM yyyy", Invariant));
            return string.Join("\n", parts);
        }

        // A stored ghost shows when it belongs to the chosen version.
        bool InSelectedVersion(GhostEntry e) => version == null || version.Matches(e.header.rulesVersion, e.header.trackVersion);

        void ShowBoardChips()
        {
            if (boardChips == null) return;
            boardChips.Clear();
            var b = version?.board;
            if (b == null) return;
            InfoChips.Add(boardChips, "group", b.players.ToString(Invariant), playersTip);
            if (b.lastUpload != default)
                InfoChips.Add(boardChips, "history", b.lastUpload.ToLocalTime().ToString("d MMM", Invariant), lastUploadTip);
        }

        // ---- Filters ----

        void BindFilters()
        {
            BuildScopes();
            scopeChoice = BindChoice("lb-scope", () => scopes.Count, ScopeIndex, i => scopes[i].label, i =>
            {
                scopeContinent = scopes[i].continent;
                scopeCountry = scopes[i].country;
                FilterChanged();
            });
            FillChoices(Content.All<KartDefinition>(), karts, kartNames);
            kartChoice = BindChoice("lb-kart", () => karts.Count + 1, () => karts.FindIndex(k => k.Id == kartFilter) + 1,
                i => i == 0 ? anyKartText : kartNames[i - 1], i =>
                {
                    kartFilter = i == 0 ? "" : karts[i - 1].Id;
                    FilterChanged();
                });
            FillChoices(Content.All<CharacterDefinition>(), characters, characterNames);
            characterChoice = BindChoice("lb-character", () => characters.Count + 1, () => characters.FindIndex(c => c.Id == characterFilter) + 1,
                i => i == 0 ? anyDriverText : characterNames[i - 1], i =>
                {
                    characterFilter = i == 0 ? "" : characters[i - 1].Id;
                    FilterChanged();
                });
            scopeChoice.AlwaysList = kartChoice.AlwaysList = characterChoice.AlwaysList = true;
            // Down from the filters goes to the first row (spatial navigation prefers the footer below the wide rows).
            Q<VisualElement>("lb-filters").RegisterCallback<NavigationMoveEvent>(DownToRows);
            lbSearch = Q<TextField>("lb-search");
            lbSearch.SetValueWithoutNotify(search);
            lbSearch.textEdition.placeholder = searchHint;
            searchApply = Root.schedule.Execute(ApplySearch);
            searchApply.Pause();
            lbSearch.RegisterValueChangedCallback(_ => searchApply?.ExecuteLater(400));
            lbSearch.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                e.StopPropagation();
                searchApply?.Pause();
                ApplySearch();
            }, TrickleDown.TrickleDown);
        }

        void DownToRows(NavigationMoveEvent e)
        {
            if (e.direction != NavigationMoveEvent.Direction.Down || e.target is not VisualElement from) return;
            var first = lbMine.resolvedStyle.display != DisplayStyle.None ? lbMine.Q<Button>("lb-main") : null;
            if (first == null && lbScroll.resolvedStyle.display != DisplayStyle.None) first = lbList.Q<Button>("lb-main");
            if (first == null) return;
            first.Focus();
            e.StopPropagation();
            from.focusController?.IgnoreEvent(e);
        }

        // Karts and drivers by name; packs reuse names (every game has a "Red Kart"), so those get their game added.
        static void FillChoices<T>(IEnumerable<T> all, List<T> items, List<string> names) where T : ContentDefinition
        {
            items.Clear();
            items.AddRange(all.OrderBy(d => d.DisplayName).ThenBy(d => UiText.GameName(d.SourceGame)));
            names.Clear();
            var counts = items.GroupBy(d => d.DisplayName).ToDictionary(g => g.Key, g => g.Count());
            foreach (var d in items)
                names.Add(counts[d.DisplayName] > 1 ? $"{d.DisplayName} ({UiText.GameName(d.SourceGame)})" : d.DisplayName);
        }

        // World, the player's continent and country (account, else the IP's), then every continent and country.
        void BuildScopes()
        {
            scopes.Clear();
            scopes.Add((worldText, "", ""));
            var mine = OnlineService.Account?.country;
            if (string.IsNullOrEmpty(mine)) mine = OnlineService.IpCountry;
            var continent = Countries.Continent(mine);
            if (continent.Length > 0) scopes.Add((string.Format(myContinentFormat, ContinentName(continent)), continent, ""));
            if (Countries.IsKnown(mine)) scopes.Add((string.Format(myCountryFormat, Countries.Name(mine)), "", mine.ToUpperInvariant()));
            foreach (var (code, name) in Continents) scopes.Add((name, code, ""));
            foreach (var (code, name) in Countries.All) scopes.Add((name, "", code));
        }

        static string ContinentName(string code)
        {
            foreach (var (c, name) in Continents)
                if (c == code) return name;
            return code;
        }

        int ScopeIndex()
        {
            var i = scopes.FindIndex(s => s.continent == scopeContinent && string.Equals(s.country, scopeCountry, StringComparison.OrdinalIgnoreCase));
            return Mathf.Max(0, i);
        }

        void ApplySearch()
        {
            if (lbSearch == null) return;
            var text = lbSearch.value.Trim();
            if (text == search) return;
            search = text;
            FilterChanged();
        }

        void FilterChanged()
        {
            offset = 0;
            Q<VisualElement>("lb-filters").SetVisible(tab != BoardTab.Hidden);
            LoadPage();
        }

        LeaderboardFilter Filter() => new()
        {
            username = search,
            continent = scopeContinent,
            country = scopeCountry,
            kartId = kartFilter,
            characterId = characterFilter,
            allRuns = tab == BoardTab.All,
        };

        // ---- Loading ----

        void Reload()
        {
            if (boards == null) LoadBoards();
            else LoadPage();
        }

        void LoadBoards() => LoadBoardsAsync(++request).LogExceptionsAndForget();

        async Awaitable LoadBoardsAsync(int id)
        {
            ShowState("sync", stateLoading, false);
            var r = await OnlineTimeTrials.ListBoards(trackId, (int)engineClass, 0, variantKey);
            if (id != request || !IsBound) return;
            if (!r.Ok)
            {
                ShowOffline(r.result);
                return;
            }
            boards = r.value ?? new List<BoardInfo>();
            var before = version;
            RefreshVersions();
            // The default may move to a board that just arrived; the shown ghosts follow it.
            if (before == null || !version.Matches(before.rulesVersion, before.trackVersion)) FillLocal();
            await LoadPageAsync(id);
        }

        void LoadPage()
        {
            if (boards == null) LoadBoards();
            else LoadPageAsync(++request).LogExceptionsAndForget();
        }

        async Awaitable LoadPageAsync(int id)
        {
            ShowBoardChips();
            if (BoardId == 0)
            {
                ShowState("leaderboard", stateNoRuns, false);
                return;
            }
            ShowState("sync", stateLoading, false);
            var size = Mathf.Clamp(pageSize, 1, LeaderboardPage.MaxLimit);
            LeaderboardPage page;
            if (tab == BoardTab.Hidden)
            {
                var hidden = await OnlineModeration.ListHidden(BoardId, offset, size);
                if (id != request || !IsBound) return;
                if (!hidden.Ok)
                {
                    ShowOffline(hidden.result);
                    return;
                }
                page = new LeaderboardPage { total = hidden.value.total, entries = hidden.value.runs };
            }
            else
            {
                var r = await OnlineTimeTrials.GetLeaderboard(BoardId, offset, size, Filter());
                if (id != request || !IsBound) return;
                if (!r.Ok)
                {
                    ShowOffline(r.result);
                    return;
                }
                page = r.value;
            }
            if (LeaderRows.NeedsEarlierPage(ref offset, page.total, size)) LoadPage();
            else FillRows(page);
        }

        void Page(int direction)
        {
            var size = Mathf.Clamp(pageSize, 1, LeaderboardPage.MaxLimit);
            offset = Mathf.Max(0, offset + direction * size);
            LoadPage();
        }

        void ShowState(string icon, string text, bool retry, string tip = "")
        {
            if (lbState == null) return;
            offlineShown = retry;
            lbState.SetVisible(true);
            lbStateIcon.SetIcon(icon);
            lbStateLabel.text = text;
            lbStateLabel.tooltip = tip ?? "";
            lbRetry.SetVisible(retry);
            lbScroll.SetVisible(false);
            lbMine.SetVisible(false);
            lbPager.SetVisible(false);
        }

        // No answer: offline with the reason as tooltip; a refusal shows the server's message.
        void ShowOffline(OnlineResult result)
        {
            if (result.status == null) ShowState("cloud_off", stateOffline, true, result.message);
            else ShowState("error", result.message, true);
        }

        void FillRows(LeaderboardPage page)
        {
            lbList.Clear();
            lbMine.Clear();
            globalRows.Clear();
            var mod = OnlineService.IsModerator;
            lbList.EnableInClassList("lb-list-mod", mod);
            lbMine.EnableInClassList("lb-list-mod", mod);
            if (page.entries.Count == 0)
            {
                var filtered = search.Length > 0 || scopeContinent.Length > 0 || scopeCountry.Length > 0 || kartFilter.Length > 0 || characterFilter.Length > 0;
                if (tab == BoardTab.Hidden) ShowState("visibility", stateNoHidden, false);
                else ShowState(filtered ? "search" : "leaderboard", filtered ? stateNoMatch : stateNoRuns, false);
                return;
            }
            offlineShown = false;
            lbState.SetVisible(false);
            lbScroll.SetVisible(true);
            for (var i = 0; i < page.entries.Count; i++) SpawnRunRow(lbList, page.entries[i], i % 2 == 1);
            var mine = page.mine;
            var pinned = mine != null && !page.entries.Exists(e => e.runId == mine.runId);
            if (pinned) SpawnRunRow(lbMine, mine, false);
            lbMine.SetVisible(pinned);
            lbPager.SetVisible(page.total > page.entries.Count || offset > 0);
            lbRange.text = string.Format(Invariant, pageRangeFormat, offset + 1, offset + page.entries.Count, page.total);
            lbPrev.SetEnabled(offset > 0);
            lbNext.SetEnabled(offset + page.entries.Count < page.total);
            lbScroll.scrollOffset = Vector2.zero;
            ShowLeaderboardPicks();
        }

        void SpawnRunRow(VisualElement parent, RunEntry run, bool alt)
        {
            var row = UiTree.Spawn<VisualElement>(leaderRowTemplate, parent);
            if (row == null) return;
            LeaderRows.Fill(row, run, alt, Submitted(run));
            if (!run.hidden && run.rank is >= 1 and <= 3)
            {
                row.EnableInClassList("pole", run.rank == 1);
                if (Settings.graphics.animateUi) UiAnim.AnimateIn(row, (run.rank - 1) * 32L, "from-left");
            }
            LeaderRows.AttachPlayer(row, run, ranks, cardOptions);
            globalRows.Add((run, row));
            row.Q<Button>("lb-main").clicked += () =>
            {
                Click();
                TogglePick(run.ghostId, run);
            };
            row.Q<Button>("lb-watch").clicked += () => WatchRun(run);
            var hide = row.Q<Button>("lb-hide");
            hide.clicked += () =>
            {
                Click();
                // Hiding an own run also changes the uploaded mark of its stored ghost.
                var own = OnlineService.Account is { } me && (long)me.id == run.accountId;
                ModerationPrompts.ToggleHidden(hide, run, Report, () =>
                {
                    LoadPage();
                    if (own) LoadMyRuns();
                });
            };
            var account = row.Q<Button>("lb-account");
            account.clicked += () =>
            {
                Click();
                ModerationPrompts.ToggleAccount(account, run.accountId, run.username, Report, LoadPage);
            };
        }

        string Submitted(RunEntry run) =>
            run.uploaded == default ? null : string.Format(Invariant, submittedFormat, run.uploaded.ToLocalTime().ToString(submittedDateFormat, Invariant));

        void Report(string text, bool good) => SetStatus(text);

        void ShowLeaderboardPicks()
        {
            foreach (var (run, row) in globalRows) row.EnableInClassList("selected", pickOrder.Contains(run.ghostId));
        }

        // After an upload: its board may be new (reload the list) or the shown one (reload the page).
        void ReloadBoardsAfterUpload(long uploadedBoard)
        {
            if (boards == null || !boards.Exists(b => b.boardId == uploadedBoard)) LoadBoards();
            else if (uploadedBoard == BoardId) LoadPage();
        }

        // Login, logout and the role change the own row, hidden runs and the moderator buttons; a returning
        // connection retries a board that could not load.
        void OnOnlineChanged()
        {
            if (lbList == null) return;
            var loggedIn = OnlineService.IsLoggedIn;
            var mod = OnlineService.IsModerator;
            var online = OnlineService.State >= OnlineState.Connected;
            var cameOnline = online && !shownOnline;
            shownOnline = online;
            if (loggedIn != shownLoggedIn || mod != shownModerator)
            {
                shownLoggedIn = loggedIn;
                shownModerator = mod;
                SetVisible("reports", mod);
                BindTabs();
                BuildScopes();
                scopeChoice.Refresh();
                ShowUploadMarks();
                LoadMyRuns();
                Reload();
            }
            else if (cameOnline && offlineShown) Reload();
        }
    }
}
