using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Core;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Track.uxml lists arenas first for battles and only raceable tracks for races. Time trials use the track from
    /// the records page. Online, Random takes the default variant and other cards open <see cref="TrackVariantPrompt"/>
    /// if the track has variants. Between sets the room owner can also start a cup via <see cref="LobbyScreen.CanStartCup"/>.
    /// </summary>
    public class TrackScreen : CardGridScreen<TrackDefinition>
    {
        [SerializeField, Tooltip("Header title in battles (the UXML title is used for the other modes).")]
        string battleTitle = "Choose an arena";
        [SerializeField, Tooltip("Tooltip of the swords badge on arena cards in battles.")]
        string arenaTip = "Arena, built for battles.";
        [SerializeField, Tooltip("Setting row (Templates/SettingRow.uxml) of the variant question in the lobby modes.")]
        VisualTreeAsset settingRowTemplate;
        [SerializeField, Tooltip("Confirm button of the variant question while voting.")]
        string voteConfirm = "Vote";
        [SerializeField, Tooltip("Confirm button of the variant question when picking the next race's track.")]
        string pickConfirm = "Race";
        [SerializeField, Tooltip("Length fact for one lap. {0} = laps.")]
        string lapFormat = "{0} lap";
        [SerializeField, Tooltip("Length fact for several laps. {0} = laps.")]
        string lapsFormat = "{0} laps";
        [SerializeField, Tooltip("A record. {0} = time, {1} = driver.")]
        string recordFormat = "{0} | {1}";
        [SerializeField, Tooltip("Shown instead of a record time when there is none.")]
        string noRecord = "-";
        [SerializeField, Tooltip("Header title while voting in an online lobby (the countdown is a badge beside it).")]
        string voteTitle = "Vote for the next track";
        [SerializeField, Tooltip("Header title when the room owner picks the next track.")]
        string ownerPickTitle = "Choose the next track";
        [SerializeField, Tooltip("Header title when the player picks the track of a race against AI.")]
        string soloTitle = "Race AI: choose a track";
        [SerializeField, Tooltip("Title of the Random card in the lobby modes.")]
        string randomTitle = "Random";
        [SerializeField, Tooltip("Tooltip of the Random card while voting.")]
        string randomTip = "If your vote wins, the game picks a random track from this room.";
        [SerializeField, Tooltip("Tooltip of the Random card outside voting.")]
        string randomPickTip = "A random track of the lobby";

        List<TrackDefinition> tracks;
        bool battle;
        VisualElement arenaLine, lapsLine;
        Label lapsText, bestLap, bestRace;
        IVisualElementScheduledItem voteClock;
        Label voteTimer;
        // An empty track ID means Random.
        readonly Dictionary<string, VisualElement> voteBadges = new();

        void Reset()
        {
            showcaseVisible = false;
            cardStep = 0.014f;
        }

        protected override IEnumerable<TrackDefinition> Items => tracks;

        LobbyPick Lobby => Selection.lobbyPick is LobbyPick.Vote or LobbyPick.OwnerPick or LobbyPick.Solo ? Selection.lobbyPick : LobbyPick.None;

        // A vote, the owner's next track and a race against AI are explicit picks of a card (Random included).
        protected override bool OffersNext => Lobby == LobbyPick.None;

        protected override void BindPage()
        {
            var lobby = Lobby;
            battle = lobby != LobbyPick.None ? LobbyScreen.IsBattle : Selection.mode == GameMode.Battle;
            if (lobby == LobbyPick.Vote) AddVoteTimer();
            else if (lobby == LobbyPick.OwnerPick) Q<Label>("title").text = ownerPickTitle;
            else if (lobby == LobbyPick.Solo) Q<Label>("title").text = soloTitle;
            else if (battle) Q<Label>("title").text = battleTitle;
            // Arenas host battles (raceable ones races too), and battles may also be fought on any circuit (arenas listed
            // first). Online battle lobbies use arenas only, race lobbies the tracks that host races.
            tracks = lobby != LobbyPick.None
                ? LobbyScreen.LobbyContent<TrackDefinition>().Where(t => battle ? t.HostsBattles : t.HostsRaces).ToList()
                : battle
                    ? Content.All<TrackDefinition>().OrderBy(t => t.HostsBattles ? 0 : 1).ToList()
                    : Content.All<TrackDefinition>().Where(t => t.HostsRaces).ToList();
            arenaLine = Q<VisualElement>("info-arena");
            lapsLine = Q<VisualElement>("info-laps");
            lapsText = Q<Label>("info-laps-text");
            bestLap = Q<Label>("info-best-lap");
            bestRace = Q<Label>("info-best-race");
            OnClick("cups", () => Flow.Show<CupScreen>())
                .SetVisible(lobby == LobbyPick.OwnerPick && LobbyScreen.CanStartCup && LobbyScreen.LobbyCups().Count > 0);
            if (lobby == LobbyPick.None) return;
            Online.OnlineLobby.Changed += OnLobbyChanged;
            if (lobby == LobbyPick.Vote) voteClock = Root.schedule.Execute(ShowVoteTime).Every(250);
            ShowVoteTime();
            // The cards (and their vote badges) are made after BindPage.
            Root.schedule.Execute(ShowVotes);
        }

        protected override void Unbind()
        {
            base.Unbind();
            Online.OnlineLobby.Changed -= OnLobbyChanged;
            voteClock?.Pause();
            voteClock = null;
            voteTimer = null;
            voteBadges.Clear();
        }

        // The title and, beside it, a timer badge with the seconds left (the header becomes a row).
        void AddVoteTimer()
        {
            var title = Q<Label>("title");
            title.text = voteTitle;
            var header = title.parent;
            header.AddToClassList("vote-header");
            var badge = new VisualElement { tooltip = "Voting ends" };
            badge.AddToClassList("vote-timer");
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("icon");
            icon.AddToClassList("i-timer");
            badge.Add(icon);
            voteTimer = new Label { pickingMode = PickingMode.Ignore };
            voteTimer.AddToClassList("vote-timer-label");
            badge.Add(voteTimer);
            header.Add(badge);
        }

        void ShowVoteTime()
        {
            if (Lobby != LobbyPick.Vote || voteTimer == null) return;
            voteTimer.text = Mathf.CeilToInt(Online.OnlineLobby.PhaseSecondsLeft).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        void OnLobbyChanged()
        {
            var lobby = Online.OnlineLobby.Current;
            var over = lobby == null || (Lobby == LobbyPick.Vote && lobby.Phase != Online.LobbyPhase.Voting)
                       || (Lobby is LobbyPick.OwnerPick or LobbyPick.Solo && lobby.Phase != Online.LobbyPhase.Waiting)
                       || (Lobby == LobbyPick.Solo && !LobbyScreen.CanRaceAlone);
            if (over && Flow.Current == this)
            {
                LobbyScreen.Return(Flow);
                return;
            }
            ShowVotes();
        }

        // Variants share a vote count. The tooltip lists who voted for each variant.
        void ShowVotes()
        {
            var lobby = Online.OnlineLobby.Current;
            if (Lobby != LobbyPick.Vote || lobby == null) return;
            foreach (var pair in voteBadges)
            {
                var names = new List<string>();
                foreach (var v in lobby.votes)
                {
                    if (!string.Equals(v.trackId, pair.Key, System.StringComparison.OrdinalIgnoreCase)) continue;
                    var m = lobby.Member(v.accountId);
                    names.Add(VoterText(m != null ? m.username : "?", v));
                }
                pair.Value.Clear();
                pair.Value.SetVisible(names.Count > 0);
                if (names.Count > 0)
                    InfoChips.Add(pair.Value, "how_to_vote", names.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Join("\n", names), InfoChipState.On)
                        .AddToClassList("big");
            }
        }

        static string VoterText(string name, Online.LobbyVote vote)
        {
            var label = TrackVariants.Resolve(Content.Get<TrackDefinition>(vote.trackId), vote.variant)?.Label("\n") ?? "";
            return label.Length > 0 ? name + "\n" + label : name;
        }

        VisualElement AddVoteBadge(Button card, string trackId)
        {
            var badge = new VisualElement { pickingMode = PickingMode.Position };
            badge.AddToClassList("info-chips");
            badge.AddToClassList("vote-badge");
            badge.SetVisible(false);
            card.Add(badge);
            voteBadges[trackId] = badge;
            return badge;
        }

        // In the lobby modes the Random card leads the grid (the room owner of a championship picks the cup's order: none).
        protected override void OnGridCleared()
        {
            voteBadges.Clear();
            var lobby = Lobby;
            if (lobby is not (LobbyPick.Vote or LobbyPick.Solo or LobbyPick.OwnerPick)) return;
            var card = UiTree.Spawn<Button>(cardTemplate, Q<VisualElement>("card-grid"));
            if (card == null) return;
            card.SetText("card-title", randomTitle);
            card.Q<Label>("card-tag")?.SetVisible(false);
            card.tooltip = lobby == LobbyPick.Vote ? randomTip : randomPickTip;
            BindPreview(card, null);
            Q<Label>("random-name").text = randomTitle;
            Q<Label>("random-description").text = card.tooltip;
            card.Q("card-badge")?.SetVisible(false);
            var image = card.Q("card-image");
            image?.SetImage(null);
            if (image != null)
            {
                var icon = new VisualElement();
                icon.AddToClassList("icon");
                icon.AddToClassList("i-shuffle");
                icon.AddToClassList("random-card-icon");
                image.Add(icon);
            }
            if (lobby == LobbyPick.Vote) AddVoteBadge(card, "");
            card.clicked += () =>
            {
                Click();
                Pick("", "");
            };
        }

        protected override string GameName(string game) => Lobby != LobbyPick.None ? OnlineUi.PackName(game) : UiText.GameName(game);

        protected override string CardTag(TrackDefinition t) => GameName(t.SourceGame);

        protected override Texture2D CardImage(TrackDefinition t) => t.Picture;

        protected override bool IsSelected(TrackDefinition t) => Lobby == LobbyPick.None && t == Selection.track;

        // Arenas get the swords badge (the gold won-cup badge of cup cards) with a hover tooltip.
        protected override void OnCardSpawned(Button card, TrackDefinition t)
        {
            if (Lobby == LobbyPick.Vote) AddVoteBadge(card, t.Id);
            var badge = card.Q("card-badge");
            if (badge == null) return;
            var arena = battle && t.HostsBattles;
            badge.SetVisible(arena);
            if (!arena) return;
            badge.pickingMode = PickingMode.Position;
            badge.tooltip = arenaTip;
            var icon = badge.Q(className: "icon");
            icon?.RemoveFromClassList("i-emoji_events");
            icon?.AddToClassList("i-swords");
        }

        // An arena that hosts no races says so instead of its length.
        protected override void Describe(TrackDefinition t)
        {
            var arena = !t.HostsRaces;
            arenaLine.SetVisible(arena);
            lapsLine.SetVisible(!arena);
            if (!arena) lapsText.text = string.Format(t.defaultLaps == 1 ? lapFormat : lapsFormat, t.defaultLaps);
            var rec = GameRoot.Instance.Save.records.Find(r => r.trackId == t.Id);
            ShowRecord(bestLap, rec != null ? rec.bestLap : 0f, rec?.bestLapCharacter);
            ShowRecord(bestRace, rec != null ? rec.bestRace : 0f, rec?.bestRaceCharacter);
        }

        void ShowRecord(Label label, float time, string characterId)
        {
            if (time > 0f) InfoChips.SetFormat(label, recordFormat, UiText.Clock(time), DriverName(characterId));
            else InfoChips.Set(label, noRecord);
        }

        static string DriverName(string characterId)
        {
            var character = Content.Get<CharacterDefinition>(characterId);
            return character != null ? character.DisplayName : characterId;
        }

        protected override void Pick(TrackDefinition track)
        {
            if (Lobby == LobbyPick.None)
            {
                Continue(track);
                return;
            }
            if (!(TrackVariants.Of(track)?.HasChoices ?? false))
            {
                Pick(track.Id, "");
                return;
            }
            var from = Root.focusController?.focusedElement as VisualElement ?? Root;
            TrackVariantPrompt.Show(from, track, settingRowTemplate, Lobby == LobbyPick.Vote ? voteConfirm : pickConfirm, key => Pick(track.Id, key));
        }

        void Pick(string trackId, string variant)
        {
            switch (Lobby)
            {
                case LobbyPick.Vote:
                    LobbyScreen.Vote(Flow, trackId, variant);
                    return;
                case LobbyPick.OwnerPick:
                case LobbyPick.Solo:
                    LobbyScreen.StartOn(Flow, trackId, variant);
                    return;
            }
        }

        /// <summary>
        /// What follows the track choice for <paramref name="track"/>: the race settings, where Start! begins the race, or a
        /// time trial against the ghosts picked on the track's records page (its engine class, variant and laps preset from
        /// that page). The kart page calls it directly when the track was fixed beforehand (<see cref="MenuSelection.trackFixed"/>).
        /// </summary>
        public void Continue(TrackDefinition track)
        {
            var selection = Selection;
            selection.track = track;
            Action start = selection.mode == GameMode.TimeTrial
                ? () =>
                {
                    if (SceneFlow.Busy) return;
                    selection.trackFixed = false;
                    SceneFlow.StartSession(selection.BuildTimeTrialSession(track));
                }
                : () => SceneFlow.StartSession(selection.BuildSession(new[] { track }, selection.opponents));
            Flow.Get<RaceSettingsScreen>().Open(start, track.DisplayName, track.Picture);
        }
    }
}
