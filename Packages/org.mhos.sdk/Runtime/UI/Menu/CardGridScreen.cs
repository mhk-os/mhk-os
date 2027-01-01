using System.Collections.Generic;
using System.Linq;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Base class of the pages that show content as a grid of cards with a game filter and a preview.</summary>
    public abstract class CardGridScreen<T> : MenuScreen where T : ContentDefinition
    {
        [SerializeField, Tooltip("Button of the game filter (Templates/Chip.uxml).")]
        protected VisualTreeAsset chipTemplate;
        [SerializeField, Tooltip("Card of the content (Templates/PortraitCard.uxml or TrackCard.uxml).")]
        protected VisualTreeAsset cardTemplate;
        [SerializeField, Tooltip("Seconds between the cards' entry animations.")]
        protected float cardStep = 0.025f;
        [SerializeField, Tooltip("Delay in seconds before the first card enters.")]
        protected float cardFirst = 0.12f;
        [SerializeField, Tooltip("Scale the name starts from when the preview changes. 1 turns the effect off.")]
        float infoPopScale = 1.03f;
        [SerializeField, Tooltip("Milliseconds after the pointer leaves a card before the focused card is shown again.")]
        int hoverRestoreMs = 120;

        const string AllGamesLabel = "All";
        const string CurrentClass = "current";
        const int InfoPopMs = 160;

        VisualElement grid, tabs, info, infoImage, current, alternatePreview;
        Label infoName, infoGame;
        IVisualElementScheduledItem restore;
        bool filterShown;
        T resting, shown;

        /// <summary>All items in display order, before the game filter.</summary>
        protected abstract IEnumerable<T> Items { get; }

        protected abstract string CardTag(T item);

        protected abstract Texture2D CardImage(T item);

        /// <summary>Fills the info panel. The name, game and picture are already set.</summary>
        protected abstract void Describe(T item);

        protected abstract void Pick(T item);

        /// <summary>Runs before the grid is filled.</summary>
        protected abstract void BindPage();

        protected virtual bool IsSelected(T item) => false;

        protected virtual string GameName(string game) => UiText.GameName(game);

        protected virtual string InfoGame(T item) => GameName(item.SourceGame);

        /// <summary>Runs after <see cref="Describe"/> for the hovered or focused item.</summary>
        protected virtual void OnShown(T item) { }

        protected virtual void OnCardSpawned(Button card, T item) { }

        /// <summary>Runs whenever the grid was emptied, just before it is filled again.</summary>
        protected virtual void OnGridCleared() { }

        /// <summary>False hides the Next button in the footer.</summary>
        protected virtual bool OffersNext => true;

        protected override void Bind()
        {
            grid = Q<VisualElement>("card-grid");
            info = Q<VisualElement>("info-panel");
            tabs = Q<VisualElement>("tabs");
            infoName = Q<Label>("info-name");
            infoGame = Q<Label>("info-game");
            infoImage = Root.Q("info-image");
            alternatePreview = Root.Q("alternate-preview");
            resting = shown = null;
            current = null;
            BindPage();
            var empty = !Items.Any();
            ShowEmptyState(empty);
            var next = Root.Q<Button>("next");
            next?.SetVisible(!empty && OffersNext);
            if (empty)
            {
                FocusTarget = BindEmptyDownload() ?? Root.Q<Button>("back");
                Flow.SetShowcaseVisible(false);
                return;
            }
            if (next != null)
                next.clicked += () =>
                {
                    if (resting == null) return;
                    Click();
                    Pick(resting);
                };
            KeepFocusedInView(Q<ScrollView>("card-scroll"), grid);
            grid.RegisterCallback<NavigationMoveEvent>(OnGridNavigate);
            tabs.RegisterCallback<NavigationMoveEvent>(OnTabsNavigate);
            restore = grid.schedule.Execute(() => Show(resting));
            restore.Pause();
            FrameShowcaseIn(Root.Q("showcase-area"));
            FillGameTabs();
            FocusTarget = FillGrid();
        }

        protected override void Unbind()
        {
            base.Unbind();
            restore?.Pause();
            restore = null;
            Flow.FrameShowcase(null);
        }

        void ShowEmptyState(bool empty)
        {
            var line = Q<VisualElement>("empty");
            if (line.parent == null) return;
            foreach (var child in line.parent.Children()) child.SetVisible(empty ? child == line : child != line);
        }

        Button BindEmptyDownload()
        {
            var download = Root.Q<Button>("empty-download");
            if (download == null) return null;
            var missing = ModSources.BaseGamesMissing;
            download.SetVisible(missing);
            if (!missing) return null;
            download.clicked += () =>
            {
                Click();
                ModsScreen.OpenModsSection(Flow);
            };
            return download;
        }

        void Show(T item)
        {
            if (item == shown) return;
            shown = item;
            info.SetVisible(item != null);
            alternatePreview?.SetVisible(item == null);
            if (item == null) return;
            infoName.text = item.DisplayName;
            infoName.tooltip = infoName.text;
            var game = InfoGame(item);
            InfoChips.Set(infoGame, game);
            infoGame.tooltip = game;
            infoImage?.SetImage(CardImage(item));
            Describe(item);
            OnShown(item);
            if (Settings.graphics.animateUi && infoPopScale != 1f) UiAnim.Pop(infoName, infoPopScale, InfoPopMs);
        }

        void OnCardFocused(T item, VisualElement card)
        {
            restore.Pause();
            resting = item;
            SetCurrent(card);
            Show(item);
        }

        void SetCurrent(VisualElement card)
        {
            if (card == current) return;
            current?.RemoveFromClassList(CurrentClass);
            current = card;
            current?.AddToClassList(CurrentClass);
        }

        protected void BindPreview(Button card, T item)
        {
            card.userData = item;
            card.RegisterCallback<FocusInEvent>(_ => OnCardFocused(item, card));
            card.RegisterCallback<PointerEnterEvent>(_ => OnCardHovered(item));
            card.RegisterCallback<PointerLeaveEvent>(_ => restore.ExecuteLater(hoverRestoreMs));
        }

        void OnCardHovered(T item)
        {
            restore.Pause();
            Show(item);
        }

        void OnGridNavigate(NavigationMoveEvent e)
        {
            if (e.target is not VisualElement card || card.parent != grid) return;
            if (e.direction == NavigationMoveEvent.Direction.Right && ShowcaseButton != null && CardGridNavigation.EndsRow(grid, card))
            {
                CardGridNavigation.Move(e, ShowcaseButton);
                return;
            }
            var target = CardGridNavigation.Target(grid, card, e.direction);
            if (target == null && e.direction == NavigationMoveEvent.Direction.Up && filterShown && tabs.childCount > 0)
                target = tabs.Q(className: "selected") ?? tabs[0];
            if (target == null && e.direction == NavigationMoveEvent.Direction.Down) target = FooterButton;
            CardGridNavigation.Move(e, target);
        }

        void OnTabsNavigate(NavigationMoveEvent e)
        {
            if (e.direction != NavigationMoveEvent.Direction.Down || grid.childCount == 0) return;
            CardGridNavigation.Move(e, grid.Q(className: "selected") ?? grid[0]);
        }

        string GameFilter => filterShown && Items.Any(i => i.SourceGame == Selection.gameFilter) ? Selection.gameFilter : null;

        void FillGameTabs()
        {
            var games = Items.Select(i => i.SourceGame).Where(g => !string.IsNullOrEmpty(g)).Distinct().ToList();
            filterShown = games.Count > 1;
            tabs.SetVisible(filterShown);
            if (!filterShown)
            {
                tabs.Clear();
                return;
            }
            var filters = new List<string> { null };
            filters.AddRange(games);
            var labels = filters.Select(f => f == null ? AllGamesLabel : GameName(f)).ToList();
            ChipGroup.Fill(tabs, chipTemplate, labels, filters.IndexOf(GameFilter), index =>
            {
                Click();
                Selection.gameFilter = filters[index];
                FocusLater(FillGrid());
            });
        }

        VisualElement FillGrid()
        {
            grid.Clear();
            current = null;
            OnGridCleared();
            var filter = GameFilter;
            T first = null, selectedItem = null;
            VisualElement selected = null;
            foreach (var item in Items)
            {
                if (filter != null && item.SourceGame != filter) continue;
                var card = SpawnCard(item);
                if (card == null) break;
                if (first == null) first = item;
                if (IsSelected(item))
                {
                    card.AddToClassList("selected");
                    selected = card;
                    selectedItem = item;
                }
                OnCardSpawned(card, item);
            }
            if (Settings.graphics.animateUi) UiAnim.Stagger(grid, cardStep, cardFirst, "pop", maxSteps: 6);
            resting = selectedItem != null ? selectedItem : first;
            var restingCard = selected ?? (grid.childCount > 0 && first != null ? CardOf(first) : null);
            SetCurrent(restingCard);
            Show(resting);
            return selected ?? (grid.childCount > 0 ? grid[0] : null);
        }

        VisualElement CardOf(T item)
        {
            foreach (var card in grid.Children())
                if (card.userData is T cardItem && cardItem == item) return card;
            return null;
        }

        Button SpawnCard(T item)
        {
            var card = UiTree.Spawn<Button>(cardTemplate, grid);
            if (card == null) return null;
            card.Q("card-image")?.SetImage(CardImage(item));
            card.SetText("card-title", item.DisplayName);
            var tag = card.Q<Label>("card-tag");
            if (tag != null)
            {
                var text = CardTag(item);
                InfoChips.Set(tag, text);
            }
            card.clicked += () =>
            {
                Click();
                Pick(item);
            };
            BindPreview(card, item);
            return card;
        }
    }

    internal static class SelectionScroll
    {
        public static void ReachFrom(VisualElement grid, ScrollView details)
        {
            var bar = details.verticalScroller;
            grid.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Right && e.target == grid[grid.childCount - 1]
                    && bar.highValue > 0 && bar.slider.layout.height > 0)
                    CardGridNavigation.Move(e, bar.slider);
            }, TrickleDown.TrickleDown);
            bar.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Left) CardGridNavigation.Move(e, grid[grid.childCount - 1]);
            }, TrickleDown.TrickleDown);
        }
    }
}
