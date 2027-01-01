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
    /// Page to choose the track. Battles also offer arenas, and online lobbies use it for votes and the owner's choice.
    /// </summary>
    public class TrackScreen : CardGridScreen<TrackDefinition>
    {
        [SerializeField, Tooltip("Page title in battles.")]
        string battleTitle = "Choose an arena";
        [SerializeField, Tooltip("Tooltip of the badge on arena cards.")]
        string arenaTip = "Arena, built for battles.";
        [SerializeField, Tooltip("Row of a track option in the variant question (Templates/SettingRow.uxml).")]
        VisualTreeAsset settingRowTemplate;
        [SerializeField, Tooltip("Confirm button of the variant question during a vote.")]
        string voteConfirm = "Vote";
        [SerializeField, Tooltip("Confirm button of the variant question when picking the next track.")]
        string pickConfirm = "Race";
        [SerializeField, Tooltip("Length of a race with one lap. {0} is the number of laps.")]
        string lapFormat = "{0} lap";
        [SerializeField, Tooltip("Length of a race with several laps. {0} is the number of laps.")]
        string lapsFormat = "{0} laps";
        [SerializeField, Tooltip("Record on the track. {0} is the time and {1} the driver.")]
        string recordFormat = "{0} | {1}";
        [SerializeField, Tooltip("Shown when there is no record.")]
        string noRecord = "-";
        [SerializeField, Tooltip("Page title during a vote in an online lobby.")]
        string voteTitle = "Vote for the next track";
        [SerializeField, Tooltip("Page title when the room owner picks the next track.")]
        string ownerPickTitle = "Choose the next track";
        [SerializeField, Tooltip("Page title when picking a track for a race against computer drivers.")]
        string soloTitle = "Race AI: choose a track";
        [SerializeField, Tooltip("Title of the Random card in online lobbies.")]
        string randomTitle = "Random";
        [SerializeField, Tooltip("Tooltip of the Random card during a vote.")]
        string randomTip = "If your vote wins, the game picks a random track from this room.";
        [SerializeField, Tooltip("Tooltip of the Random card outside a vote.")]
        string randomPickTip = "A random track of the lobby";

        List<TrackDefinition> tracks;
        bool battle;
        VisualElement arenaLine, lapsLine;
        Label lapsText, bestLap, bestRace;
        IVisualElementScheduledItem voteClock;
        Label voteTimer;
        readonly Dictionary<string, VisualElement> voteBadges = new();

        void Reset()
        {
            showcaseVisible = false;
            cardStep = 0.014f;
        }

        protected override IEnumerable<TrackDefinition> Items => tracks;

        LobbyPick Lobby => Selection.lobbyPick is LobbyPick.Vote or LobbyPick.OwnerPick or LobbyPick.Solo ? Selection.lobbyPick : LobbyPick.None;

        protected override bool OffersNext => Lobby == LobbyPick.None;

        protected override void BindPage()
        {
            var lobby = Lobby;
            battle = lobby != LobbyPick.None ? LobbyScreen.IsBattle : Selection.mode == GameMode.Battle;
            if (lobby == LobbyPick.Vote) AddVoteTimer();
            else if (lobby == LobbyPick.OwnerPick) Q<Label>("title").text = ownerPickTitle;
            else if (lobby == LobbyPick.Solo) Q<Label>("title").text = soloTitle;
            else if (battle) Q<Label>("title").text = battleTitle;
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
        /// Opens the race settings for the track. The kart page calls it when the track was picked before the driver.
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
