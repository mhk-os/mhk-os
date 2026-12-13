using System.Collections.Generic;
using System.Linq;
using MHK.Core;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Cup.uxml previews each race with the variant from <see cref="CupDefinition.variants"/> or the track default.
    /// Pick a cup to open race settings, or edit a custom championship with <see cref="TrackListScreen.OpenWithSetups"/>.
    /// In an online room the owner picks from <see cref="LobbyScreen.LobbyCups"/> to start the next set.
    /// </summary>
    public class CupScreen : CardGridScreen<CupDefinition>
    {
        [SerializeField, Tooltip("Track of the cup preview list (Templates/CupTrackItem.uxml).")]
        VisualTreeAsset trackItemTemplate;
        [SerializeField, Tooltip("Card tag and preview line. {0} = game, {1} = number of races.")]
        string racesFormat = "{0} | {1} races";
        [SerializeField, Min(0.5f), Tooltip("Seconds each track picture of a cup shows on its card and in the info panel. The cards change one after another, the fade time is the .image-fade transition in MHKMenu.uss.")]
        float pictureSeconds = 3.5f;
        [SerializeField, Tooltip("Race settings name of the player's own championship.")]
        string customName = "Custom championship";
        [SerializeField, Tooltip("Header title when the online room owner picks a cup as the next set.")]
        string ownerPickTitle = "Choose the room's championship";

        readonly Dictionary<CupDefinition, List<Texture2D>> pictures = new();
        readonly List<ImageCycle> cardCycles = new();
        readonly List<CupDefinition> cardCups = new();
        List<CupDefinition> cups;
        ScrollView trackList;
        VisualElement wonLine;
        ImageCycle infoCycle;
        CupDefinition infoCup;
        IVisualElementScheduledItem cycleTimer;
        int nextCard;

        void Reset()
        {
            showcaseVisible = false;
            cardStep = 0.022f;
        }

        protected override IEnumerable<CupDefinition> Items => cups;

        RacePreferences championship;

        protected override bool IsSelected(CupDefinition c) => championship != null && c.Id == championship.cupId;

        protected override void AfterBind()
        {
            if (championship != null && string.IsNullOrEmpty(championship.cupId) && Settings.customChampionship.Count > 0
                && Content.All<TrackDefinition>().Any(t => t.HostsRaces))
                FocusTarget = Q<Button>("custom");
            base.AfterBind();
        }

        bool Lobby => Selection.lobbyPick == LobbyPick.OwnerPick;

        protected override void BindPage()
        {
            var lobby = Lobby;
            championship = lobby ? null : Settings.RaceFor(GameMode.Championship);
            cups = lobby ? LobbyScreen.LobbyCups() : Content.All<CupDefinition>().OrderBy(c => c.order).ToList();
            pictures.Clear();
            foreach (var c in cups) pictures[c] = PicturesOf(c);
            trackList = Q<ScrollView>("cup-tracks");
            SelectionScroll.ReachFrom(Q<VisualElement>("card-grid"), trackList);
            wonLine = Q<VisualElement>("info-won");
            infoCycle = new ImageCycle(Q<VisualElement>("info-image"));
            infoCup = null;
            cycleTimer = Root.schedule.Execute(StepNextCard).StartingIn(UiAnim.Ms(pictureSeconds)).Every(UiAnim.Ms(pictureSeconds));
            var custom = OnClick("custom", EditCustom);
            custom.SetVisible(!lobby && Content.All<TrackDefinition>().Any(t => t.HostsRaces));
            if (!lobby) return;
            Q<Label>("title").text = ownerPickTitle;
            Online.OnlineLobby.Changed += OnLobbyChanged;
        }

        protected override void Unbind()
        {
            base.Unbind();
            Online.OnlineLobby.Changed -= OnLobbyChanged;
            cycleTimer?.Pause();
            cycleTimer = null;
            cardCycles.Clear();
            cardCups.Clear();
            infoCycle = null;
            infoCup = null;
        }

        void OnLobbyChanged()
        {
            if (!LobbyScreen.CanStartCup && Flow.Current == this) LobbyScreen.Return(Flow);
        }

        // The cup's track pictures in race order, else its own icon (a mod cup whose tracks have none).
        static List<Texture2D> PicturesOf(CupDefinition c)
        {
            var list = new List<Texture2D>(c.tracks.Count);
            foreach (var track in c.tracks)
                if (track != null && track.Picture is { } picture) list.Add(picture);
            if (list.Count == 0 && c.Icon != null) list.Add(c.Icon);
            return list;
        }

        protected override string GameName(string game) => Lobby ? OnlineUi.PackName(game) : UiText.GameName(game);

        protected override string CardTag(CupDefinition c) => GameName(c.SourceGame);

        protected override Texture2D CardImage(CupDefinition c) => pictures[c].Count > 0 ? pictures[c][0] : null;

        protected override void OnShown(CupDefinition c) =>
            InfoChips.SetFormat(Q<Label>("info-game"), racesFormat, GameName(c.SourceGame), c.tracks.Count);

        protected override void OnGridCleared()
        {
            cardCycles.Clear();
            cardCups.Clear();
            nextCard = 0;
        }

        protected override void OnCardSpawned(Button card, CupDefinition c)
        {
            InfoChips.SetFormat(card.Q<Label>("card-tag"), racesFormat, GameName(c.SourceGame), c.tracks.Count);
            card.Q("card-badge")?.SetVisible(GameRoot.Instance.Save.wonCups.Contains(c.Id));
            var image = card.Q("card-image");
            if (image == null) return;
            var cycle = new ImageCycle(image);
            cycle.Show(pictures[c]);
            cardCycles.Add(cycle);
            cardCups.Add(c);
            if (c == infoCup)
            {
                infoCycle.Show(pictures[c]);
                HighlightRace();
            }
            // One card changes per tick, so each card changes every pictureSeconds.
            cycleTimer.Every(UiAnim.Ms(pictureSeconds) / cardCycles.Count);
        }

        void StepNextCard()
        {
            if (cardCycles.Count == 0) return;
            if (nextCard >= cardCycles.Count) nextCard = 0;
            cardCycles[nextCard].Step();
            if (cardCups[nextCard] == infoCup && pictures[infoCup].Count > 1)
            {
                infoCycle.Step();
                HighlightRace();
            }
            nextCard++;
        }

        protected override void Describe(CupDefinition c)
        {
            infoCup = c;
            var card = cardCups.IndexOf(c);
            infoCycle.Show(pictures[c], card >= 0 ? cardCycles[card].Index : 0);
            trackList.scrollOffset = Vector2.zero;
            var rows = trackList.contentContainer;
            var count = 0;
            for (var i = 0; i < c.tracks.Count; i++)
            {
                var t = c.tracks[i];
                if (t == null) continue;
                var item = count < rows.childCount ? rows[count] : UiTree.Spawn<VisualElement>(trackItemTemplate, rows);
                if (item == null) break;
                count++;
                item.SetText("number", count.ToString());
                item.SetText("track-name", t.DisplayName);
                var variant = item.Q<Label>("track-variant");
                InfoChips.Clear(variant);
                InfoChips.AddVariant(variant, c.VariantAt(i));
                variant.SetVisible(variant.childCount > 0);
                var picture = item.Q("track-picture");
                var image = t.Picture;
                picture.SetImage(image);
                picture.SetVisible(image != null);
                item.userData = image;
            }
            while (rows.childCount > count) rows.RemoveAt(rows.childCount - 1);
            HighlightRace();
            wonLine.SetVisible(GameRoot.Instance.Save.wonCups.Contains(c.Id));
        }

        void HighlightRace()
        {
            var index = 0;
            foreach (var row in trackList.contentContainer.Children())
            {
                var hasPicture = row.userData is Texture2D;
                row.EnableInClassList("on-air", hasPicture && index == infoCycle.Index);
                if (hasPicture) index++;
            }
        }

        protected override void Pick(CupDefinition cup)
        {
            if (Lobby)
            {
                LobbyScreen.StartCup(Flow, cup);
                return;
            }
            championship.cupId = cup.Id;
            var selection = Selection;
            Flow.Get<RaceSettingsScreen>().Open(() => SceneFlow.StartSession(selection.BuildCupSession(cup, selection.ChampionshipOpponents)),
                cup.DisplayName, CardImage(cup));
        }

        // Edits persist even if the player backs out before opening race settings.
        void EditCustom() =>
            Flow.Get<TrackListScreen>().OpenWithSetups(Settings.customChampionship, Settings.customChampionshipSetups, null,
                PickCustom, StoreCustom, customName);

        static void StoreCustom(List<string> trackIds, List<CustomRaceSetup> setups)
        {
            var settings = GameRoot.Instance.Settings;
            settings.RaceFor(GameMode.Championship).cupId = "";
            settings.customChampionship.Clear();
            settings.customChampionship.AddRange(trackIds);
            settings.customChampionshipSetups.Clear();
            settings.customChampionshipSetups.AddRange(setups);
            GameRoot.Instance.SaveSettings();
        }

        // The races' random options are rolled when Start! builds the session.
        void PickCustom(List<string> trackIds, List<CustomRaceSetup> setups)
        {
            StoreCustom(trackIds, setups);
            var tracks = new List<TrackDefinition>();
            var raceSetups = new List<CustomRaceSetup>();
            for (var i = 0; i < trackIds.Count; i++)
            {
                var t = Content.Get<TrackDefinition>(trackIds[i]);
                if (t == null) continue;
                tracks.Add(t);
                raceSetups.Add(i < setups.Count ? setups[i] : new CustomRaceSetup());
            }
            if (tracks.Count == 0) return;
            var selection = Selection;
            Flow.Get<RaceSettingsScreen>().Open(() =>
                SceneFlow.StartSession(selection.BuildSession(tracks, selection.ChampionshipOpponents, raceSetups)), customName, tracks[0].Picture);
        }
    }
}
