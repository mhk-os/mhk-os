using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Page of the online lobby the player is in. Shows the players, the rules and the actions of the current phase.
    /// </summary>
    public class LobbyScreen : MenuScreen
    {
        [SerializeField, Tooltip("Card of a player (Templates/LobbyMemberCard.uxml).")]
        VisualTreeAsset memberTemplate;

        [Header("Texts")]
        [SerializeField] string waitingOwnerText = "Start when you are ready";
        [SerializeField] string waitingOthersText = "Waiting for the owner";
        [SerializeField] string aloneText = "Waiting for players";
        [SerializeField] string votingText = "Vote for the next track";
        [SerializeField, Tooltip("Status while the race loads. {0} is the track.")] string loadingFormat = "Loading {0}";
        [SerializeField] string countdownText = "Get ready!";
        [SerializeField] string racingText = "Race running";
        [SerializeField] string sittingOutText = "You race in the next one";
        [SerializeField] string soloRacingText = "Racing AI";
        [SerializeField, Tooltip("Tooltip of the badge on computer drivers.")] string aiDriverText = "Computer driver";
        [SerializeField] string resultsText = "Results";
        [SerializeField] string setResultsText = "Set results";
        [SerializeField, Tooltip("Race within the set. {0} is the race number and {1} the number of races.")] string setRaceFormat = "Race {0} of {1}";
        [SerializeField] string publicLobbyText = "Online lobby";
        [SerializeField, Tooltip("Title of a public lobby. {0} is its label and {1} its number.")] string publicTitleFormat = "{0} #{1}";
        [SerializeField] string noLoadoutText = "Choose a driver";
        [SerializeField] string readyText = "Ready", notReadyText = "Ready?";
        [SerializeField] string voteText = "Vote", changeVoteText = "Change vote";
        [SerializeField] string startVoteText = "Start voting", pickTrackText = "Choose track";
        [SerializeField, Tooltip("Start button of the room owner when a track or a cup can be picked.")] string pickTrackOrCupText = "Choose track or cup";
        [SerializeField] string soloText = "Race AI while you wait";
        [SerializeField, Tooltip("Start button in championships. {0} is the next track.")] string startCupFormat = "Start: {0}";
        [SerializeField] string lastRaceTitle = "Last race", setTitle = "Set results", soloTitle = "Last race vs AI";
        [SerializeField] string leaveQuestion = "Leave this lobby?", leaveLabel = "Leave";
        [SerializeField, Tooltip("Question before removing a player. {0} is the player's name.")] string kickQuestionFormat = "Remove {0} from the lobby? They cannot come back for 10 minutes. Reason (shown to them):";
        [SerializeField] string kickLabel = "Kick";
        [SerializeField, Tooltip("Status after removing a player. {0} is the player's name.")] string kickedFormat = "{0} was removed.";
        [SerializeField] string codeCopiedText = "Code copied", linkCopiedText = "Link copied";
        [SerializeField] string dnfText = "DNF";

        const int CardsPerRow = 5;
        const float MaxCardHeight = 292f, MinCardHeight = 168f, CompactBelow = 262f, CardGap = 16f;
        const float CardChrome = 168f, MinPortrait = 56f, MaxPortrait = 124f;
        const int CountdownMs = 250;

        Label countdown, status;
        VisualElement members;
        IVisualElementScheduledItem tick;
        readonly RankTags ranks = new();
        PlayerCardOptions cardOptions;
        /// <summary>
        /// Voting round the vote page has already opened for. The phase's end time cannot identify it because the server may
        /// move it.
        /// </summary>
        static (long lobby, int race) autoVoteFor;

        static List<string> NoPacks { get; } = new();

        /// <summary>Empty outside a lobby.</summary>
        public static List<T> LobbyContent<T>() where T : ContentDefinition =>
            ContentManifests.LobbyContent<T>(GameRoot.Instance.Content, OnlineLobby.Current?.settings.packs ?? NoPacks);

        public static bool IsBattle => OnlineLobby.Current != null && OnlineLobby.Current.settings.mode == RoomMode.BattleSet;

        /// <summary>
        /// True while the player is alone in a waiting public lobby without AI and may start a race against computer
        /// drivers.
        /// </summary>
        public static bool CanRaceAlone
        {
            get
            {
                var lobby = OnlineLobby.Current;
                return lobby != null && !lobby.IsPrivate && lobby.settings.maxAi == 0 && lobby.Phase == LobbyPhase.Waiting
                       && OnlineLobby.Me?.Participating == true && !lobby.members.Exists(m => m.Participating && m.accountId != OnlineLobby.MyAccountId);
            }
        }

        /// <summary>True while the player owns a waiting room, picks its tracks and no set is running.</summary>
        public static bool CanStartCup
        {
            get
            {
                var lobby = OnlineLobby.Current;
                return lobby != null && lobby.IsPrivate && OnlineLobby.IsOwner && lobby.Phase == LobbyPhase.Waiting && lobby.settings.mode == RoomMode.RaceSet
                       && OnlineLobby.Me?.Participating == true && lobby.settings.OwnerPicks && lobby.setRace == 0 && !lobby.RunsCup;
            }
        }

        /// <summary>Cups of the lobby's content that fit into one set and use only its race tracks.</summary>
        public static List<CupDefinition> LobbyCups()
        {
            var tracks = LobbyContent<TrackDefinition>();
            var cups = LobbyContent<CupDefinition>().FindAll(c => c.tracks.Count > 0 && c.tracks.Count <= LobbyLimits.CupTracks
                                                                  && c.tracks.TrueForAll(t => t != null && t.HostsRaces && tracks.Contains(t)));
            cups.Sort((a, b) => a.order.CompareTo(b.order));
            return cups;
        }

        /// <summary>Opens the title, the Online page and the lobby on top, so Back leads through them.</summary>
        public static void Return(MenuFlow flow)
        {
            flow.Selection.lobbyPick = LobbyPick.None;
            flow.ShowTitle();
            flow.Show<OnlineScreen>();
            if (OnlineLobby.InLobby) flow.Show<LobbyScreen>();
        }

        /// <summary>Sends the driver and kart to the server and returns to the lobby.</summary>
        public static void ChooseLoadout(MenuFlow flow, CharacterDefinition character, KartDefinition kart)
        {
            if (character != null && kart != null) Report(flow, OnlineLobby.SetLoadout(character.Id, kart.Id));
            Return(flow);
        }

        /// <summary>An empty <paramref name="trackId"/> votes for a random track.</summary>
        public static void Vote(MenuFlow flow, string trackId, string variant)
        {
            Report(flow, OnlineLobby.Vote(trackId, variant));
            Return(flow);
        }

        /// <summary>An empty <paramref name="trackId"/> starts on a random track.</summary>
        public static void StartOn(MenuFlow flow, string trackId, string variant)
        {
            Report(flow, OnlineLobby.StartRace(trackId, variant));
            Return(flow);
        }

        /// <summary>Starts the cup as the next set and returns to the lobby.</summary>
        public static void StartCup(MenuFlow flow, CupDefinition cup)
        {
            Report(flow, OnlineLobby.StartCup(cup.Id, cup.tracks.ConvertAll(t => t.Id)));
            Return(flow);
        }

        static async void Report(MenuFlow flow, Task<OnlineResult> request)
        {
            var r = await request;
            if (r.Ok || flow == null) return;
            var lobby = flow.Get<LobbyScreen>();
            if (lobby != null) lobby.SetStatus(r.message, false);
        }

        protected override void Bind()
        {
            Selection.lobbyPick = LobbyPick.None;
            OnlineUi.Spatial(Root);
            checkedContacts = default;
            countdown = Q<Label>("countdown");
            status = Q<Label>("lob-status-label");
            members = Q<VisualElement>("member-list");
            Q<ScrollView>("member-scroll").RegisterCallback<GeometryChangedEvent>(_ => FitCards());
            OnClick("copy-code", CopyCode);
            OnClick("copy-link", CopyLink);
            OnClick("pick-driver", OpenLoadout);
            OnClick("ready", ToggleReady);
            OnClick("vote", OpenVote);
            OnClick("solo", OpenSolo);
            OnClick("start", StartNext);
            OnClick("room-settings", () => Flow.Get<RoomSettingsScreen>().OpenEdit());
            OnClick("manage-mods", ManageMods);
            OnClick("watch", ToggleSpectating);
            SetStatus(OnlineRace.TakePlanProblem(), false);
            cardOptions = new PlayerCardOptions { report = SetStatus };
            ranks.Attach(Root);
            OnlineLobby.Changed += Refresh;
            OnlineLobby.Left += OnLeft;
            tick = Root.schedule.Execute(Tick).Every(CountdownMs);
            Refresh();
            FocusTarget = FirstAction();
        }

        protected override void Unbind()
        {
            base.Unbind();
            OnlineLobby.Changed -= Refresh;
            OnlineLobby.Left -= OnLeft;
            tick?.Pause();
            ranks.Detach();
            PlayerCard.Close();
            cardOptions = null;
            tick = null;
            countdown = status = null;
            members = null;
        }

        Button FirstAction()
        {
            if (OnlineLobby.Me?.blocked == true || !string.IsNullOrEmpty(contactIssue)) return Q<Button>("manage-mods");
            if (OnlineLobby.Me?.spectating == true) return Q<Button>("watch");
            if (!(OnlineLobby.Me?.HasLoadout ?? false)) return Q<Button>("pick-driver");
            foreach (var name in new[] { "vote", "solo", "start", "ready" })
            {
                var b = Q<Button>(name);
                if (b.resolvedStyle.display != DisplayStyle.None && b.style.display != DisplayStyle.None) return b;
            }
            return Q<Button>("pick-driver");
        }

        protected override void GoBack() =>
            ConfirmPrompt.Show(Q<Button>("back"), leaveQuestion, leaveLabel, () =>
            {
                _ = OnlineLobby.Leave();
                Flow.ShowTitle();
                Flow.Show<OnlineScreen>();
            });

        void OnLeft(LobbyLeftPush left)
        {
            if (Flow.Current != this) return;
            Flow.ShowTitle();
            Flow.Show<OnlineScreen>();
        }

        void SetStatus(string text, bool good)
        {
            if (status == null) return;
            status.text = text ?? "";
            var box = Q<VisualElement>("lob-status");
            box.SetVisible(!string.IsNullOrEmpty(text));
            box.EnableInClassList("good", good);
            box.Q(className: "icon")?.SetIcon(good ? "check" : "error");
        }

        void Tick()
        {
            var lobby = OnlineLobby.Current;
            if (lobby == null || countdown == null) return;
            var seconds = OnlineLobby.PhaseSecondsLeft;
            countdown.text = lobby.phaseEnds > 0 ? Mathf.CeilToInt(seconds).ToString(CultureInfo.InvariantCulture) : "";
        }

        void Refresh()
        {
            if (members == null) return;
            var lobby = OnlineLobby.Current;
            if (lobby == null) return;
            var me = OnlineLobby.Me;
            ShowHeader(lobby);
            ShowBanner(lobby, me);
            ShowAgreement(lobby, me);
            ShowMembers(lobby, me);
            ShowSide(lobby, me);
            ShowResults(lobby);
            Tick();
            AutoOpenVote(lobby, me);
        }

        void ShowHeader(LobbyState lobby)
        {
            Q<Label>("title").text = lobby.IsPrivate
                ? lobby.summary.name
                : string.Format(publicTitleFormat, publicLobbyText, lobby.summary.instance);
            var hasCode = !string.IsNullOrEmpty(lobby.code);
            SetVisible("code-box", hasCode);
            if (hasCode) Q<Label>("code").text = lobby.code;
            var chips = Q<VisualElement>("settings-chips");
            OnlineUi.SettingsChips(chips, lobby.settings, lobby.IsPrivate);
            var mods = new VisualElement { tooltip = OnlineUi.SetTooltip(lobby.settings.packs) };
            OnlineUi.PackChips(mods, lobby.settings.packs);
            chips.Insert(0, mods);
            InfoChips.Add(chips, "group", lobby.members.Count.ToString(CultureInfo.InvariantCulture) + "/" + lobby.settings.maxPlayers.ToString(CultureInfo.InvariantCulture), "Players");
            var footer = Q<VisualElement>("footer-chips");
            footer.Clear();
            InfoChips.Add(footer, lobby.IsPrivate ? "lock" : "public", lobby.IsPrivate ? "Private room" : "Public lobby")
                .AddToClassList("dark");
        }

        string contactIssue;
        (long lobby, uint revision, int content) checkedContacts;

        void ShowAgreement(LobbyState lobby, LobbyMember me)
        {
            var requirements = string.Join(", ", lobby.requirements.ConvertAll(p => $"{p.packId} @ {p.version}"));
            InfoChips.Add(Q<VisualElement>("footer-chips"), "extension", $"Pack list v{lobby.revision}", requirements)
                .AddToClassList("dark");
            var content = GameRoot.Instance.Content;
            var key = (lobby.summary.lobbyId, lobby.revision, content.Version);
            if (key != checkedContacts)
            {
                checkedContacts = key;
                contactIssue = lobby.compareOnly ? null : OnlineRace.ContactProblem(content, lobby.settings.packs);
            }
            var review = lobby.issues.Count > 0 || !string.IsNullOrEmpty(contactIssue);
            SetVisible("pack-review", review);
            SetVisible("manage-mods", review);
            var watch = Q<Button>("watch");
            var blocked = me?.blocked == true || !string.IsNullOrEmpty(contactIssue);
            watch.SetVisible(me != null && !me.inRace && (!me.spectating || !blocked));
            var spectating = me?.spectating == true;
            watch.Q(className: "icon").SetIcon(spectating ? "sports_score" : "visibility");
            watch.tooltip = spectating ? "Join the next grid" : "Follow live positions from the lobby without racing";
            Q<Label>("watch-label").text = spectating ? "Race next" : lobby.WatchingRace(me) ? "Spectate only" : "Spectate";
            if (!review) return;
            Q<Label>("pack-heading").text = blocked ? "Your packs don't match the room" : "Pack differences";
            var details = string.Join("\n", lobby.issues);
            if (!string.IsNullOrEmpty(contactIssue)) details = string.IsNullOrEmpty(details) ? contactIssue : details + "\n" + contactIssue;
            Q<Label>("pack-details").text = details;
            Q<Label>("pack-help").text = !blocked ? "You can still race while this server compares pack versions."
                : OnlineLobby.IsOwner ? "Update your mods or save a new pack selection in Room settings."
                : me?.spectating == true ? "You're watching. Update your mods to join the next race."
                : "Update or disable mods to race, or spectate from here.";
        }

        async void ManageMods()
        {
            if (OnlineLobby.Me?.spectating == false)
            {
                var result = await OnlineLobby.Spectate(true);
                if (!result.Ok) { SetStatus(result.message, false); return; }
            }
            if (Flow != null && Flow.Current == this) ModsScreen.OpenModsSection(Flow);
        }

        async void ToggleSpectating()
        {
            if (OnlineLobby.Me == null) return;
            var result = await OnlineLobby.Spectate(!OnlineLobby.Me.spectating);
            SetStatus(result.Ok ? null : result.message, false);
        }

        void ShowBanner(LobbyState lobby, LobbyMember me)
        {
            var alone = lobby.members.Count == 1;
            var soloRace = OnlineRace.Current != null && OnlineRace.Current.Solo && OnlineRace.Current.AiCount > 0;
            var (text, icon) = lobby.Phase switch
            {
                _ when me?.spectating == true => ("Spectating", "visibility"),
                _ when me?.blocked == true => ("Waiting for matching packs", "extension"),
                _ when lobby.WatchingRace(me) => (sittingOutText, "sports_score"),
                LobbyPhase.Waiting when alone && !lobby.IsPrivate => (aloneText, "hourglass_top"),
                LobbyPhase.Waiting => (lobby.IsPrivate ? OnlineLobby.IsOwner ? waitingOwnerText : waitingOthersText : aloneText, "hourglass_top"),
                LobbyPhase.Voting => (votingText, "how_to_vote"),
                LobbyPhase.Loading => (string.Format(loadingFormat, ContentDisplay.TrackName(lobby.trackId)), "sync"),
                LobbyPhase.Countdown => (countdownText, "counter_3"),
                LobbyPhase.Racing => (soloRace ? soloRacingText : racingText, "sports_score"),
                LobbyPhase.Results => (resultsText, "emoji_events"),
                _ => (setResultsText, "emoji_events"),
            };
            Q<Label>("phase").text = text;
            Q<VisualElement>("phase-icon").SetIcon(icon);
            var sub = Q<Label>("phase-sub");
            InfoChips.Clear(sub);
            if (lobby.setRace > 0) InfoChips.AddFormat(sub, setRaceFormat, lobby.setRace, lobby.setSize);
            if (lobby.RunsCup) InfoChips.Add(sub, "emoji_events", OnlineUi.CupName(lobby.cupId));
            if (!string.IsNullOrEmpty(lobby.trackId) && lobby.Phase is not (LobbyPhase.Waiting or LobbyPhase.Voting))
            {
                if (lobby.Phase != LobbyPhase.Loading || lobby.WatchingRace(me)) InfoChips.Add(sub, "map", ContentDisplay.TrackName(lobby.trackId));
                InfoChips.AddVariant(sub, lobby.trackId, lobby.variant);
            }
            sub.SetVisible(sub.childCount > 0);
        }

        void ShowMembers(LobbyState lobby, LobbyMember me)
        {
            var focused = members.panel?.focusController?.focusedElement as VisualElement;
            long focusedId = 0;
            var focusedName = focused is Label { name: "mem-name" };
            if (focused != null)
                foreach (var card in members.Children())
                    if (card.Contains(focused) && card.userData is long id) focusedId = id;
            members.Clear();
            var list = new List<LobbyMember>(lobby.members);
            VisualElement refocus = null;
            var showPoints = lobby.setRace > 0 || list.Exists(m => m.setPoints != 0) || lobby.aiDrivers.Exists(d => d.setPoints != 0);
            list.Sort((a, b) => a.setPoints != b.setPoints ? b.setPoints.CompareTo(a.setPoints) : a.joined.CompareTo(b.joined));
            var ai = new List<AiDriver>(lobby.aiDrivers);
            ai.Sort((a, b) => b.setPoints.CompareTo(a.setPoints));
            int h = 0, d = 0;
            while (h < list.Count || d < ai.Count)
            {
                if (h < list.Count && (d >= ai.Count || list[h].setPoints >= ai[d].setPoints))
                {
                    var m = list[h++];
                    var card = SpawnMember(lobby, m, me, showPoints);
                    if (card == null) break;
                    if (m.accountId == focusedId) refocus = card.Q(focusedName ? "mem-name" : "mem-kick");
                }
                else if (SpawnAi(ai[d++], showPoints) == null) break;
            }
            var free = Mathf.Min(lobby.settings.maxPlayers, LobbyLimits.MaxPlayers) - list.Count;
            if (free > 0) members.Add(FreeTile(free, lobby.settings.maxAi));
            if (refocus != null) FocusLater(refocus);
            FitCards();
        }

        static VisualElement FreeTile(int free, int maxAi)
        {
            var tip = free == 1 ? "1 free place" : free + " free places";
            if (maxAi > 0) tip += $": computer drivers race in free places (up to {maxAi})";
            var tile = new VisualElement { tooltip = tip };
            tile.AddToClassList("mem-free-tile");
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("icon");
            icon.AddToClassList("i-person_add");
            icon.AddToClassList("mem-free-icon");
            tile.Add(icon);
            var count = new Label("+" + free.ToString(CultureInfo.InvariantCulture)) { pickingMode = PickingMode.Ignore };
            count.AddToClassList("mem-free-count");
            tile.Add(count);
            var label = new Label("free") { pickingMode = PickingMode.Ignore };
            label.AddToClassList("mem-free-label");
            tile.Add(label);
            return tile;
        }

        /// <summary>
        /// Fits two rows of five cards into the free height. One pixel stays spare because rounding could otherwise wrap the
        /// fifth card.
        /// </summary>
        void FitCards()
        {
            if (members == null) return;
            var height = Q<ScrollView>("member-scroll").layout.height;
            var width = members.layout.width;
            if (float.IsNaN(height) || height <= 0f || float.IsNaN(width) || width <= 0f) return;
            var cardWidth = Mathf.Floor((width - (CardsPerRow - 1) * CardGap - 1f) / CardsPerRow);
            var card = Mathf.Clamp(Mathf.Floor(height / 2f) - CardGap, MinCardHeight, MaxCardHeight);
            var portrait = Mathf.Min(Mathf.Clamp(card - CardChrome, MinPortrait, MaxPortrait), cardWidth - 2f * CardGap);
            var kart = Mathf.Round(portrait * 0.5f);
            var index = 0;
            foreach (var c in members.Children())
            {
                c.style.width = cardWidth;
                c.style.height = card;
                c.style.marginRight = index++ % CardsPerRow == CardsPerRow - 1 ? 0f : CardGap;
                c.style.marginBottom = CardGap;
                c.EnableInClassList("compact", card < CompactBelow);
                foreach (var name in new[] { "mem-driver", "driver-portrait" })
                {
                    var e = c.Q(name);
                    if (e == null) continue;
                    e.style.width = portrait;
                    e.style.height = portrait;
                    e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = portrait / 2f;
                }
                var k = c.Q("driver-kart");
                if (k == null) continue;
                k.style.width = kart;
                k.style.height = kart;
                k.style.borderTopLeftRadius = k.style.borderTopRightRadius = k.style.borderBottomLeftRadius = k.style.borderBottomRightRadius = kart / 2f;
            }
        }

        VisualElement SpawnMember(LobbyState lobby, LobbyMember m, LobbyMember me, bool showPoints)
        {
            var card = UiTree.Spawn<VisualElement>(memberTemplate, members);
            if (card == null) return null;
            card.userData = m.accountId;
            var mine = me != null && m.accountId == me.accountId;
            card.EnableInClassList("mine", mine);
            var waiting = lobby.WatchingRace(m);
            card.EnableInClassList("waiting", waiting);
            var country = card.Q<Label>("mem-country");
            country.SetVisible(!string.IsNullOrEmpty(m.country));
            country.text = string.IsNullOrEmpty(m.country) ? "" : m.country.ToUpperInvariant();
            country.tooltip = Countries.Name(m.country);
            var (platformIcon, platformName) = OnlineUi.PlatformIcon(m.platform);
            var platform = card.Q("mem-platform");
            platform.SetVisible(platformIcon != null);
            if (platformIcon != null) platform.SetIcon(platformIcon);
            platform.tooltip = platformName ?? "";
            var name = card.Q<Label>("mem-name");
            name.text = m.username;
            ranks.Add(card.Q<Label>("mem-rank"), m.accountId);
            ContentDisplay.SetDriver(card, m.characterId, m.kartId);
            var ping = card.Q("mem-ping");
            ping.Clear();
            if (m.pingMs > 0)
                InfoChips.Add(ping, OnlineUi.PingIcon(m.pingMs), m.pingMs.ToString(CultureInfo.InvariantCulture), $"Ping {m.pingMs} ms", OnlineUi.PingState(m.pingMs));
            var points = card.Q<Label>("mem-points");
            points.text = m.setPoints.ToString(CultureInfo.InvariantCulture);
            points.SetVisible(showPoints);
            var badges = card.Q("mem-badges");
            badges.Clear();
            if (mine) InfoChips.Add(badges, null, "You", null, InfoChipState.On);
            if (m.owner) InfoChips.Add(badges, "crown", null, "Room owner", InfoChipState.On);
            if (m.moderator) InfoChips.Add(badges, "shield_person", null, "Moderator");
            if (lobby.IsPrivate && m.ready) InfoChips.Add(badges, "check", null, "Ready", InfoChipState.Good);
            if (m.spectating) InfoChips.Add(badges, "sports_score", null, "Spectating");
            else if (m.blocked) InfoChips.Add(badges, "extension", null, "Waiting for matching packs");
            else if (waiting) InfoChips.Add(badges, "hourglass_top", null, "Races in the next one");
            if (lobby.Phase == LobbyPhase.Voting && lobby.VoteOf(m.accountId) != null) InfoChips.Add(badges, "how_to_vote", null, "Voted");
            var kick = card.Q<Button>("mem-kick");
            var kickable = !mine && (OnlineService.IsModerator || OnlineLobby.IsOwner);
            kick.SetVisible(kickable);
            if (kickable) kick.clicked += () => AskKick(kick, m);
            PlayerCard.Attach(name, m.accountId, m.username, cardOptions, kickable ? from => AskKick(from, m) : (Action<VisualElement>)null);
            return card;
        }

        VisualElement SpawnAi(AiDriver driver, bool showPoints)
        {
            var card = UiTree.Spawn<VisualElement>(memberTemplate, members);
            if (card == null) return null;
            card.AddToClassList("ai");
            card.Q("mem-country").SetVisible(false);
            card.Q("mem-platform").SetVisible(false);
            card.Q("mem-rank").SetVisible(false);
            card.Q("mem-ping").Clear();
            card.Q<Label>("mem-name").text = OnlineRace.CharacterName(driver.characterId);
            ContentDisplay.SetDriver(card, driver.characterId, driver.kartId);
            var points = card.Q<Label>("mem-points");
            points.text = driver.setPoints.ToString(CultureInfo.InvariantCulture);
            points.SetVisible(showPoints);
            var badges = card.Q("mem-badges");
            badges.Clear();
            InfoChips.Add(badges, "smart_toy", null, aiDriverText);
            card.Q<Button>("mem-kick").SetVisible(false);
            return card;
        }

        void AskKick(VisualElement from, LobbyMember m)
        {
            Click();
            TextPrompt.Show(from, string.Format(kickQuestionFormat, m.username), kickLabel, async reason =>
            {
                var r = await OnlineLobby.KickMember(m.accountId, reason);
                SetStatus(r.Ok ? string.Format(kickedFormat, m.username) : r.message, r.Ok);
            }, LobbyLimits.KickReason, "", true, !OnlineService.IsModerator);
        }

        void ShowSide(LobbyState lobby, LobbyMember me)
        {
            var character = me != null ? GameRoot.Instance.Content.Get<CharacterDefinition>(me.characterId) : null;
            var kart = me != null ? GameRoot.Instance.Content.Get<KartDefinition>(me.kartId) : null;
            ContentDisplay.SetDriver(Root.Q(className: "lob-loadout"), me?.characterId, me?.kartId);
            Q<Label>("loadout-name").text = character != null ? character.DisplayName : noLoadoutText;
            Q<Label>("loadout-kart").text = kart != null ? kart.DisplayName : "";
            var racing = me?.Participating == true && string.IsNullOrEmpty(contactIssue);
            Root.Q(className: "lob-loadout").SetVisible(racing);
            SetVisible("pick-driver", racing);
            Q<Button>("pick-driver").SetEnabled(me?.inRace == false);
            var alone = CanRaceAlone;
            var ready = Q<Button>("ready");
            ready.SetVisible(racing && lobby.IsPrivate && !OnlineLobby.IsOwner && lobby.Phase == LobbyPhase.Waiting);
            var isReady = me != null && me.ready;
            ready.EnableInClassList("selected", isReady);
            Q<Label>("ready-label").text = isReady ? readyText : notReadyText;
            var vote = Q<Button>("vote");
            vote.SetVisible(racing && lobby.Phase == LobbyPhase.Voting);
            Q<Label>("vote-label").text = me != null && lobby.VoteOf(me.accountId) != null ? changeVoteText : voteText;
            var solo = Q<Button>("solo");
            solo.SetVisible(racing && alone);
            Q<Label>("solo-label").text = soloText;
            var owner = OnlineLobby.IsOwner && lobby.Phase == LobbyPhase.Waiting;
            var start = Q<Button>("start");
            start.SetVisible(racing && owner);
            if (racing && owner) Q<Label>("start-label").text = StartLabel(lobby);
            SetVisible("room-settings", OnlineLobby.IsOwner && lobby.Phase == LobbyPhase.Waiting);
        }

        string StartLabel(LobbyState lobby)
        {
            if (lobby.settings.mode == RoomMode.Championship || lobby.RunsCup) return string.Format(startCupFormat, ContentDisplay.TrackName(NextChampionshipTrack(lobby)));
            if (!lobby.settings.OwnerPicks) return startVoteText;
            return CanStartCup && LobbyCups().Count > 0 ? pickTrackOrCupText : pickTrackText;
        }

        static string NextChampionshipTrack(LobbyState lobby)
        {
            var done = lobby.setRace;
            if (lobby.RunsCup) return lobby.cupTrackIds.Count > 0 ? lobby.cupTrackIds[done >= lobby.cupTrackIds.Count ? 0 : done] : "";
            var s = lobby.settings;
            if (s.CustomTracks) return s.trackIds.Count > 0 ? s.trackIds[done >= s.trackIds.Count ? 0 : done] : "";
            var cup = GameRoot.Instance.Content.Get<CupDefinition>(s.cupId);
            if (cup == null || cup.tracks.Count == 0) return "";
            var next = cup.tracks[done >= cup.tracks.Count ? 0 : done];
            return next != null ? next.Id : "";
        }

        void ShowResults(LobbyState lobby)
        {
            var list = Q<VisualElement>("result-list");
            list.Clear();
            if (lobby.WatchingRace(OnlineLobby.Me))
            {
                SetVisible("results", true);
                Q<Label>("results-title").text = lobby.Phase != LobbyPhase.Racing ? OnlineScreen.PhaseOf(lobby.Phase).text
                    : lobby.standings.Count == 0 ? "Waiting for positions" : "Live standings";
                foreach (var driver in lobby.standings)
                {
                    var row = new VisualElement();
                    row.AddToClassList("lob-result-row");
                    row.Add(Cell((list.childCount + 1).ToString(CultureInfo.InvariantCulture), "lob-result-pos"));
                    row.Add(Cell(string.IsNullOrEmpty(driver.username) ? OnlineRace.CharacterName(driver.characterId) : driver.username, "lob-result-name"));
                    var progress = driver switch
                    {
                        { finished: true } => "Finished",
                        { eliminated: true } => "Out",
                        _ when IsBattle => $"{driver.health} HP",
                        { lap: 0 } => "Starting",
                        _ => $"Lap {driver.lap}",
                    };
                    row.Add(Cell(progress, "lob-result-time"));
                    list.Add(row);
                }
                return;
            }
            var rows = lobby.lastResults.Count > 0 ? lobby.lastResults : OnlineLobby.LastResults?.rows ?? new List<RaceResultRow>();
            SetVisible("results", rows.Count > 0);
            if (rows.Count == 0) return;
            var points = rows.Exists(r => r.points != 0);
            var setPhase = lobby.Phase == LobbyPhase.SetResults;
            Q<Label>("results-title").text = setPhase ? setTitle : points ? lastRaceTitle : soloTitle;
            var sorted = new List<RaceResultRow>(rows);
            if (setPhase) sorted.Sort((a, b) => a.setPoints != b.setPoints ? b.setPoints.CompareTo(a.setPoints) : a.position.CompareTo(b.position));
            else sorted.Sort((a, b) => a.position.CompareTo(b.position));
            var place = 0;
            foreach (var r in sorted)
            {
                var shown = setPhase ? ++place : r.position;
                var row = new VisualElement();
                row.AddToClassList("lob-result-row");
                if (shown <= 3) row.AddToClassList("medal-" + shown.ToString(CultureInfo.InvariantCulture));
                row.EnableInClassList("mine", r.accountId == OnlineLobby.MyAccountId && !r.ai);
                row.Add(Cell(shown.ToString(CultureInfo.InvariantCulture), "lob-result-pos"));
                var who = new VisualElement();
                who.AddToClassList("lob-result-who");
                var name = Cell(r.ai ? OnlineRace.CharacterName(r.characterId) : r.username, "lob-result-name");
                who.Add(name);
                if (r.ai)
                {
                    var mark = new VisualElement { tooltip = aiDriverText };
                    mark.AddToClassList("icon");
                    mark.AddToClassList("lob-result-ai");
                    mark.SetIcon("smart_toy");
                    who.Add(mark);
                }
                row.Add(who);
                row.Add(Cell(ResultTime(r), "lob-result-time"));
                if (points) row.Add(Cell((setPhase ? r.setPoints : r.points).ToString(setPhase ? "0" : "+0;-0;0", CultureInfo.InvariantCulture), "lob-result-points"));
                list.Add(row);
                if (r.ai) continue;
                ranks.AddAfter(name, r.accountId);
                var member = r.accountId != OnlineLobby.MyAccountId && (OnlineService.IsModerator || OnlineLobby.IsOwner) ? lobby.Member(r.accountId) : null;
                PlayerCard.Attach(name, r.accountId, r.username, cardOptions, member != null ? from => AskKick(from, member) : (Action<VisualElement>)null);
            }
        }

        static Label Cell(string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            return l;
        }

        string ResultTime(RaceResultRow r)
        {
            if (r.finishMs <= 0) return dnfText;
            if (r.lapsDown <= 0) return UiText.Clock(r.finishMs / 1000f);
            return r.lapsDown == 1 ? "+1 lap" : "+" + r.lapsDown.ToString(CultureInfo.InvariantCulture) + " laps";
        }

        /// <summary>
        /// Opens the vote page once per round. The scheduled call runs again whenever the page is shown, so it may act only
        /// the first time.
        /// </summary>
        void AutoOpenVote(LobbyState lobby, LobbyMember me)
        {
            if (lobby.Phase != LobbyPhase.Voting)
            {
                autoVoteFor = default;
                return;
            }
            if (me == null || !me.Participating || !string.IsNullOrEmpty(contactIssue) || lobby.VoteOf(me.accountId) != null) return;
            var round = (lobby.summary.lobbyId, lobby.setRace);
            if (autoVoteFor == round || Flow.Current != this) return;
            autoVoteFor = round;
            var pending = true;
            Root.schedule.Execute(() =>
            {
                if (!pending) return;
                pending = false;
                OpenVote();
            });
        }

        void CopyCode()
        {
            var lobby = OnlineLobby.Current;
            if (lobby == null || string.IsNullOrEmpty(lobby.code)) return;
            GUIUtility.systemCopyBuffer = lobby.code;
            SetStatus(codeCopiedText, true);
        }

        void CopyLink()
        {
            var lobby = OnlineLobby.Current;
            if (lobby == null || string.IsNullOrEmpty(lobby.code)) return;
            GUIUtility.systemCopyBuffer = JoinLinks.Link(lobby.code);
            SetStatus(linkCopiedText, true);
        }

        void OpenLoadout()
        {
            var me = OnlineLobby.Me;
            var content = GameRoot.Instance.Content;
            Selection.lobbyPick = LobbyPick.Loadout;
            Selection.character = me != null ? content.Get<CharacterDefinition>(me.characterId) : null;
            Selection.kart = me != null ? content.Get<KartDefinition>(me.kartId) : null;
            Flow.Show<CharacterScreen>();
        }

        async void ToggleReady()
        {
            var me = OnlineLobby.Me;
            if (me == null) return;
            var r = await OnlineLobby.SetReady(!me.ready);
            if (!r.Ok) SetStatus(r.message, false);
        }

        void OpenVote()
        {
            if (OnlineLobby.Current?.Phase != LobbyPhase.Voting || OnlineLobby.Me?.Participating != true || Flow.Current != this) return;
            Selection.lobbyPick = LobbyPick.Vote;
            Flow.Show<TrackScreen>();
        }

        void OpenSolo()
        {
            if (!CanRaceAlone) return;
            if (!(OnlineLobby.Me?.HasLoadout ?? false))
            {
                OpenLoadout();
                return;
            }
            Selection.lobbyPick = LobbyPick.Solo;
            Flow.Show<TrackScreen>();
        }

        async void StartNext()
        {
            var lobby = OnlineLobby.Current;
            if (lobby == null) return;
            if (lobby.settings.mode == RoomMode.Championship || lobby.RunsCup)
            {
                var r = await OnlineLobby.StartRace(NextChampionshipTrack(lobby), "");
                if (!r.Ok) SetStatus(r.message, false);
                return;
            }
            if (lobby.settings.OwnerPicks)
            {
                Selection.lobbyPick = LobbyPick.OwnerPick;
                Flow.Show<TrackScreen>();
                return;
            }
            var vote = await OnlineLobby.StartRace("", "");
            if (!vote.Ok) SetStatus(vote.message, false);
        }
    }
}
